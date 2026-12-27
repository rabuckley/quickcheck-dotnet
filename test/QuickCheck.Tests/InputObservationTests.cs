using System.Collections;
using System.Runtime.CompilerServices;

namespace QuickCheck.Tests;

public sealed class InputObservationTests
{
    private static readonly CheckOptions Options = new() { Diagnostics = true, Seed = 42 };

    [Fact]
    public async Task CheckAsync_WithMutation_ShouldObserveOnlyTheCompletedInputBeforeTheBody()
    {
        var generator = Generate.Constant(12).Select(value => new Mutable(value));

        var result = await Property.ForAll(generator, async input =>
        {
            input.Items.Clear();
            await Task.Yield();
            input.Amount = 0;
        }).CheckAsync(Options);

        result.ThrowIfFailed();
        var inputs = result.Diagnostics!.Inputs;
        Assert.Equal(["Mutable.Amount", "Mutable.Items"], inputs.Select(input => input.Path));
        Assert.Equal(24, inputs[0].Distribution.Minimum);
        Assert.True(inputs[1].IsLength);
        Assert.Equal(2, inputs[1].Distribution.Minimum);
        Assert.All(inputs, input => Assert.Null(input.Warning));
    }

    [Fact]
    public void Check_WithNullPasses_ShouldCountEmptyAndNonEmptyDiscardsAsPresent()
    {
        var attempt = 0;
        var generator = Generate.Constant(0).Select(_ => attempt++ switch
        {
            0 => "",
            1 => "private",
            _ => null
        });

        var result = Property.ForAll(generator, text => Property.Assume(text is null)).Check(Options);

        var input = Assert.Single(result.Diagnostics!.Inputs);
        Assert.Equal("String", input.Path);
        Assert.True(input.IsLength);
        Assert.Equal(InputWarning.AlwaysNull, input.Warning);
        Assert.Equal(100, input.Distribution.NullCount);
        Assert.Equal(0, input.Distribution.ZeroCount);
        Assert.Equal(2, input.DiscardedObservedCount);
        Assert.Equal(2, input.DiscardedNonNullCount);
        Assert.Equal(1, input.DiscardedNonZeroCount);
        Assert.Contains("Non-null  2/102 (2%) at body entry, 0/100 (0%) in passes", result.ToString());
    }

    [Fact]
    public void Check_WithNullableNumbers_ShouldKeepNullSeparateFromZeroAndMissing()
    {
        var attempt = 0;
        var generator = Generate.Constant(0).Select(_ => attempt++ % 2 == 0 ? null : (int?)0);

        var result = Property.ForAll(generator, _ => true).Check(Options);

        var input = Assert.Single(result.Diagnostics!.Inputs);
        Assert.Equal(100, input.Distribution.Count);
        Assert.Equal(50, input.Distribution.NullCount);
        Assert.Equal(50, input.Distribution.ZeroCount);
        Assert.Null(input.Warning);
    }

    [Fact]
    public void Check_WithFilteredCategories_ShouldKeepCountsWithoutTreatingThemAsNumbers()
    {
        var generator = Generate.Elements((false, DayOfWeek.Friday), (true, DayOfWeek.Monday));

        var result = Property.ForAll(generator, pair => Property.Assume(pair.Item1)).Check(Options);

        Assert.True(result.Discards > 0);
        var inputs = result.Diagnostics!.Inputs;
        Assert.Equal(100, inputs[0].Distribution.Frequencies["true"]);
        Assert.Equal(100, inputs[1].Distribution.Frequencies["Monday"]);
        Assert.All(inputs, input =>
        {
            Assert.Null(input.Warning);
            Assert.Equal(result.Discards, input.DiscardedNonNullCount);
            Assert.Equal(0, input.DiscardedNonZeroCount);
            Assert.Equal((double)result.Discards / (100 + result.Discards), input.CategoryDistance);
        });
    }

