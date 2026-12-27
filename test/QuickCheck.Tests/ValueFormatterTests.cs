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

    private readonly struct Weight(int grams)
    {
        public int Grams { get; } = grams;
    }

    private sealed class Parcel
    {
        public string Label { get; init; } = "post";
        public string Hidden { private get; set; } = "secret";
        public int this[int index] => index;
        public Parcel? Next;
    }

    private class Redacted
    {
        public string Secret => "secret";
        public override string ToString() => "redacted";
    }

    private sealed class Derived : Redacted;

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
        var order = new Order("a\"b", [1, 2], new Order("", [], null));

        var formatted = ValueFormatter.Format(order);

        Assert.Equal(
            "Order { Id = \"a\\\"b\", Quantities = [1, 2], Parent = Order { Id = \"\", Quantities = [], Parent = null } }",
            formatted);
        Assert.Equal("Point { X = 1, Y = -2 }", ValueFormatter.Format(new Point(1, -2)));
        Assert.Equal("Empty { }", ValueFormatter.Format(new Empty()));
        Assert.Equal("Circle { Name = \"c\", Radius = 3 }", ValueFormatter.Format(new Circle(3, "c")));
    }

    [Fact]
    public void Format_WithoutAToStringOverride_ShouldExpandOnlyPubliclyReadableMembers()
    {
        var parcel = new Parcel();
        parcel.Next = parcel;

        Assert.Equal("Parcel { Label = \"post\", Next = <cycle> }", ValueFormatter.Format(parcel));
        Assert.Equal("Weight { Grams = 3 }", ValueFormatter.Format(new Weight(3)));
    }

    [Fact]
    public void Format_WithPublicFields_ShouldExpandThemAlongsideProperties()
    {
        var shipment = new Shipment(2) { Fragile = true };

        var formatted = ValueFormatter.Format(shipment);

        Assert.Equal("Shipment { Weight = 2, Carrier = \"post\", Fragile = true }", formatted);
    }

    [Fact]
    public void Format_WithDateAndTimeValues_ShouldPrintIsoFormWithTicks()
    {
        var midnight = new DateTime(2000, 1, 1);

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
        // Use an array for multiple pairs because Dictionary does not guarantee their order.
        var pairs = new KeyValuePair<string, int>[] { new("a", 1), new("b", 2) };
        var dictionary = new Dictionary<string, int> { ["a"] = 1 };
        var nested = new KeyValuePair<char, List<int>>('a', [1, 2]);

        Assert.Equal("\"a\": 1", ValueFormatter.Format(new KeyValuePair<string, int>("a", 1)));
        Assert.Equal("[\"a\": 1, \"b\": 2]", ValueFormatter.Format(pairs));
        Assert.Equal("[\"a\": 1]", ValueFormatter.Format(dictionary));
        Assert.Equal("'a': [1, 2]", ValueFormatter.Format(nested));
    }

    [Fact]
    public void Format_WithTuples_ShouldFlattenTheRestFieldAndFormatTheirItems()
    {
        var eight = (1, 2, 3, 4, 5, 6, 7, 8);
        var nested = (1, ("a", 'b'));

        Assert.Equal("(1, 2, 3, 4, 5, 6, 7, 8)", ValueFormatter.Format(eight));
        Assert.Equal("(1, (\"a\", 'b'))", ValueFormatter.Format(nested));
        Assert.Equal("(1, null)", ValueFormatter.Format((1, (string?)null)));
    }

    [Fact]
    public void Format_WithHandWrittenToString_ShouldUseIt()
    {
        var custom = new Custom(1);

        var formatted = ValueFormatter.Format(custom);

        Assert.Equal("custom", formatted);
        Assert.Equal("redacted", ValueFormatter.Format(new Derived()));
    }

    [Fact]
    public void Format_WithThrowingToString_ShouldPrintThePlaceholderInItsSlot()
    {
        var items = new object[] { 1, new Explosive(), 3 };

        var formatted = ValueFormatter.Format(items);

        Assert.Equal("[1, <Explosive threw InvalidOperationException: boom>, 3]", formatted);
    }

    [Fact]
    public void Format_WithThrowingMember_ShouldKeepTheRecordsOtherMembers()
    {
        var formatted = ValueFormatter.Format(new Faulty(1));

        Assert.Equal("Faulty { Before = 1, Broken = <threw NotSupportedException: no>, After = 2 }", formatted);
    }

    [Fact]
    public void Format_WithThrowingEnumerator_ShouldReplaceThePartialCollection()
    {
        var formatted = ValueFormatter.Format((1, Countdown()));

        Assert.Matches(@"^\(1, <\S+ threw InvalidOperationException: stalled>\)$", formatted);
    }

    [Fact]
    public void Format_WithThrowingExceptionMessage_ShouldDescribeTheExceptionByType()
    {
        var formatted = ValueFormatter.Format(new object[] { new Explosive() });

        Assert.Equal("[<Explosive threw InvalidOperationException: boom>]", formatted);
        Assert.Equal("<Message threw>", ValueFormatter.SafeMessage(new ThrowingMessageException()));
    }

    [Fact]
    public void Format_WithSelfContainingValues_ShouldPrintCycleWhereTheyRecur()
    {
        var list = new List<object>();
        list.Add(list);
        var first = new Node(1);
        var second = new Node(2) { Next = first };
        first.Next = second;

        Assert.Equal("[<cycle>]", ValueFormatter.Format(list));
        Assert.Equal("Node { Id = 1, Next = Node { Id = 2, Next = <cycle> } }", ValueFormatter.Format(first));
    }

    [Fact]
    public void Format_WithASharedReference_ShouldExpandItEachTime()
    {
        var shared = new List<int> { 1 };

        var formatted = ValueFormatter.Format(new[] { shared, shared });

        Assert.Equal("[[1], [1]]", formatted);
    }

    [Fact]
    public void Format_WithNestingPastMaxDepth_ShouldTruncateRatherThanOverflow()
    {
        object nested = new List<object>();

        for (var i = 0; i < 10_000; i++)
        {
            nested = new List<object> { nested };
        }

        var formatted = ValueFormatter.Format(nested);

        Assert.Equal(new string('[', ValueFormatter.MaxDepth) + "…" + new string(']', ValueFormatter.MaxDepth), formatted);
    }
}
