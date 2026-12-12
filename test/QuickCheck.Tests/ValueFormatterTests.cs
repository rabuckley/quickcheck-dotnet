using System.Text;

namespace QuickCheck.Tests;

public sealed class ValueFormatterTests
{
    private sealed record Order(string Id, List<int> Quantities, Order? Parent);

    private sealed record Custom(int X)
    {
        public override string ToString() => "custom";
    }

    private readonly record struct Point(int X, int Y);

    private sealed record Empty;

    private sealed record Shipment(int Weight)
    {
        public string Carrier = "post";
        public bool Fragile;
    }

    private abstract record Shape(string Name);

    private sealed record Circle(int Radius, string Name) : Shape(Name);

    private sealed class Explosive
    {
        public override string ToString() => throw new InvalidOperationException("boom");
    }

    private sealed record Faulty(int Before)
    {
        public int Broken => throw new NotSupportedException("no");

        public int After => 2;
    }

    private sealed record Node(int Id)
    {
        public Node? Next;
    }

    private sealed class ThrowingMessageException : Exception
    {
        public override string Message => throw new InvalidOperationException("message");
    }

    private static IEnumerable<int> Countdown()
    {
        yield return 3;
        yield return 2;
        throw new InvalidOperationException("stalled");
    }

    [Fact]
    public void Format_WithRunes_ShouldShowTheCodePointEvenForInvisibleCharacters()
    {
        Assert.Equal("U+0000", ValueFormatter.Format(new Rune(0)));
        Assert.Equal("U+0301", ValueFormatter.Format(new Rune(0x301)));
        Assert.Equal("U+1F600", ValueFormatter.Format(new Rune(0x1F600)));
    }

    [Fact]
    public void Format_WithRecords_ShouldExpandTheirMembersAndFormatNestedValues()
    {
        // Arrange
        var order = new Order("a\"b", [1, 2], new Order("", [], null));

        // Act
        var formatted = ValueFormatter.Format(order);

        // Assert
        Assert.Equal(
            "Order { Id = \"a\\\"b\", Quantities = [1, 2], Parent = Order { Id = \"\", Quantities = [], Parent = null } }",
            formatted);
        Assert.Equal("Point { X = 1, Y = -2 }", ValueFormatter.Format(new Point(1, -2)));
        Assert.Equal("Empty { }", ValueFormatter.Format(new Empty()));
        Assert.Equal("Circle { Name = \"c\", Radius = 3 }", ValueFormatter.Format(new Circle(3, "c")));
    }

    [Fact]
    public void Format_WithPublicFields_ShouldExpandThemAlongsideProperties()
    {
        // Arrange
        var shipment = new Shipment(2) { Fragile = true };

        // Act
        var formatted = ValueFormatter.Format(shipment);

        // Assert
        Assert.Equal("Shipment { Weight = 2, Carrier = \"post\", Fragile = true }", formatted);
    }

    [Fact]
    public void Format_WithDateAndTimeValues_ShouldPrintIsoFormWithTicks()
    {
        // Arrange
        var midnight = new DateTime(2000, 1, 1);

        // Act & Assert
        Assert.Equal("2000-01-01T00:00:00", ValueFormatter.Format(midnight));
        Assert.Equal("2000-01-01T00:00:00.0000001", ValueFormatter.Format(midnight.AddTicks(1)));
        Assert.Equal("2000-01-01T00:00:00Z", ValueFormatter.Format(DateTime.SpecifyKind(midnight, DateTimeKind.Utc)));
        Assert.Equal("2000-01-01T00:00:00+00:00", ValueFormatter.Format(new DateTimeOffset(midnight, TimeSpan.Zero)));
        Assert.Equal("2000-01-01T00:00:00.5-05:30", ValueFormatter.Format(new DateTimeOffset(midnight.AddMilliseconds(500), new TimeSpan(-5, -30, 0))));
        Assert.Equal("2000-01-01", ValueFormatter.Format(new DateOnly(2000, 1, 1)));
        Assert.Equal("13:47:22.5", ValueFormatter.Format(new TimeOnly(13, 47, 22, 500)));
        Assert.Equal("00:00:00", ValueFormatter.Format(TimeOnly.MinValue));
        Assert.Equal("00:00:00.0000001", ValueFormatter.Format(TimeSpan.FromTicks(1)));
        Assert.Equal("00000000-0000-0000-0000-000000000000", ValueFormatter.Format(Guid.Empty));
    }

    [Fact]
    public void Format_WithFloatingPointValues_ShouldPrintTheShortestRoundTripFormAndSpecialValues()
    {
        // Act & Assert
        Assert.Equal("0.1", ValueFormatter.Format(0.1));
        Assert.Equal("5E-324", ValueFormatter.Format(double.Epsilon));
        Assert.Equal("-0", ValueFormatter.Format(-0.0));
        Assert.Equal("NaN", ValueFormatter.Format(float.NaN));
        Assert.Equal("Infinity", ValueFormatter.Format(Half.PositiveInfinity));
        Assert.Equal("-Infinity", ValueFormatter.Format(double.NegativeInfinity));
        Assert.Equal("1.00", ValueFormatter.Format(1.00m));
        Assert.Equal("0.0000000000000000000000000001", ValueFormatter.Format(new decimal(lo: 1, mid: 0, hi: 0, isNegative: false, scale: 28)));
    }