    [Fact]
    public void Check_WithOverlappingCategories_ShouldComparePassesWithAllBodyInputsIncludingNulls()
    {
        bool?[] values = [null, true, true, false, true];
        var index = 0;
        var generator = Generate.From(_ => values[index++]);
        var result = Property.ForAll(generator, _ => Property.Assume(index is 2 or 5))
            .Check(Options with { RunCount = 2 });

        var input = Assert.Single(result.Diagnostics!.Inputs);
        Assert.Equal(0.4, input.CategoryDistance);
        Assert.Contains("true  3/5 (60%) at body entry, 2/2 (100%) in passes, up 40 percentage points.", result.ToString());
    }

    [Fact]
    public void Check_WhenACategoryChangesAsMuchAsNull_ShouldReportBoth()
    {
        bool?[] values = [true, false, null, true];
        var index = 0;
        var generator = Generate.From(_ => values[index++]);
        var result = Property.ForAll(generator, _ => Property.Assume(index > 2))
            .Check(Options with { RunCount = 2 });

        var report = result.ToString();
        Assert.Contains("Non-null  3/4 (75%) at body entry, 1/2 (50%) in passes, down 25 percentage points.", report);
        Assert.Contains("false  1/4 (25%) at body entry, 0/2 (0%) in passes, down 25 percentage points.", report);
    }

    [Fact]
    public void Check_WhenNullChangesMoreThanAnyCategory_ShouldStillReportTheCategory()
    {
        bool?[] values = [null, null, true, true, true, false];
        var index = 0;
        var generator = Generate.From(_ => values[index++]);
        var result = Property.ForAll(generator, x => Property.Assume(x.HasValue))
            .Check(Options with { RunCount = 4 });

        var report = result.ToString();
        Assert.Contains("Non-null  4/6 (66.7%) at body entry, 4/4 (100%) in passes, up 33.3 percentage points.", report);
        Assert.Contains("true  3/6 (50%) at body entry, 3/4 (75%) in passes, up 25 percentage points.", report);
    }

    [Fact]
    public void Check_WhenEveryNonNullValueIsOneCategory_ShouldReportTheChangeOnce()
    {
        DayOfWeek?[] values = [null, DayOfWeek.Friday];
        var index = 0;
        var generator = Generate.From(_ => values[index++]);
        var result = Property.ForAll(generator, x => Property.Assume(x.HasValue))
            .Check(Options with { RunCount = 1 });

        var report = result.ToString();
        Assert.Contains("Non-null  1/2 (50%) at body entry", report);
        Assert.DoesNotContain("Friday  1/2", report);
    }

    [Fact]
    public void Check_WhenOneCategoryDisappears_ShouldNameItEvenWhenSeveralOthersGain()
    {
        DayOfWeek[] days = [DayOfWeek.Friday, DayOfWeek.Monday, DayOfWeek.Friday, DayOfWeek.Tuesday];
        var index = 0;
        var generator = Generate.From(_ => days[index++]);
        var result = Property.ForAll(generator, day => Property.Assume(day != DayOfWeek.Friday))
            .Check(Options with { RunCount = 2 });

        Assert.Equal(0.5, Assert.Single(result.Diagnostics!.Inputs).CategoryDistance);
        Assert.Contains("Friday  2/4 (50%) at body entry, 0/2 (0%) in passes, down 50 percentage points.", result.ToString());
    }

    [Fact]
    public void Check_WithUniqueCategories_ShouldRankByTheLargestIndividualChange()
    {
        var index = 0;
        var generator = Generate.From(_ =>
        {
            var day = (DayOfWeek)index++;
            return (day, day < DayOfWeek.Tuesday ? 1 : 2);
        });
        var result = Property.ForAll(generator, pair => Property.Assume(pair.Item1 >= DayOfWeek.Wednesday))
            .Check(Options with { RunCount = 3 });

        Assert.Equal(0.5, result.Diagnostics!.Inputs[0].CategoryDistance);
        var report = result.ToString();
        Assert.Contains($"Distribution across 3 passes{Environment.NewLine}  Item2", report);
        Assert.Contains("Friday  1/6 (16.7%) at body entry, 1/3 (33.3%) in passes, up 16.7 percentage points.", report);
    }

