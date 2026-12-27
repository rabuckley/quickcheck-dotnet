using QuickCheck.Xunit.Tests.Harness;
using Xunit.Sdk;

namespace QuickCheck.Xunit.Tests;

public sealed class MemberExampleTests
{
    public sealed class Item(int id)
    {
        public int Id { get; } = id;

        public int Rank { get; set; }
    }

    private static class Shared
    {
        public static readonly object?[][] First = [[2]];
    }

    private sealed class Samples
    {
        private static IEnumerable<object?[]> Items => [[new Item(1) { Rank = 7 }]];

        [MemberExample(nameof(Items))]
        public bool Default_rank(Item item) => item.Rank == 0;

        private static IEnumerable<object?[]> Later()
        {
            object?[] row = [9];
            yield return row;
            row[0] = 3;
            yield return row;
        }

        private static IEnumerable<object?[]> Earlier => [[8]];

        [MemberExample(typeof(Shared), nameof(Shared.First))]
        [MemberExample(nameof(Later))]
        [Example(1)]
        [MemberExample(nameof(Earlier))]
        public void Ordered(byte value) => TestContext.Current.TestOutputHelper!.WriteLine($"Checked {value}");

        private static IEnumerable<object?[]> Prices => [[0.01m], [9.99m]];

        [MemberExample(nameof(Prices))]
        public bool Rounding_is_idempotent(decimal value) =>
            Math.Round(Math.Round(value)) == Math.Round(value);

        private static IEnumerable<object?[]> WriteOnly { set => _ = value; }

        private static int Wrong => 1;

        private static IEnumerable<object?[]> NullSource => null!;

        private static IEnumerable<object?[]> Broken => throw new InvalidOperationException("bad getter");

        private static IEnumerable<object?[]> NullRow => [[1], null!];

        private static IEnumerable<object?[]> TooMany => [[1, 2]];

        private static IEnumerable<object?[]> Overflow => [[1], [300]];

        private static IEnumerable<object?[]> Throws()
        {
            yield return [1];
            throw new InvalidOperationException("bad iterator");
        }

        [MemberExample("Missing")]
        public void Missing_source(int x) => _ = x;

        [MemberExample(nameof(WriteOnly))]
        public void Write_only(int x) => _ = x;

        [MemberExample(nameof(Wrong))]
        public void Wrong_type(int x) => _ = x;

        [MemberExample(nameof(NullSource))]
        public void Null_source(int x) => _ = x;

        [MemberExample(nameof(Broken))]
        public void Throwing_getter(int x) => _ = x;

        [MemberExample(nameof(NullRow))]
        public void Null_row(int x) => _ = x;

        [MemberExample(nameof(TooMany))]
        public void Wrong_arity(int x) => _ = x;

        [MemberExample(nameof(Overflow))]
        public void Out_of_range(byte x) => _ = x;

        [MemberExample(nameof(Throws))]
        public void Throwing_iterator(int x) => _ = x;
    }

    private class Ancestor<T>
    {
        [MemberExample("Missing")]
        public virtual void Check(T value) => _ = value;
    }

    private abstract class Base<T> : Ancestor<T>
    {
        private static IEnumerable<object?[]> Rows => [[default(T)]];

        [MemberExample(nameof(Rows))]
        public new abstract void Check(T value);
    }

    private abstract class Middle : Base<int>
    {
        private static IEnumerable<object?[]> Rows => [[2]];

        [MemberExample("Missing")]
        private void Check(string value) => _ = value;

        [MemberExample(nameof(Rows))]
        public abstract override void Check(int value);
    }

    private sealed class Derived : Middle
    {
        private static IEnumerable<object?[]> Rows => [[1]];

        [MemberExample(nameof(Rows))]
        public override void Check(int value) => TestContext.Current.TestOutputHelper!.WriteLine($"Checked {value}");
    }