    [Fact]
    public void Format_WithKeyValuePairsAndDictionaries_ShouldFormatKeysAndValues()
    {
        // Arrange
        // The multi-entry case uses a pair sequence rather than a dictionary: both format through
        // the ordinary collection path, and Dictionary does not guarantee enumeration order.
        var pairs = new KeyValuePair<string, int>[] { new("a", 1), new("b", 2) };
        var dictionary = new Dictionary<string, int> { ["a"] = 1 };
        var nested = new KeyValuePair<char, List<int>>('a', [1, 2]);

        // Act & Assert
        Assert.Equal("\"a\": 1", ValueFormatter.Format(new KeyValuePair<string, int>("a", 1)));
        Assert.Equal("[\"a\": 1, \"b\": 2]", ValueFormatter.Format(pairs));
        Assert.Equal("[\"a\": 1]", ValueFormatter.Format(dictionary));
        Assert.Equal("'a': [1, 2]", ValueFormatter.Format(nested));
    }

    [Fact]
    public void Format_WithTuples_ShouldFlattenTheRestFieldAndFormatTheirItems()
    {
        // Arrange
        // A tuple past seven items is a ValueTuple whose eighth slot holds another tuple. ITuple
        // reports that nesting flat, so the rendering shows eight items rather than a trailing "(8)".
        var eight = (1, 2, 3, 4, 5, 6, 7, 8);
        var nested = (1, ("a", 'b'));

        // Act & Assert
        Assert.Equal("(1, 2, 3, 4, 5, 6, 7, 8)", ValueFormatter.Format(eight));
        Assert.Equal("(1, (\"a\", 'b'))", ValueFormatter.Format(nested));
        Assert.Equal("(1, null)", ValueFormatter.Format((1, (string?)null)));
    }

    [Fact]
    public void Format_WithHandWrittenToString_ShouldUseIt()
    {
        // Arrange
        var custom = new Custom(1);

        // Act
        var formatted = ValueFormatter.Format(custom);

        // Assert
        Assert.Equal("custom", formatted);
    }

    [Fact]
    public void Format_WithThrowingToString_ShouldPrintThePlaceholderInItsSlot()
    {
        // Arrange
        var items = new object[] { 1, new Explosive(), 3 };

        // Act
        var formatted = ValueFormatter.Format(items);

        // Assert
        Assert.Equal("[1, <Explosive threw InvalidOperationException: boom>, 3]", formatted);
    }

    [Fact]
    public void Format_WithThrowingMember_ShouldKeepTheRecordsOtherMembers()
    {
        // Act
        var formatted = ValueFormatter.Format(new Faulty(1));

        // Assert
        Assert.Equal("Faulty { Before = 1, Broken = <threw NotSupportedException: no>, After = 2 }", formatted);
    }

    [Fact]
    public void Format_WithThrowingEnumerator_ShouldReplaceThePartialCollection()
    {
        // Act
        var formatted = ValueFormatter.Format((1, Countdown()));

        // Assert
        Assert.Matches(@"^\(1, <\S+ threw InvalidOperationException: stalled>\)$", formatted);
    }

    [Fact]
    public void Format_WithThrowingExceptionMessage_ShouldDescribeTheExceptionByType()
    {
        // Act
        var formatted = ValueFormatter.Format(new object[] { new Explosive() });

        // Assert
        Assert.Equal("[<Explosive threw InvalidOperationException: boom>]", formatted);
        Assert.Equal("<Message threw>", ValueFormatter.SafeMessage(new ThrowingMessageException()));
    }

    [Fact]
    public void Format_WithSelfContainingValues_ShouldPrintCycleWhereTheyRecur()
    {
        // Arrange
        var list = new List<object>();
        list.Add(list);
        var first = new Node(1);
        var second = new Node(2) { Next = first };
        first.Next = second;

        // Act & Assert
        Assert.Equal("[<cycle>]", ValueFormatter.Format(list));
        Assert.Equal("Node { Id = 1, Next = Node { Id = 2, Next = <cycle> } }", ValueFormatter.Format(first));
    }

    [Fact]
    public void Format_WithASharedReference_ShouldExpandItEachTime()
    {
        // Arrange
        // Only an ancestor counts as a cycle: the same object under two siblings is printed twice.
        var shared = new List<int> { 1 };

        // Act
        var formatted = ValueFormatter.Format(new[] { shared, shared });

        // Assert
        Assert.Equal("[[1], [1]]", formatted);
    }

    [Fact]
    public void Format_WithNestingPastMaxDepth_ShouldTruncateRatherThanOverflow()
    {
        // Arrange
        object nested = new List<object>();

        for (var i = 0; i < 10_000; i++)
        {
            nested = new List<object> { nested };
        }

        // Act
        var formatted = ValueFormatter.Format(nested);

        // Assert
        Assert.Equal(new string('[', ValueFormatter.MaxDepth) + "…" + new string(']', ValueFormatter.MaxDepth), formatted);
    }
}