    [Fact]
    public void Check_WithMoreCategoriesThanTracked_ShouldFindALateFrequentValueAndBoundTheError()
    {
        var index = 0;
        var generator = Generate.From(_ => index++ switch
        {
            0 => DayOfWeek.Sunday,
            <= 100 => DayOfWeek.Friday,
            <= 4196 => (DayOfWeek)index,
            _ => DayOfWeek.Monday
        });
        var result = Property.ForAll(generator, day => Property.Assume(day != DayOfWeek.Sunday))
            .Check(Options with { RunCount = 4300 });

        var input = Assert.Single(result.Diagnostics!.Inputs);
        var distribution = input.Distribution;
        Assert.Equal(1, distribution.FrequencyErrorBound);
        Assert.InRange(distribution.Frequencies["Friday"], 100 - distribution.FrequencyErrorBound, 100);
        Assert.InRange(distribution.Frequencies["Monday"], 104 - distribution.FrequencyErrorBound, 104);
        Assert.Equal(4300, distribution.OtherCount + distribution.Frequencies.Values.Sum());
        Assert.Contains("category counts may be low by up to 1 each", distribution.ToString());
        Assert.Null(input.CategoryDistance);
    }

    [Fact]
    public void Check_WithTiedValues_ShouldCompareWholeStepsAndRetainNumericPrecision()
    {
        const long middle = long.MaxValue - 1;
        long[] values = [middle - 1, middle, middle, middle + 1];
        var index = 0;
        var generator = Generate.From(_ => values[index++]);
        var result = Property.ForAll(generator, value => Property.Assume(value != middle))
            .Check(Options with { RunCount = 2 });

        var input = Assert.Single(result.Diagnostics!.Inputs);
        Assert.Equal(0.25, input.NumericDistance);
        Assert.Equal(middle - 1, input.NumericThreshold);
    }

    [Fact]
    public void Check_WhenPassesAndDiscardsHaveTheSameProportions_ShouldFindNoChange()
    {
        int[] values = [-1, 0, 0, 1, -1, 0, 0, 1];
        var index = 0;
        var generator = Generate.From(_ => values[index++]);
        var result = Property.ForAll(generator, _ => Property.Assume(index > 4))
            .Check(Options with { RunCount = 4 });

        Assert.Equal(0, Assert.Single(result.Diagnostics!.Inputs).NumericDistance);
        Assert.DoesNotContain("above", result.ToString());
    }

    [Theory]
    [InlineData(4097, 1)]
    [InlineData(1, 4097)]
    public void Check_WhenEitherSampleIsEstimated_ShouldOmitTheExactDistance(int passes, int discards)
    {
        var index = 0;
        var generator = Generate.From(_ => ++index <= discards ? -1 : 1);
        var result = Property.ForAll(generator, x => Property.Assume(x > 0))
            .Check(Options with { RunCount = passes, MaxDiscardRatio = discards });

        result.ThrowIfFailed();
        var input = Assert.Single(result.Diagnostics!.Inputs);
        Assert.Null(input.NumericDistance);
        Assert.Null(input.NumericThreshold);
    }

    [Fact]
    public void Check_WithStringAndArray_ShouldOnlyRecordLengths()
    {
        var property = Property.ForAll(Generate.Constant(("private", new int[2, 3])), _ => true);

        var result = property.Check(Options);

        var inputs = result.Diagnostics!.Inputs;
        Assert.Equal(["Item1", "Item2"], inputs.Select(input => input.Path));
        Assert.All(inputs, input => Assert.True(input.IsLength));
        Assert.Equal(7, inputs[0].Distribution.Minimum);
        Assert.Empty(inputs[0].Distribution.Frequencies);
        Assert.Equal(6, inputs[1].Distribution.Maximum);
        Assert.DoesNotContain("private", result.ToString());
    }

