using System.Diagnostics;
using QuickCheck.Choices;

namespace QuickCheck.Running;

internal sealed class PropertyRunner<T>
{
    // Run numbers are ints, and a fast body under a long MinDuration would overflow them in under
    // ten minutes. Stopping at the first pass after this many leaves room for the discards before it.
    private const int MaxTimedExamples = 1_000_000_000;

    private readonly Generator<T> _generator;
    private readonly Func<T, ValueTask<bool>> _body;
    private readonly TimeProvider _timeProvider;

    public PropertyRunner(
        Generator<T> generator, Func<T, ValueTask<bool>> body, TimeProvider? timeProvider = null)
    {
        _generator = generator;
        _body = body;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Runs the check to completion without yielding, for a body that completes synchronously.
    /// </summary>
    /// <remarks>
    /// The loop awaits nothing but the body, so a body that completes synchronously leaves the whole
    /// check complete by the time <see cref="CheckAsync"/> returns.
    /// </remarks>
    public PropertyResult<T> Check(
        CheckOptions options, IReadOnlyList<T> examples, CancellationToken cancellationToken)
    {
        var check = CheckAsync(options, examples, cancellationToken);

        if (!check.IsCompleted)
        {
            throw new UnreachableException("A synchronous property check yielded.");
        }

        return check.GetAwaiter().GetResult();
    }

    /// <exception cref="ArgumentException">
    /// <paramref name="options"/> sets <see cref="CheckOptions.Replay"/> and
    /// <paramref name="examples"/> is not empty.
    /// </exception>
    public ValueTask<PropertyResult<T>> CheckAsync(
        CheckOptions options, IReadOnlyList<T> examples, CancellationToken cancellationToken)
    {
        if (options.Replay is not null && examples.Count > 0)
        {
            throw new ArgumentException(
                "Replay checks only the example its token names, so the property's pinned examples "
                + "would never be checked. Keep one or the other.",
                nameof(options));
        }

        return options.Diagnostics || options.MeasureTime
            ? RunWithDiagnosticsAsync(options, examples, cancellationToken)
            : RunAsync(options, examples, cancellationToken, null);
    }

    private async ValueTask<PropertyResult<T>> RunWithDiagnosticsAsync(
        CheckOptions options, IReadOnlyList<T> examples, CancellationToken cancellationToken)
    {
        var diagnostics = new RunDiagnostics(options, _timeProvider);
        var result = await RunAsync(options, examples, cancellationToken, diagnostics).ConfigureAwait(false);
        result.Diagnostics = diagnostics.Snapshot(result.TestsRun);
        return result;
    }

    private async ValueTask<PropertyResult<T>> RunAsync(
        CheckOptions options, IReadOnlyList<T> examples, CancellationToken cancellationToken, RunDiagnostics? diagnostics)
    {
        if (options.Replay is { } replay)
        {
            return await CheckSingleAsync(
                replay, ExplicitExampleCounts.None, default, options, cancellationToken, diagnostics?.Timings)
                .ConfigureAwait(false);
        }

        var seed = options.Seed ?? (ulong)Random.Shared.NextInt64();
        var confidence = options.CoverageConfidence;
        var passed = 0;
        var discards = 0;
        var looks = 0;
        var explicitExamples = ExplicitExampleCounts.None;
        var statistics = new RunStatistics();

        foreach (var value in examples)
        {
            cancellationToken.ThrowIfCancellationRequested();

            BodyOutcome pinned;
            using (diagnostics?.Timings?.Measure(RunPhase.PinnedExamples))
            {
                pinned = await ExampleRun.ExecuteAsync(value, _body, cancellationToken).ConfigureAwait(false);
            }

            switch (pinned)
            {
                case BodyOutcome.Passed:
                    // Counted apart from `passed`, so a pin neither shortens the generated run nor
                    // contributes to the percentages, whose denominator is TestsRun.
                    explicitExamples = explicitExamples with { Run = explicitExamples.Run + 1 };
                    break;

                case BodyOutcome.Discarded:
                    explicitExamples = explicitExamples with { Discarded = explicitExamples.Discarded + 1 };
                    break;

                case BodyOutcome.Failed failed:
                    return PropertyResult.FalsifiedByExample(
                        seed,
                        explicitExamples,
                        new Counterexample<T>(value, failed.Exception, isExplicit: true, options.Report));

                default:
                    throw new UnreachableException();
            }
        }

        if (options.FailureStore is { } store)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var saved in store.Read())
            {
                var status = new FailureStoreStatus(ReplayedPath: store.PathFor(saved));
                var result = await CheckSingleAsync(
                    saved, explicitExamples, status, options, cancellationToken, diagnostics?.Timings)
                    .ConfigureAwait(false);
                if (result.IsFalsified || result.IsGenerationFailed)
                {
                    return result;
                }

                store.Forget(saved);
            }
        }

