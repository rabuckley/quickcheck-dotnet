using System.Globalization;

namespace QuickCheck.Tests;

public sealed class GeneratorInspectionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(42)]
    [InlineData(7654)]
    public void Inspect_WithFilteredDraws_ShouldProjectEachSampleExactlyOnce(int seed)
    {
        var generator = Generate.Between(1, 100).Where(static x => x <= 6);
        var projected = new List<int>();

        var inspection = generator.Inspect(x =>
        {
            projected.Add(x);
            return x;
        }, count: 100, seed: (ulong)seed);

        Assert.Equal(generator.Sample(100, (ulong)seed), projected);
        Assert.Equal((ulong)seed, inspection.Seed);
        Assert.Equal(100, inspection.RequestedCount);
        Assert.True(inspection.IsComplete);
        Assert.Equal(inspection.RequestedCount, inspection.AcceptedCount);
        Assert.True(inspection.Discards > 0);
        Assert.Equal(inspection.Discards, inspection.DiscardsByReason[DiscardReason.Filter]);
        Assert.Equal(projected.Min(), inspection.Distribution.Minimum);
        Assert.Equal(projected.Order().ElementAt(49), inspection.Distribution.Median);
        Assert.Equal(projected.Max(), inspection.Distribution.Maximum);
    }

    [Fact]
    public void Inspect_WithListLengths_ShouldSummarizeTheSeededSample()
    {
        var lists = Generate.Integer<int>().List();

        var inspection = lists.Inspect(static xs => xs.Count, seed: 42);

        Assert.Equal(100, inspection.AcceptedCount);
        Assert.Equal(17, inspection.Distribution.ZeroCount);
        Assert.Contains("0–17, p25 1, median 3, p75 8, p95 13, 17% zero, non-zero 1–17, median 5, p95 13", inspection.ToString());
    }

    [Fact]
    public void Inspect_WithImpossibleFilter_ShouldReportExhaustionWhileSampleStillThrows()
    {
        var generator = Generate.Constant(1).Where(static _ => false);

        var inspection = generator.Inspect(static x => x, count: 1);

        Assert.False(inspection.IsComplete);
        Assert.Equal(0, inspection.AcceptedCount);
        Assert.Equal(200, inspection.Discards);
        Assert.Equal(200, inspection.DiscardsByReason[DiscardReason.Filter]);
        Assert.Throws<InvalidOperationException>(() => generator.Sample(1));
        Assert.Throws<NotSupportedException>(() => ((IDictionary<DiscardReason, int>)inspection.DiscardsByReason).Clear());
    }

    [Fact]
    public void Inspect_WithZeroRequested_ShouldReturnAnEmptyDistributionWithoutDrawing()
    {
        var generator = Generate.From<int>(static _ => throw new InvalidOperationException());

        var inspection = generator.Inspect(static x => x, count: 0);

        Assert.True(inspection.IsComplete);
        Assert.Equal(0, inspection.AcceptedCount);
        Assert.Empty(inspection.DiscardsByReason);
        Assert.Null(inspection.Distribution.Minimum);
        Assert.Null(inspection.Distribution.Maximum);
        Assert.Null(inspection.Distribution.Median);
        Assert.False(inspection.Distribution.PercentilesEstimated);
        Assert.DoesNotContain("%", inspection.ToString());
    }

    [Fact]
    public void Inspect_WithInvalidInput_ShouldRejectItBeforeDrawing()
    {
        var generator = Generate.From<int>(static _ => throw new InvalidOperationException());

        Assert.Throws<ArgumentOutOfRangeException>("count", () => generator.Inspect(static x => x, count: -1));
        Assert.Throws<OverflowException>(() => generator.Inspect(static x => x, count: int.MaxValue));
        Assert.Throws<ArgumentNullException>("projection", () => generator.Inspect<int>(null!));
        Assert.Throws<NotSupportedException>(() => generator.Inspect(static x => new { x }));
    }

    [Fact]
    public void Inspect_WhenGenerationOrProjectionThrows_ShouldPropagateTheError()
    {
        var failure = new InvalidOperationException();
        var broken = Generate.From<int>(_ => throw failure);
        var constant = Generate.Constant(1);

        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => broken.Inspect(static x => x)));
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => constant.Inspect<int>(_ => throw failure)));
        Assert.Throws<DiscardException>(() => constant.Inspect(x =>
        {
            Property.Assume(false);
            return x;
        }));
    }

    [Fact]
    public void Inspect_WithNullableFloatingPoint_ShouldSeparateNullsAndNonFiniteValues()
    {
        var values = InspectValues<double?>(null, double.NaN, double.PositiveInfinity, double.NegativeInfinity, -0D, 3D);

        Assert.Equal(6, values.Count);
        Assert.Equal(1, values.NullCount);
        Assert.Equal(3, values.NonFiniteCount);
        Assert.Equal(1, values.ZeroCount);
        Assert.Equal(0D, values.Minimum);
        Assert.Equal(0D, values.Median);
        Assert.Equal(3D, values.Maximum);
        Assert.Contains("20% zero", values.ToString());
        Assert.Contains("60% non-finite", values.ToString());
        Assert.Contains("16.7% null", values.ToString());
        Assert.Null(InspectValues(Half.NaN, Half.NegativeInfinity).Minimum);
        Assert.Null(InspectValues(float.NaN, float.PositiveInfinity).Median);
    }

    [Fact]
    public void Inspect_WithDifferentRepresentationsOfZero_ShouldReportOneZeroWhateverTheOrder()
    {
        Distribution[] distributions =
        [
            InspectValues(-0D, 0D, 3D), InspectValues(0D, -0D, 3D),
            InspectValues(-0F, 0F, 3F), InspectValues(Half.NegativeZero, Half.Zero, (Half)3),
            InspectValues(0.00M, 0M, 3M), InspectValues(0M, 0.00M, 3M)
        ];

        Assert.All(distributions, values => Assert.StartsWith("0–3, p25 0, median 0,", values.ToString()));
        Assert.Equal("0, 100% zero", InspectValues(-0D).ToString());
    }

    [Fact]
    public void Inspect_WithLargeOrPreciseNumbers_ShouldReturnExactNearestRanks()
    {
        var max = UInt128.MaxValue;

        var values = InspectValues(max - 1, max, max - 3, max - 2);

        Assert.Equal(max - 3, values.Percentile(0));
        Assert.Equal(max - 3, values.Percentile(25));
        Assert.Equal(max - 2, values.Percentile(26));
        Assert.Equal(max - 2, values.Median);
        Assert.Equal(max - 1, values.Percentile(75));
        Assert.Equal(max, values.Percentile(100));
        Assert.Throws<ArgumentOutOfRangeException>(() => values.Percentile(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => values.Percentile(101));
        Assert.Equal(decimal.MaxValue - 1, InspectValues(decimal.MaxValue, decimal.MaxValue - 1).Median);
        Assert.Equal(long.MaxValue - 1, InspectValues(long.MaxValue, long.MaxValue - 1).Minimum);
    }

    [Fact]
    public void Inspect_WithZerosBetweenNegativeAndPositiveValues_ShouldRankBothPopulations()
    {
        var values = InspectValues<double?>(-5, 0, null, -3, -0D, 0, 0, 7, 9, double.NaN);

        Assert.Equal(-3D, values.Percentile(25));
        Assert.Equal(0D, values.Percentile(26));
        Assert.Equal(0D, values.Percentile(75));
        Assert.Equal(7D, values.Percentile(76));
        Assert.Equal(-3D, values.NonZeroMedian);
        Assert.Equal(9D, values.NonZeroP95);
        Assert.Null(InspectValues(0, 0).NonZeroMedian);
        Assert.Null(InspectValues(0, 0).NonZeroP95);
    }

    [Fact]
    public void Inspect_WithMoreThan4096Numbers_ShouldStillGiveExactPercentiles()
    {
        var values = InspectValues(Enumerable.Range(1, 4097).ToArray());

        Assert.False(values.PercentilesEstimated);
        Assert.Equal(2049, values.Median);
        Assert.Equal(3893, values.Percentile(95));
    }

    [Fact]
    public void Inspect_WithDiscreteValues_ShouldCountNonNullCategoriesAndEscapeProjectedStrings()
    {
        var flags = InspectValues<bool?>(false, null, true, true);
        var days = InspectValues(DayOfWeek.Friday, DayOfWeek.Sunday, DayOfWeek.Friday);
        var strings = InspectValues("x\n", "X\n", "x\n");

        Assert.Null(flags.Minimum);
        Assert.Equal(0, flags.ZeroCount);
        Assert.Equal(1, flags.NullCount);
        Assert.Equal(2, flags.Frequencies["true"]);
        Assert.Equal(1, flags.Frequencies["false"]);
        Assert.Equal(2, days.Frequencies["Friday"]);
        Assert.Equal(2, strings.Frequencies["x\n"]);
        Assert.Equal(1, strings.Frequencies["X\n"]);
        Assert.Contains("\"x\\n\" 66.7%", strings.ToString());
        Assert.Throws<NotSupportedException>(() => ((IDictionary<string, int>)strings.Frequencies).Clear());
    }

    [Fact]
    public void Inspect_WithManyCategories_ShouldRankByFrequencyThenOrdinalKey()
    {
        var names = Enumerable.Range(0, 18).Reverse().Select(static i => $"category{i:D2}");

        var values = InspectValues([.. names, "other", "other"]);

        Assert.Equal(16, values.Frequencies.Count);
        Assert.Equal(2, values.Frequencies["other"]);
        Assert.Contains("category14", values.Frequencies.Keys);
        Assert.DoesNotContain("category15", values.Frequencies.Keys);
        Assert.Equal(3, values.OtherCount);
        Assert.Equal(values.Count, values.Frequencies.Values.Sum() + values.OtherCount);
        Assert.Contains("other categories 15% (showing the 16 most frequent)", values.ToString());
    }

    [Fact]
    public void Inspect_WithThousandsOfCategories_ShouldMeasureDiversityBeforeGroupingAndExcludeNulls()
    {
        var index = 0;
        var inspection = Generate.Constant(0).Inspect(_ => index++ switch
        {
            0 => null,
            <= 5000 => $"item{index}",
            _ => "late"
        }, count: 5101);

        Assert.Equal(100, inspection.Distribution.Frequencies["late"]);
        Assert.Equal(4985, inspection.Distribution.OtherCount);
        Assert.Equal(5100d * 5100 / (5000 + 100 * 100), inspection.EffectiveCategoryCount);
    }

    [Fact]
    public void Inspect_WithoutNonNullCategories_ShouldHaveNoEffectiveCategoryCount()
    {
        var generator = Generate.Constant(0);
        Assert.Null(generator.Inspect(static x => x).EffectiveCategoryCount);
        Assert.Null(generator.Inspect(static _ => (bool?)null).EffectiveCategoryCount);
        Assert.Null(generator.Inspect(static _ => true, count: 0).EffectiveCategoryCount);
        Assert.Equal(1d, generator.Inspect(static _ => true).EffectiveCategoryCount);
    }

    [Fact]
    public void Inspect_WithUnnamedEnums_ShouldUseCultureIndependentKeysEvenForFlagCombinations()
    {
        var original = CultureInfo.CurrentCulture;
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "minus";
        try
        {
            CultureInfo.CurrentCulture = culture;

            var days = InspectValues((DayOfWeek)(-1));
            var permissions = InspectValues(FileAttributes.Hidden | FileAttributes.System, FileAttributes.Hidden);

            Assert.Equal(1, days.Frequencies["0xFFFFFFFF"]);
            Assert.Equal(1, permissions.Frequencies["0x00000006"]);
            Assert.Equal(1, permissions.Frequencies["Hidden"]);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Inspect_WithLongStringCategories_ShouldAbbreviateOnlyThePrintedRepresentation()
    {
        var category = new string('x', 1000);

        var values = InspectValues(category);

        Assert.Equal(1, values.Frequencies[category]);
        Assert.DoesNotContain(category, values.ToString());
        Assert.Contains("…", values.ToString());
    }

    [Fact]
    public void Inspect_WithASurrogatePairAtTheAbbreviationLimit_ShouldNotPrintHalfOfIt()
    {
        var prefix = new string('x', 63);

        Assert.Contains($"\"{prefix}…\"", InspectValues(prefix + "😀 and more").ToString());
    }

    private static Distribution InspectValues<T>(params T[] values)
    {
        var index = 0;
        return Generate.Constant(0).Inspect(_ => values[index++], count: values.Length).Distribution;
    }
}