    [Fact]
    public void Check_WithLongReferenceTuple_ShouldNotInvokeAnOverriddenIndexerInTheTail()
    {
        var tail = new CustomTuple();
        var tuple = new Tuple<int, int, int, int, int, int, int, Tuple<int>>(1, 2, 3, 4, 5, 6, 7, tail);

        var result = Property.ForAll(Generate.Constant(tuple), _ => true).Check(Options);

        Assert.False(tail.Accessed);
        Assert.Equal(7, result.Diagnostics!.Inputs.Count);
        Assert.Equal(1, result.Diagnostics.OmittedCount);
    }

    [Fact]
    public void Check_WithUnknownCollectionImplementation_ShouldSkipItAndSuppressAnIncompleteWarning()
    {
        var unknown = new UnknownList();
        var attempt = 0;
        var generator = Generate.Constant(0).Select(_ => ++attempt switch
        {
            1 => (IReadOnlyList<int>)unknown,
            2 => new List<int>(),
            _ => Array.Empty<int>()
        });

        var result = Property.ForAll(generator, _ => true).Check(Options with { RunCount = 101 });

        Assert.False(unknown.Accessed);
        var input = Assert.Single(result.Diagnostics!.Inputs);
        Assert.Equal(100, input.Distribution.ZeroCount);
        Assert.Null(input.Warning);
    }

    [Fact]
    public void Check_WithNullableFormattedValues_ShouldKeepNullRatesAccurate()
    {
        var formatters = ReportFormatters.Empty.Add<string>(_ => "hidden").Add<DayOfWeek>(_ => "hidden");
        var options = Options with { Report = new ReportOptions { Formatters = formatters } };
        var attempt = 0;
        var generator = Generate.From(_ => attempt++ % 2 == 0
            ? (null, null, new Message(null!, 1))
            : ((string?)"private", (DayOfWeek?)DayOfWeek.Friday, new Message("private", 1)));

        var result = Property.ForAll(generator, _ => true).Check(options);

        var inputs = result.Diagnostics!.Inputs.Where(input => input.Path != "Item3.Number").ToArray();
        Assert.Equal(["Item1", "Item2", "Item3.Text"], inputs.Select(input => input.Path).Order());
        Assert.All(inputs, input =>
        {
            Assert.Equal(100, input.Distribution.Count);
            Assert.Equal(50, input.Distribution.NullCount);
            Assert.Equal(50, input.Distribution.UnmeasuredCount);
            Assert.Equal(0, input.Distribution.OtherCount);
            Assert.Equal("50% null, 50% not measured", input.Distribution.ToString());
            Assert.Null(input.Warning);
        });
        Assert.DoesNotContain("observed in", result.ToString());
    }

    [Fact]
    public void Check_WithUnmeasurableCollections_ShouldKeepNullRatesAccurate()
    {
        var unknown = new UnknownList();
        var attempt = 0;
        var generator = Generate.From(_ => (attempt++ % 4) switch
        {
            0 => (IReadOnlyList<int>?)null,
            1 => new List<int>(),
            _ => unknown
        });

        var result = Property.ForAll(generator!, _ => true).Check(Options);

        Assert.False(unknown.Accessed);
        var distribution = Assert.Single(result.Diagnostics!.Inputs).Distribution;
        Assert.Equal(0, distribution.NonFiniteCount);
        Assert.Contains("length  0, 100% empty, 25% null, 50% not measured", result.ToString());
    }

