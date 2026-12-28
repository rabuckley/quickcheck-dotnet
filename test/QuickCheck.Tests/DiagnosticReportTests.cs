namespace QuickCheck.Tests;

public sealed class DiagnosticReportTests
{
    private static readonly CheckOptions Options = new() { Seed = 42, Diagnostics = true };

    private sealed record Basket(long SubtotalCents, List<int> Items);

    [Fact]
    public void Check_WithOnlyPositiveValues_ShouldIdentifyTheCutoffRemovedByAnAssumption()
    {
        var result = Property.ForAll(Generate.Between(1, 100), x => Property.Assume(x <= 20)).Check(Options);

        var input = Assert.Single(result.Diagnostics!.Inputs);
        Assert.Equal(351.0 / 451, input.NumericDistance);
        Assert.Equal(20, input.NumericThreshold);
        Assert.Contains("Values above 20 fell from 351/451 (77.8%) to 0/100 (0%).", result.ToString());
    }

    [Fact]
    public void Check_WithNonEmptyStrings_ShouldExplainTheChangeInLengths()
    {
        var index = 0;
        var generator = Generate.From(_ => ++index % 2 == 0 ? "long" : "a");
        var result = Property.ForAll(generator, text => Property.Assume(text.Length > 1)).Check(Options);

        Assert.Contains("Lengths above 1 rose from 100/200 (50%) to 100/100 (100%).", result.ToString());
    }

    [Theory]
    [InlineData(100, "2.95%")]
    [InlineData(299, "0.997%")]
    public void Check_WithEmptyBaskets_ShouldBoundTheMissingRateAmongFreshPasses(int passes, string upper)
    {
        var baskets = Generate.Fresh(() => new Basket(0, []));
        var result = Property.ForAll(baskets, basket => basket.Items.Sum() == basket.SubtotalCents)
            .Example(new Basket(1, [1]))
            .Check(Options with { RunCount = passes });

        var report = result.ToString();
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.Contains($"Basket.Items was empty in all {passes} passes.", report);
        Assert.Contains($"95% upper confidence bound for the non-empty rate in passes  {upper}.", report);
        Assert.Contains("No non-empty value reached the body in fresh draws.", report);
        Assert.DoesNotContain("Check the generator", report);
        Assert.Contains($"Basket.SubtotalCents was 0 in all {passes} passes.", report);
        Assert.DoesNotContain("Execution", report);
    }

    [Fact]
    public async Task CheckAsync_WithAllNonEmptyBasketsDiscarded_ShouldExplainFiltering()
    {
        var baskets = Generate.Integer<int>().List().Select(xs => new Basket(xs.Sum(x => (long)x), xs));
        var result = await Property.ForAll(baskets, async basket =>
        {
            await Task.Yield();
            Property.Assume(basket.Items.Count == 0);
            Property.Classify(basket.Items.Count == 0, "empty");
        }).CheckAsync(Options);

        var report = result.ToString();
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.Contains("100% empty", report);
        Assert.Contains("Basket.Items was empty in all 100 passes.", report);
        Assert.Contains("95% upper confidence bound for the non-empty rate in passes  2.95%.", report);
        Assert.Contains("Non-empty  445/545 (81.7%) at body entry, 0/100 (0%) in passes, down 81.7 percentage points.", report);
        Assert.DoesNotContain("No non-empty value reached the body", report);
        Assert.Equal(result.Discards, result.Diagnostics!.BodyDiscards[DiscardReason.Assumption]);
    }

    [Fact]
    public void Check_WhenSomeNonEmptyListsSurvive_ShouldQuantifyTheLossWithoutWarning()
    {
        var lists = Generate.Integer<int>().List();
        var result = Property.ForAll(lists, xs => Property.Assume(xs.Count is 0 or 10)).Check(Options);

        var report = result.ToString();
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.DoesNotContain("Input warnings", report);
        Assert.Contains("81% empty", report);
        Assert.Contains("Non-empty  374/455 (82.2%) at body entry, 19/100 (19%) in passes, down 63.2 percentage points.", report);
        Assert.Contains("4.55 attempts per fresh pass", report);
    }

    [Fact]
    public void Check_WithGenerationAndBodyDiscards_ShouldCompareOnlyBodyInputsAndPrioritizeTheLargestChange()
    {
        var attempt = 0;
        var generator = Generate.From(_ =>
        {
            Property.Assume(++attempt > 1);
            return (1, 1, 1, 1, 1, attempt == 2 ? 0 : 1);
        });
        var result = Property.ForAll(generator, tuple => Property.Assume(tuple.Item6 != 0))
            .Check(Options with { RunCount = 3 });

        var report = result.ToString();
        Assert.Equal(5, result.Diagnostics!.FreshAttempts);
        Assert.Contains("Item6  1", report);
        Assert.DoesNotContain("Item5", report);
        Assert.Contains("Finite nonzero  3/4 (75%) at body entry, 3/3 (100%) in passes, up 25 percentage points.", report);
    }

