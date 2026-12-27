using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace QuickCheck.Running;

internal static class DiagnosticReport
{
    private const int MaxRows = 5;

    public static void AppendTo<T>(this PropertyDiagnostics diagnostics, StringBuilder report, PropertyResult<T> result)
    {
        if (result.ShrinkAttempts > 0)
        {
            report.AppendLine().Append($"  Shrinking used {result.ShrinkWork} choices in {result.ShrinkAttempts} attempts")
                .Append($" ({result.Shrinks} accepted).");
        }

        if (diagnostics.InputsEnabled && result.Outcome is
            PropertyOutcome.Passed or PropertyOutcome.Exhausted or PropertyOutcome.InsufficientCoverage)
        {
            AppendInputs(report, diagnostics);
        }

        if (diagnostics.FreshDiscards > 0)
        {
            report.AppendLine().Append("Discards");
            AppendReasons(report, "Generation", diagnostics.GenerationDiscards);
            AppendReasons(report, "Body", diagnostics.BodyDiscards);
            if (diagnostics.FreshPasses > 0)
            {
                var attempts = (double)diagnostics.FreshAttempts / diagnostics.FreshPasses;
                var cost = attempts < 1.001 ? "<1.001" : attempts.ToString("0.###", CultureInfo.InvariantCulture);
                report.AppendLine().Append($"  {cost} attempts per fresh pass");
            }
        }

        if (diagnostics.Timings is { } times)
        {
            AppendTimes(report, times, diagnostics.FreshPasses);
        }
    }

    private static void AppendInputs(StringBuilder report, PropertyDiagnostics diagnostics)
    {
        var passes = diagnostics.FreshPasses;
        var inputs = diagnostics.Inputs.OrderByDescending(input => input.LargestChange).ToArray();
        var warnings = inputs.Where(input => input.Warning.HasValue).ToArray();
        if (warnings.Length > 0 || diagnostics.HasHighDiscardRate)
        {
            report.AppendLine().Append("Input warnings");
            foreach (var input in warnings.Take(MaxRows))
            {
                AppendWarning(report, input, passes);
            }

            AppendOverflow(report, warnings.Length);
            if (diagnostics.HasHighDiscardRate)
            {
                var discarded = diagnostics.FreshDiscards;
                var attempts = diagnostics.FreshAttempts;
                report.AppendLine().Append(CultureInfo.InvariantCulture,
                    $"  Discarded {discarded} of {attempts} attempts ({Distribution.Rate(discarded, attempts)}).");
            }
        }

        var rows = diagnostics.Inputs.Count - warnings.Length;
        if (passes > 0 && rows > 0)
        {
            report.AppendLine().Append($"Distribution across {passes} {(passes == 1 ? "pass" : "passes")}");
            foreach (var input in inputs.Where(input => !input.Warning.HasValue).Take(MaxRows))
            {
                AppendDistribution(report, input, passes);
            }

            AppendOverflow(report, rows);
        }

        if (passes < InputDistribution.MinimumPasses)
        {
            report.AppendLine().Append($"  At least {InputDistribution.MinimumPasses} passes are needed ")
                .Append("to flag null, empty or zero inputs.");
        }

        if (diagnostics.OmittedCount > 0)
        {
            report.AppendLine().Append($"  Input paths not inspected: {diagnostics.OmittedCount}.");
        }
    }

    private static void AppendWarning(StringBuilder report, InputDistribution input, int passes)
    {
        var (value, missing, rate) = input.Warning switch
        {
            InputWarning.AlwaysNull => ("null", "non-null", input.NonNull),
            InputWarning.AlwaysEmpty => ("empty", "non-empty", input.NonZero),
            InputWarning.AlwaysZero => ("0", "finite nonzero", input.NonZero),
            _ => throw new UnreachableException()
        };
        report.AppendLine().Append($"  {input.Path} was {value} in all {passes} passes.");
        report.AppendLine().Append(CultureInfo.InvariantCulture,
            $"    95% upper confidence bound for the {missing} rate in passes  {ZeroHitUpperBound(passes) * 100:G3}%.");

        if (input.FullyObserved && rate.BeforeHits == 0)
        {
            report.AppendLine().Append($"    No {missing} value reached the body in fresh draws.");
        }

        AppendContrast(report, input);
    }

    private static void AppendDistribution(StringBuilder report, InputDistribution input, int passes)
    {
        report.AppendLine().Append("  ").Append(input.Path);
        if (input.IsLength)
        {
            report.Append(" length");
        }

        report.Append("  ").Append(input.Distribution.ToString(input.IsLength));
        if (input.Distribution.Count < passes)
        {
            report.Append($" (observed in {input.Distribution.Count} of {passes})");
        }

        AppendContrast(report, input);
    }