        var started = _timeProvider.GetTimestamp();

        // With a minimum duration or a coverage confidence the loop has no fixed length: it ends when
        // the time is up and the coverage is decided, and an undecided coverage is bounded by
        // cancellation rather than by the counters.
        for (var run = 0;; run++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var source = ChoiceSource.FromRandom(Xoshiro256StarStar.ForRun(seed, run));

            var example = await ExampleRun.ExecuteAsync(source, _generator, _body, cancellationToken, diagnostics)
                .ConfigureAwait(false);

            switch (example)
            {
                case ExampleRun<T>.Passed passedRun:
                    passed++;
                    statistics.Merge(passedRun.Statistics);

                    if (confidence is not null && !statistics.IsCoverageSettled)
                    {
                        if (!CoverageLook.IsDue(passed, options.RunCount))
                        {
                            break;
                        }

                        var look = new CoverageLook(confidence, passed, looks++);

                        var verdicts = statistics.CoverRequirements
                            .Select(requirement => look.Verdict(requirement.MinimumPercent, requirement.Count))
                            .ToArray();

                        // A shortfall ends the check before RunCount.
                        if (Array.Exists(verdicts, static verdict => verdict == CoverageVerdict.Unmet))
                        {
                            return PropertyResult.InsufficientCoverage<T>(
                                seed, passed, discards, explicitExamples, statistics.ToPropertyStatistics(look));
                        }

                        if (!Array.TrueForAll(verdicts, static verdict => verdict == CoverageVerdict.Met))
                        {
                            break;
                        }

                        // The decision stands, so the check can pass between looks without spending
                        // more of the error budget. It still waits for RunCount and MinDuration.
                        statistics.SettleCoverage();
                    }

                    if (HasRunLongEnough())
                    {
                        return PropertyResult.Passed<T>(seed, passed, discards, explicitExamples, Snapshot());
                    }

                    break;

                case ExampleRun<T>.Discarded:
                    discards++;

                    // The budget grows with the run so that a long coverage check is not exhausted
                    // by a discard rate the RunCount examples would have tolerated.
                    if (discards > (long)options.MaxDiscardRatio * Math.Max(passed, options.RunCount)
                        || DiscardHealthCheck.ShouldGiveUp(passed, discards, options.MaxDiscardRatio))
                    {
                        return PropertyResult.Exhausted<T>(seed, passed, discards, explicitExamples, Snapshot());
                    }

                    break;

                case ExampleRun<T>.Failed failure:
                    var token = new Replay(seed, run);
                    return await FalsifyAsync(
                        failure,
                        token,
                        passed,
                        discards,
                        explicitExamples,
                        Snapshot(),
                        options.FailureStore?.Save(token) ?? default,
                        options,
                        cancellationToken,
                        diagnostics?.Timings).ConfigureAwait(false);

                case ExampleRun<T>.GenerationFailed generationFailure:
                    var failedDraw = new Replay(seed, run);
                    return PropertyResult.GenerationFailed<T>(
                        seed,
                        passed,
                        discards,
                        explicitExamples,
                        failedDraw,
                        generationFailure.Exception,
                        Snapshot(),
                        options.FailureStore?.Save(failedDraw) ?? default);

                default:
                    throw new UnreachableException();
            }
        }

        bool HasRunLongEnough() => passed >= options.RunCount
            && (passed + discards >= MaxTimedExamples
                || _timeProvider.GetElapsedTime(started) >= options.MinDuration);

