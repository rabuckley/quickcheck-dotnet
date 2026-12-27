using System.Collections;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace QuickCheck.Tests;

public sealed class ReportMaxItemsTests
{
    private sealed class ComputedCount : IReadOnlyCollection<int>
    {
        public bool WasCounted { get; private set; }

        public int Count
        {
            get
            {
                WasCounted = true;
                return this.Count();
            }
        }

        public IEnumerator<int> GetEnumerator() => Enumerable.Repeat(7, 5).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static IEnumerable<int> Forever()
    {
        while (true)
        {
            yield return 7;
        }
    }

    private static string Printed<T>(T value, int maxItems) => Property
        .ForAll(Generate.Constant(value), static _ => false)
        .Check(new CheckOptions { Seed = 1, Report = new ReportOptions { MaxItems = maxItems } })
        .Minimal!.ToString();

    [Fact]
    public void Check_WithMoreItemsThanTheDefaultLimit_ShouldReportHowManyItLeftOut()
    {
        // Arrange
        var property = Property.ForAll(Generate.Between(1, 9).Array(minLength: 150, maxLength: 150), static x => x.Length < 150);
        var ones = string.Join(", ", Enumerable.Repeat("1", 100));

        // Act
        var limited = property.Check(new CheckOptions { Seed = 1 });
        var raised = property.Check(new CheckOptions { Seed = 1, Report = new ReportOptions { MaxItems = 150 } });

        // Assert
        Assert.Contains($"Minimal counterexample: [{ones}, … 50 more]", limited.ToString());
        Assert.Contains($"Minimal counterexample: [{ones}, {string.Join(", ", Enumerable.Repeat("1", 50))}]", raised.ToString());
    }

    [Fact]
    public void Report_ShouldLimitEachCollectionSeparately()
    {
        Assert.Equal("[[1, 2, … 1 more], [4, 5], … 2 more]", Printed(new int[][] { [1, 2, 3], [4, 5], [6], [] }, 2));
    }

    [Fact]
    public void Report_WithCollectionsThatStoreTheirCount_ShouldSayHowManyItemsAreMissing()
    {
        Assert.Equal("[7, … 2 more]", Printed(new List<int> { 7, 8, 9 }, 1));
        Assert.Equal("[7, … 2 more]", Printed(new HashSet<int> { 7, 8, 9 }, 1));
        Assert.Equal("[7: 1, … 1 more]", Printed(new Dictionary<int, int> { [7] = 1, [8] = 2 }, 1));
        Assert.Equal("[7, … 2 more]", Printed(new ReadOnlyMemory<int>([7, 8, 9]), 1));
        Assert.Equal("[7, … 2 more]", Printed(ImmutableArray.Create(7, 8, 9), 1));
        Assert.EndsWith(", … 2 more]", Printed(new[] { 7, 8, 9 }.ToFrozenSet(), 1));
    }

    [Fact]
    public void Report_WithASequenceWhoseCountIsUnknown_ShouldNotSayHowManyItemsAreMissing()
    {
        Assert.Equal("[7, 7, …]", Printed(Forever(), 2));
    }

    [Fact]
    public void Report_WithACollectionThatMayComputeItsCount_ShouldNotAskForIt()
    {
        // Arrange
        var items = new ComputedCount();

        // Act & Assert
        Assert.Equal("[7, 7, …]", Printed(items, 2));
        Assert.False(items.WasCounted);
        Assert.Equal("[a, …]", Printed(Regex.Matches("aaa", "a"), 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void MaxItems_WhenNotPositive_ShouldThrow(int value)
    {
        // Act
        ReportOptions Act() => new() { MaxItems = value };

        // Assert
        Assert.Throws<ArgumentOutOfRangeException>(Act);
    }
}