    [Fact]
    public void Check_WhenDiscardsHaveUnmeasuredValues_ShouldCountThemAsNonNullWithoutComparingCategories()
    {
        var formatters = ReportFormatters.Empty.Add<DayOfWeek>(_ => "hidden");
        var options = Options with { Report = new ReportOptions { Formatters = formatters } };
        var attempt = 0;
        var generator = Generate.From(_ => attempt++ % 3 == 0 ? (DayOfWeek?)DayOfWeek.Friday : null);

        var result = Property.ForAll(generator, _ => Property.Assume(attempt % 3 == 0)).Check(options);

        var input = Assert.Single(result.Diagnostics!.Inputs);
        Assert.Equal(InputWarning.AlwaysNull, input.Warning);
        Assert.Equal(result.Discards, input.DiscardedObservedCount);
        Assert.Equal(100, input.DiscardedNonNullCount);
        Assert.Null(input.CategoryDistance);
        Assert.DoesNotContain("No non-null value reached the body", result.ToString());
    }

    [Fact]
    public void Check_WithComputedAndFieldBackedGetters_ShouldOnlyInspectAutoPropertiesAndFields()
    {
        var value = new CustomGetters();

        var result = Property.ForAll(Generate.Constant(value), _ => true).Check(Options);

        Assert.False(value.Accessed);
        Assert.Equal(3, result.Diagnostics!.OmittedCount);
        Assert.Equal(["CustomGetters.Accessed", "CustomGetters.Auto"],
            result.Diagnostics.Inputs.Select(input => input.Path));
    }

