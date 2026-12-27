using QuickCheck.Xunit.Tests.Harness;
using Xunit.Sdk;

namespace QuickCheck.Xunit.Tests;

/// <summary>
/// End-to-end runs of <see cref="PropertyTestCase"/> through the adapter's
/// runners, observed via the messages xUnit would receive.
/// </summary>
public sealed class PropertyTestCaseTests
{
    public readonly record struct Brittle(int Value) : IArbitrary<Brittle>
    {
        public static Generator<Brittle> Arbitrary { get; } = Generate.Between(0, 9).Select(
            static Brittle (n) => n > 4 ? throw new InvalidOperationException($"cannot build {n}") : new Brittle(n));
    }

    public sealed record Reading(double Value);

    public static class Formatters
    {
        public static ReportFormatters All { get; } = ReportFormatters.Empty
            .Add<object>(static value => $"object {value}")
            .Add<int>(static value => $"#{value}");
    }

    public static class PaddedNumbers
    {
        public static ReportFormatters All { get; } = ReportFormatters.Empty.Add<int>(static value => $"#{value:D2}");
    }

    private sealed class Samples
    {
        public bool Always_false(int a, List<int> b, Reading? c) => false;

        public static int Invocations;

        public void Sum_is_small(int a, int b) => Assert.True((long)a + b < 100);

        public bool Strings_are_short(string s) => s.Length < 3;

        public Task<bool> Task_verdict(string s) => Task.FromResult(Strings_are_short(s));

        public ValueTask<bool> ValueTask_verdict(string s) => ValueTask.FromResult(Strings_are_short(s));

        public bool Lists_are_short(List<int> items) => items.Count < 3;

        public async Task Async_bodies_fail_after_awaiting(List<int> items)
        {
            await Task.Yield();
            Assert.DoesNotContain(items, static x => x > 1000);
        }

        public void Passes(int x) => Invocations++;

        // Declared Task, not Task<bool>: the bool it happens to produce is not a verdict.
        public Task Awaits_a_bool_returning_call(int x) => Task.FromResult(false);

        public Task Hands_back_a_null_task(int x) => null!;

        public void Assumes_the_impossible(int x) => Property.Assume(false);

        public void Divides(int a, int b) => _ = a / b;

        public async ValueTask Divides_after_awaiting(int a, int b)
        {
            await Task.Yield();
            _ = a / b;
        }

        // Two assertion sites of one exception type: shrinking must not cross from the failure
        // it found (x > 100) to the other one (x < 50).
        public void Fails_at_two_sites(int x)
        {
            Assert.True(x >= 50, "small");
            Assert.True(x <= 100, "large");
        }

        public void Draws_a_brittle_value(Brittle value) => _ = value;

        public static void Static_and_cancels(int x)
        {
            TestContext.Current.CancelCurrentTest();
        }

        public void Classifies(int x) => Property.Classify(x >= 0, "non-negative");

        public void Covers_the_impossible(int x) => Property.Cover(false, 50, "never");

        [Example(0, 0)]
        public void Divides_with_a_pin(int a, int b) => _ = a / b;

        [Example(1)]
        [Example(2)]
        public void Passes_with_pins(int x) => _ = x;

        [Example(2)]
        [Example(10)]
        public void Fails_on_either_pin(int x) => Assert.True(x < 0);
    }