    // Solve (1 - p)^passes = 0.05 for the one-sided 95% upper bound.
    private static double ZeroHitUpperBound(int passes) => -double.ExpM1(Math.Log(0.05) / passes);

    private static void AppendOverflow(StringBuilder report, int rows)
    {
        if (rows > MaxRows)
        {
            report.AppendLine().Append($"  … {rows - MaxRows} more omitted");
        }
    }

    private static void AppendContrast(StringBuilder report, InputDistribution input)
    {
        if (!input.FullyObserved)
        {
            return;
        }

        var present = input.NonNull;
        var nonZero = input.NonZero;
        if (present.Change != 0)
        {
            AppendChange("Non-null", present);
        }

        if (nonZero.Change != 0 && nonZero != present)
        {
            AppendChange(input.IsLength ? "Non-empty" : "Finite nonzero", nonZero);
        }

        if (input.CategoryComparison is { Category: { } category, Rate: var rate } && rate != present)
        {
            AppendChange(category, rate);
        }

        if (input.NumericComparison is { Above: var above } numbers && above.Change != 0
            && !(numbers.ThresholdIsZero && above == nonZero))
        {
            var values = input.IsLength ? "Lengths"
                : above.BeforeTotal == present.BeforeTotal ? "Values"
                : above.BeforeTotal == present.BeforeHits ? "Non-null values"
                : "Finite values";
            var direction = above.Change < 0 ? "fell" : "rose";
            report.AppendLine().Append(CultureInfo.InvariantCulture,
                $"    {values} above {numbers.Threshold} {direction} from {Fraction(above.BeforeHits, above.BeforeTotal)} to {Fraction(above.Hits, above.Passes)}.");
        }

        static string Fraction(int count, int total) =>
            FormattableString.Invariant($"{count}/{total} ({Distribution.Rate(count, total)})");

        void AppendChange(string label, InputRate rate)
        {
            var points = Math.Abs(rate.Change) * 100;
            var direction = rate.Change > 0 ? "up" : "down";
            var amount = points < 0.1 ? "<0.1" : points.ToString("0.#", CultureInfo.InvariantCulture);
            report.AppendLine().Append($"    {label}  {Fraction(rate.BeforeHits, rate.BeforeTotal)} at body entry, ");
            report.Append($"{Fraction(rate.Hits, rate.Passes)} in passes");
            report.Append($", {direction} {amount} percentage point{(amount == "1" ? "" : "s")}.");
        }
    }

    private static void AppendReasons(StringBuilder report, string phase, IReadOnlyDictionary<DiscardReason, int> reasons)
    {
        foreach (var (reason, count) in reasons.OrderBy(pair => pair.Key))
        {
            var cause = reason switch
            {
                DiscardReason.Assumption => "Property.Assume",
                DiscardReason.Filter => "Where exhausted its retries",
                DiscardReason.DistinctElement => "too few distinct elements",
                DiscardReason.DistinctKey => "too few distinct keys",
                DiscardReason.CommandPrecondition => "command precondition",
                DiscardReason.DepthLimit => "nested draw limit",
                DiscardReason.ChoiceLimit => "choice limit",
                _ => reason.ToString()
            };
            report.AppendLine().Append($"  {phase}  {count} ({cause})");
        }
    }

    private static void AppendTimes(StringBuilder report, CheckTimings times, int passes)
    {
        report.AppendLine().AppendLine("Execution");
        report.Append(CultureInfo.InvariantCulture,
            $"  Generation {times.Generation.TotalMilliseconds:0.######} ms, body {times.Body.TotalMilliseconds:0.######} ms");
        if (passes > 0)
        {
            var generation = times.Generation.TotalMilliseconds / passes;
            var body = times.Body.TotalMilliseconds / passes;
            report.AppendLine().Append(CultureInfo.InvariantCulture,
                $"  Per fresh pass: generation {generation:0.######} ms, body {body:0.######} ms");
        }

        AppendTime("Pinned examples", times.PinnedExamples);
        AppendTime("Saved failures", times.SavedFailures);
        AppendTime("Replay", times.Replay);
        AppendTime("Shrinking", times.Shrinking);
        AppendTime("Rebuilding counterexamples", times.Counterexamples);

        void AppendTime(string phase, TimeSpan elapsed)
        {
            if (elapsed > TimeSpan.Zero)
            {
                report.AppendLine().Append(CultureInfo.InvariantCulture, $"  {phase} {elapsed.TotalMilliseconds:0.######} ms");
            }
        }
    }
}
