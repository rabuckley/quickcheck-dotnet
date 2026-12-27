using System.Diagnostics.CodeAnalysis;
using QuickCheck.Xunit.Tests.Harness;
using Xunit.Sdk;

namespace QuickCheck.Xunit.Tests;

public sealed class DerivationNoteTests
{
    private const string RankNote = "QuickCheck leaves Node.Rank as constructed.";

    public sealed record Node(int Value, Node? Child)
    {
        public int Rank { get; set; }
    }

    public sealed record Box<T>(T Value)
    {
        public int Length { get; set; }
    }

    public sealed class Preset
    {
        [SetsRequiredMembers]
        public Preset(int value) => Id = value;

        public required int Id { get; init; }

        public int Weight { get; set; }
    }

    private static class UnstableFormatters
    {
        public static bool Throw { get; set; }

        public static ReportFormatters All => Throw
            ? throw new InvalidOperationException("formatters unavailable")
            : ReportFormatters.Empty;
    }

    private sealed class Samples
    {
        public static Generator<Node> Fixed => Generate.Constant(new Node(1, null) { Rank = 7 });

        public bool Recursive(Node first, Node second) => first.Rank == 0 && second.Rank == 0;

        public bool Custom([Generator(nameof(Fixed))] Node first) => first.Rank == 7;

        public bool Mixed([Generator(nameof(Fixed))] Node first, Node other) => first.Rank == 7 && other.Rank == 0;

        public bool Uses_constructor(Preset item) => item.Weight == 0;

        public void Generic(Box<string> first, Box<string?> second, Box<int> third) => _ = (first, second, third);

        [Example(null)]
        public bool Fails_on_pin(Node? value)
        {
            TestContext.Current.TestOutputHelper!.WriteLine("Checking example.");
            return value is not null;
        }
    }

    [Fact]
    public async Task PropertyTestCase_WithFormattersThatFailAfterDiscovery_ShouldWriteNoNotes()
    {
        var attribute = new PropertyAttribute { Formatters = typeof(UnstableFormatters) };
        var testCase = await TestHost.Discover(typeof(Samples), nameof(Samples.Recursive), attribute);
        Assert.Null(Assert.IsType<PropertyTestCase>(testCase).Error);

        UnstableFormatters.Throw = true;
        try
        {
            var messages = await TestHost.Run(testCase);

            var failed = Assert.Single(messages.OfType<ITestFailed>());
            Assert.Contains("formatters unavailable", failed.Messages[0]);
            Assert.Empty(Notes(failed.Output));
        }
        finally
        {
            UnstableFormatters.Throw = false;
        }
    }

    [Fact]
    public async Task PropertyTestCase_WithDeserializedRecursiveParameters_ShouldWriteOneNotePerRun()
    {
        var original = await TestHost.Discover(typeof(Samples), nameof(Samples.Recursive));
        var serializer = SerializationHelper.Instance;
        var testCase = Assert.IsType<PropertyTestCase>(serializer.Deserialize(serializer.Serialize(original)));

        var first = await TestHost.Run(testCase);
        var second = await TestHost.Run(testCase);

        var firstOutput = Assert.Single(first.OfType<ITestPassed>()).Output;
        var secondOutput = Assert.Single(second.OfType<ITestPassed>()).Output;
        Assert.Equal(RankNote, Assert.Single(Notes(firstOutput)));
        Assert.Equal(RankNote, Assert.Single(Notes(secondOutput)));
    }

    [Theory]
    [InlineData(nameof(Samples.Custom))]
    [InlineData(nameof(Samples.Mixed), RankNote)]
    [InlineData(nameof(Samples.Uses_constructor), "QuickCheck leaves Preset.Weight as constructed.")]
    [InlineData(nameof(Samples.Generic), "QuickCheck leaves Box<String>.Length as constructed.",
        "QuickCheck leaves Box<Int32>.Length as constructed.")]
    public async Task PropertyTestCase_WithDerivedAndCustomGenerators_ShouldReportOnlyDerivedTypesInOrder(
        string method, params string[] expected)
    {
        var messages = await TestHost.Run(typeof(Samples), method);

        var passed = Assert.Single(messages.OfType<ITestPassed>());
        Assert.Equal(expected, Notes(passed.Output));
    }

    [Fact]
    public async Task PropertyTestCase_WithFailingExplicitExample_ShouldWriteNotesBeforeCheckingIt()
    {
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Fails_on_pin));

        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Falsified by an explicit example", failed.Messages[0]);
        Assert.StartsWith(RankNote + Environment.NewLine + "Checking example.", failed.Output);
    }

    private static IEnumerable<string> Notes(string output) =>
        output.Split(Environment.NewLine).Where(static line => line.StartsWith("QuickCheck leaves", StringComparison.Ordinal));
}