    [Fact]
    public async Task PropertyTestCase_WithFailingProperty_ShouldFailNamingTheMinimalCounterexampleAndReplay()
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 11 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Sum_is_small), attribute);

        // Assert
        var failed = Assert.Single(messages.OfType<ITestFailed>());
        var report = failed.Messages[0];
        Assert.Equal(typeof(PropertyFailedException).FullName, failed.ExceptionTypes[0]);
        Assert.Contains(failed.ExceptionTypes, static type => type == typeof(TrueException).FullName);
        Assert.Contains("Falsified after", report);
        Assert.Contains("Minimal counterexample: a = 0, b = 100", report);
        Assert.Contains("Replay with: [Property(Replay = \"11:", report);
        Assert.Empty(messages.OfType<ITestPassed>());
    }

    [Fact]
    public async Task PropertyTestCase_WithFormatters_ShouldPrintEachArgumentWithThemUnderItsName()
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 11, Formatters = typeof(Formatters) };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Always_false), attribute);

        // Assert
        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Minimal counterexample: a = #0, b = object System.Collections.Generic.List`1[System.Int32], c = null", failed.Messages[0]);
    }

    [Fact]
    public async Task PropertyTestCase_WithMaxReportedItems_ShouldLimitTheItemsInTheReport()
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 11, MaxReportedItems = 1 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Lists_are_short), attribute);

        // Assert
        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Minimal counterexample: items = [0, … 2 more]", failed.Messages[0]);
    }

    [Fact]
    public void PropertyTestCase_WithFormattersInItsOptions_ShouldRejectThemRatherThanLoseThemInSerialization()
    {
        // Arrange
        var testMethod = TestHost.TestMethod(typeof(Samples), nameof(Samples.Passes));
        var options = new CheckOptions { Report = new ReportOptions { Formatters = Formatters.All } };

        // Act
        PropertyTestCase Act() => new(testMethod, "name", "id", @explicit: false, options: options);

        // Assert
        Assert.Throws<ArgumentException>("options", Act);
    }

    [Theory]
    [InlineData(nameof(Samples.Strings_are_short), "s = \"aaa\"")]
    [InlineData(nameof(Samples.Task_verdict), "s = \"aaa\"")]
    [InlineData(nameof(Samples.ValueTask_verdict), "s = \"aaa\"")]
    [InlineData(nameof(Samples.Async_bodies_fail_after_awaiting), "items = [1001]")]
    public async Task PropertyTestCase_WithFalseReturnOrAsyncBody_ShouldFalsifyAndShrink(string method, string minimal)
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 3 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), method, attribute);

        // Assert
        Assert.Contains($"Minimal counterexample: {minimal}", Assert.Single(messages.OfType<ITestFailed>()).Messages[0]);
    }

    [Fact]
    public async Task PropertyTestCase_WithTaskReturningBodyThatHandsBackATaskOfBool_ShouldHaveNoVerdict()
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 9 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Awaits_a_bool_returning_call), attribute);

        // Assert
        Assert.Empty(messages.OfType<ITestFailed>());
        Assert.Single(messages.OfType<ITestPassed>());
    }

    [Fact]
    public async Task PropertyTestCase_WithTaskReturningBodyThatHandsBackNull_ShouldFailRatherThanPass()
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 9 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Hands_back_a_null_task), attribute);

        // Assert
        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains(failed.ExceptionTypes, static type => type == typeof(InvalidOperationException).FullName);
        Assert.Contains("returned a null Task", failed.Messages[0]);
        Assert.Empty(messages.OfType<ITestPassed>());
    }

    [Fact]
    public async Task PropertyTestCase_WithPassingProperty_ShouldPassAndReportTheSeedInTheTestOutput()
    {
        // Arrange
        Samples.Invocations = 0;
        var attribute = new PropertyAttribute { RunCount = 37, Seed = 5 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Passes), attribute);

        // Assert
        var passed = Assert.Single(messages.OfType<ITestPassed>());
        Assert.Contains("Passed 37 tests (seed 5).", passed.Output);
        Assert.Equal(37, Samples.Invocations);
    }

    [Fact]
    public async Task PropertyTestCase_WithClassifiedExamples_ShouldWriteTheDistributionToTheTestOutput()
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 5 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Classifies), attribute);

        // Assert
        var passed = Assert.Single(messages.OfType<ITestPassed>());
        Assert.Contains("Passed 100 tests (seed 5).", passed.Output);
        Assert.Contains("% non-negative", passed.Output);
    }

    [Fact]
    public async Task PropertyTestCase_WithUnmetCoverage_ShouldPassAndWriteTheWarning()
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 5 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Covers_the_impossible), attribute);

        // Assert
        var passed = Assert.Single(messages.OfType<ITestPassed>());
        Assert.Contains("Passed 100 tests (seed 5).", passed.Output);
        Assert.Contains("Only 0% never, but required 50%", passed.Output);
        Assert.Empty(messages.OfType<ITestFailed>());
    }

    [Fact]
    public async Task PropertyTestCase_WithUnmetCoverageAndCheckCoverage_ShouldFailWithTheCoverageReport()
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 5, CheckCoverage = true };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Covers_the_impossible), attribute);

        // Assert
        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Equal(typeof(PropertyFailedException).FullName, failed.ExceptionTypes[0]);
        Assert.Contains("Insufficient coverage after 100 tests (seed 5).", failed.Messages[0]);
        Assert.Contains("Only 0% never, but required 50%", failed.Messages[0]);
        Assert.Empty(messages.OfType<ITestPassed>());
    }

    [Fact]
    public async Task PropertyTestCase_WithReplayToken_ShouldCheckOnlyTheNamedExample()
    {
        // Arrange
        var first = await TestHost.Run(typeof(Samples), nameof(Samples.Sum_is_small), new PropertyAttribute { Seed = 11 });
        var report = Assert.Single(first.OfType<ITestFailed>()).Messages[0];
        var token = report[(report.IndexOf("Replay = \"", StringComparison.Ordinal) + "Replay = \"".Length)..];
        token = token[..token.IndexOf('"')];

        // Act
        var replayed = await TestHost.Run(typeof(Samples), nameof(Samples.Sum_is_small), new PropertyAttribute { Replay = token });

        // Assert
        var failed = Assert.Single(replayed.OfType<ITestFailed>());
        Assert.Contains("Falsified after 1 tests", failed.Messages[0]);
        Assert.Contains("Minimal counterexample: a = 0, b = 100", failed.Messages[0]);
    }

    [Fact]
    public async Task PropertyTestCase_WithExhaustedProperty_ShouldFail()
    {
        // Arrange
        var attribute = new PropertyAttribute { RunCount = 5 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Assumes_the_impossible), attribute);

        // Assert
        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Gave up after 0 tests", failed.Messages[0]);
    }

    [Fact]
    public async Task PropertyTestCase_WithTwoFailureSitesOfOneType_ShouldShrinkToTheOneItFound()
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 2024, RunCount = 200 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Fails_at_two_sites), attribute);

        // Assert
        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Minimal counterexample: x = 101", failed.Messages[0]);
    }

    [Fact]
    public async Task PropertyTestCase_WithExceptionFromTheBody_ShouldReportItWithTheCounterexample()
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 1, RunCount = 500 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Divides), attribute);

        // Assert
        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Minimal counterexample: a = 0, b = 0", failed.Messages[0]);
        Assert.Contains("threw System.DivideByZeroException", failed.Messages[0]);
        Assert.Contains(typeof(DivideByZeroException).FullName, failed.ExceptionTypes);
    }

    [Theory]
    [InlineData(nameof(Samples.Divides))]
    [InlineData(nameof(Samples.Divides_after_awaiting))]
    [InlineData(nameof(Samples.Async_bodies_fail_after_awaiting))]
    public async Task PropertyTestCase_WithThrowingBody_ShouldShowTheUserMethodAndHidePropertyMethodFrames(string method)
    {
        // Act
        var messages = await TestHost.Run(typeof(Samples), method, new PropertyAttribute { Seed = 3 });

        // Assert
        var failed = Assert.Single(messages.OfType<ITestFailed>());
        var trace = string.Join(Environment.NewLine, failed.StackTraces);
        Assert.Contains($"{nameof(Samples)}.{method}(", trace);
        Assert.DoesNotContain(typeof(PropertyMethod).FullName!, trace);
    }

    [Fact]
    public async Task PropertyTestCase_WithThrowingGenerator_ShouldFailWithTheAttributeReplayHint()
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 4 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Draws_a_brittle_value), attribute);

        // Assert
        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Equal(typeof(PropertyFailedException).FullName, failed.ExceptionTypes[0]);
        Assert.Contains(typeof(InvalidOperationException).FullName, failed.ExceptionTypes);
        Assert.Contains("A generator failed after", failed.Messages[0]);
        Assert.Contains("threw System.InvalidOperationException: cannot build", failed.Messages[0]);
        Assert.Contains("Replay with: [Property(Replay = \"4:", failed.Messages[0]);
        Assert.Empty(messages.OfType<ITestPassed>());
    }

    [Fact]
    public async Task PropertyTestCase_WithFailingExplicitExample_ShouldFailReportingItAsGiven()
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 4 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Divides_with_a_pin), attribute);

        // Assert
        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Falsified by an explicit example (seed 4).", failed.Messages[0]);
        Assert.Contains("Counterexample: a = 0, b = 0", failed.Messages[0]);
        Assert.Contains("threw System.DivideByZeroException", failed.Messages[0]);
        Assert.DoesNotContain("Replay with", failed.Messages[0]);
        Assert.Empty(messages.OfType<ITestPassed>());
    }

    [Fact]
    public async Task PropertyTestCase_WithFormattersThatReverseExampleOrder_ShouldReportTheFirstByDefaultText()
    {
        // Arrange
        var attribute = new PropertyAttribute { Seed = 4, Formatters = typeof(PaddedNumbers) };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Fails_on_either_pin), attribute);

        // Assert
        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Counterexample: x = #10", failed.Messages[0]);
        Assert.DoesNotContain("Counterexample: x = #02", failed.Messages[0]);
    }

    [Fact]
    public async Task PropertyTestCase_WithPassingExplicitExamples_ShouldCountThemInTheTestOutput()
    {
        // Arrange
        var attribute = new PropertyAttribute { RunCount = 20, Seed = 4 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Passes_with_pins), attribute);

        // Assert
        var passed = Assert.Single(messages.OfType<ITestPassed>());
        Assert.Contains("Passed 20 tests and 2 explicit examples (seed 4).", passed.Output);
    }

    [Fact]
    public async Task PropertyTestCase_WithCancelledTest_ShouldStopTheCheck()
    {
        // Arrange
        var attribute = new PropertyAttribute { RunCount = 1000 };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Static_and_cancels), attribute);

        // Assert
        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains(failed.ExceptionTypes, static type => type?.Contains("Cancel", StringComparison.Ordinal) == true);
    }
}