    [Fact]
    public async Task MemberExample_OnOverrides_ShouldReadEachDeclarationsPrivateSourceInTypeOrder()
    {
        var messages = await TestHost.Run(typeof(Derived), nameof(Derived.Check), new PropertyAttribute { RunCount = 1 });

        var passed = Assert.Single(messages.OfType<ITestPassed>());
        var checks = passed.Output.Split(Environment.NewLine)
            .Where(static line => line.StartsWith("Checked ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(4, checks.Length);
        Assert.Equal(["Checked 0", "Checked 1", "Checked 2"], checks[..3]);
    }

    [Fact]
    public async Task MemberExample_AfterSerialization_ShouldReportPlainObjectAndDerivationNote()
    {
        var original = await TestHost.Discover(typeof(Samples), nameof(Samples.Default_rank));
        var serializer = SerializationHelper.Instance;
        var testCase = Assert.IsType<PropertyTestCase>(serializer.Deserialize(serializer.Serialize(original)));

        var messages = await TestHost.Run(testCase);

        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("QuickCheck leaves Item.Rank as constructed.", failed.Output);
        Assert.Contains("Falsified by an explicit example", failed.Messages[0]);
        Assert.Contains("item = Item { Id = 1, Rank = 7 }", failed.Messages[0]);
    }

    [Fact]
    public async Task MemberExample_WithMixedExamples_ShouldRunInlineThenSourcesInOrderThenGenerate()
    {
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Ordered), new PropertyAttribute { RunCount = 1 });

        var passed = Assert.Single(messages.OfType<ITestPassed>());
        var checks = passed.Output.Split(Environment.NewLine)
            .Where(static line => line.StartsWith("Checked ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(6, checks.Length);
        Assert.Equal(["Checked 1", "Checked 8", "Checked 9", "Checked 3", "Checked 2"], checks[..5]);
    }

    [Fact]
    public async Task MemberExample_WithDecimalValues_ShouldRunReadmeSample()
    {
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Rounding_is_idempotent));

        var passed = Assert.Single(messages.OfType<ITestPassed>());
        Assert.Contains("2 explicit examples", passed.Output);
    }

    [Theory]
    [InlineData(nameof(Samples.Missing_source), "Samples.Missing", "readable static")]
    [InlineData(nameof(Samples.Write_only), "Samples.WriteOnly", "readable static")]
    [InlineData(nameof(Samples.Wrong_type), "Samples.Wrong", "IEnumerable<object?[]>")]
    [InlineData(nameof(Samples.Null_source), "Samples.NullSource", "returned null")]
    [InlineData(nameof(Samples.Throwing_getter), "Samples.Broken", "threw InvalidOperationException: bad getter")]
    [InlineData(nameof(Samples.Null_row), "Samples.NullRow", "row 2 is null")]
    [InlineData(nameof(Samples.Wrong_arity), "Samples.TooMany", "row 1 has 2 values")]
    [InlineData(nameof(Samples.Out_of_range), "Samples.Overflow", "row 2 parameter 'x' (Byte): cannot use 300")]
    [InlineData(nameof(Samples.Throwing_iterator), "Samples.Throws", "reading row 2: bad iterator")]
    public async Task MemberExample_WithInvalidSource_ShouldIdentifyProblemAtDiscovery(
        string method, string source, string problem)
    {
        var testCase = Assert.IsType<PropertyTestCase>(await TestHost.Discover(typeof(Samples), method));

        Assert.Contains($"[MemberExample] '{source}'", testCase.Error);
        Assert.Contains(problem, testCase.Error);
    }

    [Fact]
    public async Task MemberExample_WithReplay_ShouldRejectBeforeReadingSource()
    {
        var testCase = Assert.IsType<PropertyTestCase>(await TestHost.Discover(
            typeof(Samples), nameof(Samples.Throwing_iterator), new PropertyAttribute { Replay = "1:2" }));

        Assert.Contains("would never be checked", testCase.Error);
    }
}