    [Fact]
    public void Check_WithNullableNumbers_ShouldSeparatePresenceFromFiniteNonzeroValues()
    {
        double?[] values = [null, double.PositiveInfinity, -1, 0, 2];
        var index = 0;
        var generator = Generate.From(_ => values[index++]);
        var result = Property.ForAll(generator, x => Property.Assume(x is 0 or 2))
            .Check(Options with { RunCount = 2 });

        var report = result.ToString();
        Assert.Contains("Non-null  4/5 (80%) at body entry, 2/2 (100%) in passes, up 20 percentage points.", report);
        Assert.Contains("Finite nonzero  2/5 (40%) at body entry, 1/2 (50%) in passes, up 10 percentage points.", report);
        Assert.Contains("Finite values above -1 rose from 2/3 (66.7%) to 2/2 (100%).", report);
    }

    [Fact]
    public void Check_WhenValuesAboveANegativeThresholdMatchTheNonzeroCounts_ShouldReportBoth()
    {
        double[] values = [-1, -1, -0.5, 0, 0, 5, 5, 5, -1, 0, 5];
        var index = 0;
        var generator = Generate.From(_ => values[index++]);
        var result = Property.ForAll(generator, _ => Property.Assume(index > 8))
            .Check(Options with { RunCount = 3 });

        var report = result.ToString();
        Assert.Contains("Finite nonzero  8/11 (72.7%) at body entry, 2/3 (66.7%) in passes", report);
        Assert.Contains("Values above -1 fell from 8/11 (72.7%) to 2/3 (66.7%).", report);
    }

    [Fact]
    public void Check_WithNullableIntegers_ShouldSayThatTheThresholdExcludesNulls()
    {
        int?[] values = [null, 5, 1];
        var index = 0;
        var generator = Generate.From(_ => values[index++]);
        var result = Property.ForAll(generator, x => Property.Assume(x is null or 1))
            .Check(Options with { RunCount = 2 });

        Assert.Contains("Non-null values above 1 fell from 1/2 (50%) to 0/1 (0%).", result.ToString());
    }

    [Fact]
    public void Check_WhenFalsifiedAfterDiscards_ShouldKeepShrinkWorkWithTheCounterexample()
    {
        var attempt = 0;
        var property = Property.ForAll(Generate.Between(0, 1000), _ =>
        {
            Property.Assume(++attempt > 1);
            return false;
        });

        var result = property.Check(Options);

        Assert.Equal(1, result.Discards);
        Assert.True(result.ShrinkAttempts > 0);
        var report = result.ToString();
        Assert.InRange(report.IndexOf("Shrinking used", StringComparison.Ordinal),
            report.IndexOf("Minimal counterexample", StringComparison.Ordinal),
            report.IndexOf($"{Environment.NewLine}Discards", StringComparison.Ordinal));
    }

    [Fact]
    public void Check_WithAnUnobservedDiscard_ShouldAvoidClaimsAboutWhatReachedTheBody()
    {
        var index = 0;
        var generator = Generate.From(_ => index++ switch
        {
            0 => null,
            1 => new Basket(1, [1]),
            _ => new Basket(0, [])
        });
        var result = Property.ForAll(generator, x => Property.Assume(x?.Items.Count == 0)).Check(Options);

        var report = result.ToString();
        Assert.Contains("Basket.Items was empty in all 100 passes.", report);
        Assert.DoesNotContain("at body entry", report);
        Assert.DoesNotContain("above", report);
        Assert.DoesNotContain("reached the body", report);
    }

