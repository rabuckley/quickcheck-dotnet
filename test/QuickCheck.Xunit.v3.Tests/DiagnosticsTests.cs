using QuickCheck.Xunit.Tests.Harness;
using Xunit.Sdk;

namespace QuickCheck.Xunit.Tests;

public sealed class DiagnosticsTests
{
    public sealed record Basket(int SubtotalCents, List<int> Items);

    private sealed class Samples
    {
        public static Generator<Basket> Empty => Generate.Fresh(() => new Basket(0, []));

        public void Check([Generator(nameof(Empty))] Basket basket, Basket other) { }

        public void Discard(int quantity) => Property.Assume(false);
    }

    [Fact]
    public async Task SerializedProperty_ShouldReportEachParameterByName()
    {
        var attribute = new PropertyAttribute { Diagnostics = true, MeasureTime = true, Seed = 42 };
        var original = await TestHost.Discover(typeof(Samples), nameof(Samples.Check), attribute);
        var serializer = SerializationHelper.Instance;
        var restored = Assert.IsType<PropertyTestCase>(serializer.Deserialize(serializer.Serialize(original)));

        var messages = await TestHost.Run(restored);

        var output = Assert.Single(messages.OfType<ITestPassed>()).Output;
        Assert.Contains("basket.Items was empty in all 100 passes.", output);
        Assert.Contains("basket.SubtotalCents was 0 in all 100 passes.", output);
        Assert.Contains("other.Items length", output);
        Assert.Contains("other.SubtotalCents", output);
        Assert.Contains("Execution", output);
    }

    [Fact]
    public async Task ExhaustedProperty_ShouldIncludeTheDiscardReasonInTheFailure()
    {
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Discard),
            new PropertyAttribute { Diagnostics = true });

        var failure = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Gave up", failure.Messages[0]);
        Assert.Contains("Property.Assume", failure.Messages[0]);
        Assert.DoesNotContain("Execution", failure.Messages[0]);
    }

    [Fact]
    public async Task Property_WithoutDiagnostics_ShouldKeepThePassingReport()
    {
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Check),
            new PropertyAttribute { Seed = 42 });

        var output = Assert.Single(messages.OfType<ITestPassed>()).Output;
        Assert.Equal("Passed 100 tests (seed 42).", output.TrimEnd());
    }
}