    [Fact]
    public void Check_WithFormatters_ShouldSkipMatchingArgumentsAndMembersWithoutCallingFormatters()
    {
        var calls = 0;
        var formatters = ReportFormatters.Empty
            .Add<Mutable>(_ => (++calls).ToString())
            .Add<string>(_ => (++calls).ToString());
        var options = Options with { Report = new ReportOptions { Formatters = formatters } };
        var property = Property.ForAll(Generate.Constant(new Mutable(12)), Generate.Constant(new Message("private", 42)),
            (_, _) => true);

        var result = property.Check(options);

        Assert.Equal("Item2.Number", Assert.Single(result.Diagnostics!.Inputs).Path);
        Assert.Equal(3, result.Diagnostics.OmittedCount);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Check_WithWideArguments_ShouldShareThePathLimitInOrdinalMemberOrder()
    {
        var wide = Generate.Constant(new Wide());
        var property = Property.ForAll(wide, wide, Generate.Constant(17), (_, _, _) => true);

        var result = property.Check(Options);

        var inputs = result.Diagnostics!.Inputs;
        Assert.Equal(16, inputs.Count);
        Assert.Equal(5, result.Diagnostics.OmittedCount);
        Assert.Equal(["Item1.A", "Item2.A", "Item3", "Item1.B", "Item2.B"],
            inputs.Take(5).Select(input => input.Path));
        Assert.Equal(17, inputs[2].Distribution.Minimum);
    }

    [Theory]
    [InlineData(4096, false)]
    [InlineData(4097, true)]
    [InlineData(20000, true)]
    public void Check_WithLongRuns_ShouldKeepExactExtremaAndEstimateRanksBeyondTheLimit(int count, bool estimated)
    {
        var next = 0;
        var property = Property.ForAll(Generate.Constant(0).Select(_ => ++next), _ => true);

        var result = property.Check(Options with { RunCount = count });

        var distribution = Assert.Single(result.Diagnostics!.Inputs).Distribution;
        Assert.Equal(count, distribution.Count);
        Assert.Equal(1, distribution.Percentile(0));
        Assert.Equal(count, distribution.Percentile(100));
        Assert.Equal(estimated, distribution.PercentilesEstimated);
        Assert.Equal(distribution.Median, distribution.NonZeroMedian);
        Assert.Equal(distribution.Percentile(95), distribution.NonZeroP95);
        Assert.Equal(1, distribution.NonZeroMinimum);
        Assert.Equal(count, distribution.NonZeroMaximum);
        Assert.Equal(estimated, distribution.ToString().Contains("estimated"));
        Assert.InRange(Assert.IsType<int>(distribution.Median), count * 45 / 100, count * 55 / 100);
        Assert.InRange(Assert.IsType<int>(distribution.Percentile(95)), count * 90 / 100, count);

        next = 0;
        var repeat = property.Check(Options with { RunCount = count });
        Assert.Equal(distribution.ToString(), Assert.Single(repeat.Diagnostics!.Inputs).Distribution.ToString());
    }

    [Theory]
    [InlineData(5000, 10000)]
    [InlineData(4999, 2)]
    public void Check_WhenEstimatingSignedValues_ShouldPlaceZerosBetweenBothTails(int perTail, int zeros)
    {
        var next = 0;
        var generator = Generate.From(_ => ++next <= perTail ? -1 : next <= perTail + zeros ? 0 : 1);

        var result = Property.ForAll(generator, _ => true).Check(Options with { RunCount = 2 * perTail + zeros });

        var distribution = Assert.Single(result.Diagnostics!.Inputs).Distribution;
        Assert.True(distribution.PercentilesEstimated);
        Assert.Equal(-1, distribution.Percentile(10));
        Assert.Equal(0, distribution.Median);
        Assert.Equal(-1, distribution.NonZeroMedian);
        Assert.Equal(1, distribution.Percentile(90));
    }

    [Fact]
    public void Check_WhenEstimatingPercentiles_ShouldKeepTheExactZeroProportion()
    {
        var next = 0;
        var property = Property.ForAll(Generate.Constant(0).Select(_ => ++next % 2), _ => true);

        var result = property.Check(Options with { RunCount = 20000 });

        var distribution = Assert.Single(result.Diagnostics!.Inputs).Distribution;
        Assert.True(distribution.PercentilesEstimated);
        Assert.Equal(0, distribution.Median);
        Assert.Equal(1, distribution.Percentile(51));
        Assert.Equal(1, distribution.NonZeroMedian);
    }

    [Fact]
    public void Check_WithMostlyZeros_ShouldPreserveRareValuesExactly()
    {
        var next = 0;
        var property = Property.ForAll(Generate.Constant(0).Select(_ => Math.Max(0, ++next - 5000)), _ => true);

        var result = property.Check(Options with { RunCount = 5020 });

        var distribution = Assert.Single(result.Diagnostics!.Inputs).Distribution;
        Assert.False(distribution.PercentilesEstimated);
        Assert.Equal(5000, distribution.ZeroCount);
        Assert.Equal(0, distribution.Percentile(95));
        Assert.Equal(10, distribution.NonZeroMedian);
        Assert.Equal(19, distribution.NonZeroP95);
    }

    private sealed class Mutable(int initial)
    {
        public int Amount = initial * 2;
        public List<int> Items { get; } = [1, 2];
    }

    private sealed record Message(string Text, int Number);

    private sealed class CustomTuple() : Tuple<int>(8), ITuple
    {
        public bool Accessed;
        int ITuple.Length => throw Unexpected();
        object? ITuple.this[int index] => throw Unexpected();

        private Exception Unexpected()
        {
            Accessed = true;
            return new InvalidOperationException();
        }
    }

    private sealed record Wide(int J = 0, int I = 0, int H = 0, int G = 0, int F = 0,
        int E = 0, int D = 0, int C = 0, int B = 0, int A = 0);

    private sealed class CustomGetters
    {
        public bool Accessed;
        public int Auto { get; } = 10;
        public int Computed => Unexpected();
        public int this[int index] => Unexpected();
        public int Lazy { get => field == 0 ? Unexpected() : field; init; }

        public override string ToString() => Unexpected().ToString();

        private int Unexpected()
        {
            Accessed = true;
            throw new InvalidOperationException();
        }
    }

    private sealed class UnknownList : IReadOnlyList<int>
    {
        public bool Accessed;
        public int Count => throw Unexpected();
        public int this[int index] => throw Unexpected();
        public IEnumerator<int> GetEnumerator() => throw Unexpected();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private Exception Unexpected()
        {
            Accessed = true;
            return new InvalidOperationException();
        }
    }
}