    [Theory]
    [InlineData(99, false)]
    [InlineData(100, true)]
    public void Check_WithAConstantZero_ShouldWarnOnlyWithEnoughPasses(int count, bool warn)
    {
        var property = Property.ForAll(Generate.Constant(0), x => x == 0);
        var result = property.Check(Options with { RunCount = count });

        var input = Assert.Single(result.Diagnostics!.Inputs);
        Assert.Equal(warn ? InputWarning.AlwaysZero : (InputWarning?)null, input.Warning);
        Assert.Equal(warn, result.ToString().Contains("Input warnings", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(399, false)]
    [InlineData(400, true)]
    public void Check_ShouldWarnAtEightyPercentDiscards(int discardCount, bool warn)
    {
        var discarded = 0;
        var attempt = 0;
        var property = Property.ForAll(Generate.Constant(1), _ =>
        {
            if (++attempt % 5 != 0 && discarded < discardCount)
            {
                discarded++;
                Property.Assume(false);
            }
        });

        var result = property.Check(Options);
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.Equal(discardCount, result.Discards);
        Assert.Equal(warn, result.Diagnostics!.HasHighDiscardRate);
        Assert.Equal(100 + discardCount, result.Diagnostics.FreshAttempts);
        Assert.Equal(warn, result.ToString().Contains("Input warnings", StringComparison.Ordinal));
    }

    [Fact]
    public void Check_WhenEveryFreshAttemptIsDiscarded_ShouldWarnEvenAfterEarlyExhaustion()
    {
        var property = Property.ForAll(Generate.Constant(1), _ => Property.Assume(false));

        var result = property.Check(Options);

        Assert.Equal(PropertyOutcome.Exhausted, result.Outcome);
        Assert.True(result.Diagnostics!.HasHighDiscardRate);
        Assert.Contains($"Discarded {result.Discards} of {result.Discards} attempts (100%).", result.ToString());
    }

    [Theory]
    [InlineData(99, null)]
    [InlineData(100, "99%")]
    [InlineData(3000, ">99.9%")]
    public void Check_WithOnePass_ShouldReportTheDiscardRateOnlyWithEnoughAttempts(int attempts, string? rate)
    {
        var attempt = 0;
        var property = Property.ForAll(Generate.Constant(1), _ => Property.Assume(++attempt == attempts));

        var result = property.Check(Options with { RunCount = 1, MaxDiscardRatio = attempts });

        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.Equal(rate is not null, result.Diagnostics!.HasHighDiscardRate);
        if (rate is not null)
        {
            Assert.Contains($"Discarded {attempts - 1} of {attempts} attempts ({rate}).", result.ToString());
        }
    }

    [Fact]
    public void Check_WhenExhausted_ShouldShowTheDistributionEvenWithFewPasses()
    {
        var property = Property.ForAll(Generate.Elements<int>(Enumerable.Range(1, 100)), x => Property.Assume(x <= 6));

        var result = property.Check(Options);
        var failure = Assert.Throws<PropertyFailedException>(() => result.ThrowIfFailed());
        Assert.Equal(PropertyOutcome.Exhausted, result.Outcome);
        Assert.InRange(result.TestsRun, 1, 99);
        Assert.Contains($"Distribution across {result.TestsRun} passes", failure.Message);
        Assert.Contains($"Body  {result.Discards} (Property.Assume)", failure.Message);
    }

    [Fact]
    public void Check_WhenReplayingASinglePass_ShouldSkipDistributionWarnings()
    {
        var property = Property.ForAll(Generate.Constant(0), x => x == 0);
        var options = Options with { Replay = new Replay(42, 0) };
        var result = property.Check(options);

        Assert.Equal(1, result.TestsRun);
        Assert.Equal(0, result.Diagnostics!.FreshAttempts);
        Assert.False(result.Diagnostics.HasHighDiscardRate);
        Assert.Empty(result.Diagnostics.Inputs);
        Assert.Equal(property.Check(options with { Diagnostics = false }).ToString(), result.ToString());
    }

    [Fact]
    public void Check_WithManyWarnings_ShouldBoundOnlyTheTextReport()
    {
        var property = Property.ForAll(Generate.Constant((0, 0, 0, 0, 0, 0)), _ => true);
        var result = property.Check(Options);

        Assert.Equal(6, result.Diagnostics!.Inputs.Count);
        Assert.All(result.Diagnostics.Inputs, input => Assert.Equal(InputWarning.AlwaysZero, input.Warning));
        Assert.Contains("Item5 was 0", result.ToString());
        Assert.DoesNotContain("Item6", result.ToString());
        Assert.Contains("1 more omitted", result.ToString());
    }

    [Fact]
    public void Check_WhenCoverageFails_ShouldShowBothTheShortfallAndTheInputWarning()
    {
        var property = Property.ForAll(Generate.Constant(0), x => Property.Cover(x > 0, 50, "positive"));
        var result = property.Check(Options with { CoverageConfidence = Confidence.Default });

        Assert.Equal(PropertyOutcome.InsufficientCoverage, result.Outcome);
        Assert.Contains("Only 0% positive", result.ToString());
        Assert.Contains("Int32 was 0 in all 100 passes.", result.ToString());
    }
}