        // Until coverage is settled, a requirement is held to the standard of the look that would
        // come next.
        PropertyStatistics Snapshot() => confidence is null
            ? statistics.ToPropertyStatistics(passed)
            : statistics.IsCoverageSettled
                ? statistics.ToPropertyStatistics()
                : statistics.ToPropertyStatistics(new CoverageLook(confidence, passed, looks));
    }

    private async ValueTask<PropertyResult<T>> CheckSingleAsync(
        Replay replay,
        ExplicitExampleCounts explicitExamples,
        FailureStoreStatus status,
        CheckOptions options,
        CancellationToken cancellationToken,
        RunTimings? timings)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var source = ChoiceSource.FromRandom(Xoshiro256StarStar.ForRun(replay.Seed, replay.Run));

        var phase = options.Replay is null ? RunPhase.SavedFailures : RunPhase.Replay;
        ExampleRun<T> example;
        using (timings?.Measure(phase))
        {
            example = await ExampleRun.ExecuteAsync(source, _generator, _body, cancellationToken).ConfigureAwait(false);
        }

        // A replayed example reports its labels but is never held to a coverage requirement: one
        // example cannot meet a distribution.
        return example switch
        {
            ExampleRun<T>.Failed failure => await FalsifyAsync(
                failure,
                replay,
                testsRun: 0,
                discards: 0,
                explicitExamples,
                PropertyStatistics.Empty,
                status,
                options,
                cancellationToken,
                timings).ConfigureAwait(false),
            ExampleRun<T>.Passed passed => PropertyResult.Passed<T>(
                replay.Seed,
                testsRun: 1,
                discards: 0,
                explicitExamples,
                SingleExampleStatistics(passed.Statistics)),
            ExampleRun<T>.GenerationFailed generationFailure => PropertyResult.GenerationFailed<T>(
                replay.Seed,
                testsRun: 0,
                discards: 0,
                explicitExamples,
                replay,
                generationFailure.Exception,
                PropertyStatistics.Empty,
                status),
            ExampleRun<T>.Discarded => PropertyResult.Exhausted<T>(
                replay.Seed, testsRun: 0, discards: 1, explicitExamples, PropertyStatistics.Empty),
            _ => throw new UnreachableException()
        };

        static PropertyStatistics SingleExampleStatistics(ExampleStatistics? example)
        {
            var statistics = new RunStatistics();
            statistics.Merge(example);
            return statistics.ToPropertyStatistics();
        }
    }

    private async ValueTask<PropertyResult<T>> FalsifyAsync(
        ExampleRun<T>.Failed failure,
        Replay replay,
        int testsRun,
        int discards,
        ExplicitExampleCounts explicitExamples,
        PropertyStatistics statistics,
        FailureStoreStatus status,
        CheckOptions options,
        CancellationToken cancellationToken,
        RunTimings? timings)
    {
        ShrinkOutcome<T> outcome;
        using (timings?.Measure(RunPhase.Shrinking))
        {
            var shrinker = new Shrinker<T>(_generator, _body, failure, options, cancellationToken);
            outcome = await shrinker.RunAsync().ConfigureAwait(false);
        }

        Counterexample<T> original, minimal;
        using (timings?.Measure(RunPhase.Counterexamples))
        {
            original = Regenerated(failure, options.Report, cancellationToken);
            minimal = Regenerated(outcome.Minimal, options.Report, cancellationToken);
        }

        return PropertyResult.Falsified(
            testsRun, discards, explicitExamples, original, minimal, replay, outcome, statistics, status);
    }

    // The body may have changed the value it ran on, so this draws the value again.
    private Counterexample<T> Regenerated(
        ExampleRun<T>.Failed run, ReportOptions report, CancellationToken cancellationToken)
    {
        try
        {
            var value = ChoiceSource.FromPrefix(run.Choices).Draw(_generator);
            return new Counterexample<T>(value, run.Exception, isExplicit: false, report);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // A generator that depends on state outside its choices can throw or discard on choices
            // it accepted before. The property still failed, so report that.
            return new Counterexample<T>(run.Value, run.Exception, isExplicit: false, report)
            {
                RebuildException = exception
            };
        }
    }
}
