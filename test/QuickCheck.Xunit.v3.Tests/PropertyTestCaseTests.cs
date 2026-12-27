using QuickCheck.Xunit.Tests.Harness;
using Xunit.Sdk;

namespace QuickCheck.Xunit.Tests;

public sealed class PropertyTestCaseTests
{
    public readonly record struct Brittle(int Value) : IArbitrary<Brittle>
    {
        public static Generator<Brittle> Arbitrary { get; } = Generate.Between(0, 9).Select(
            static Brittle (n) => n > 4 ? throw new InvalidOperationException($"cannot build {n}") : new Brittle(n));
    }

    public sealed record Reading(double Value);

    public sealed class Basket(int count)
    {
        public int Count { get; init; } = count;
        public int Discount { get; set; } = 5;
    }

    public sealed class Delivery
    {
        public required int Distance { get; init; }
        public int Fee;
    }

    public sealed record Order(Basket Basket, Delivery Delivery);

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

        public bool Basket_has_no_discount(Basket basket) => basket.Discount == 0;

        public bool Orders_keep_defaults(Order order, Basket other) =>
            order.Basket.Discount == 5 && other.Discount == 5 && order.Delivery.Fee == 0;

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

        public Task Awaits_a_bool_returning_call(int x) => Task.FromResult(false);

        public Task Hands_back_a_null_task(int x) => null!;

        public void Assumes_the_impossible(int x) => Property.Assume(false);

        public void Divides(int a, int b) => _ = a / b;

        public async ValueTask Divides_after_awaiting(int a, int b)
        {
            await Task.Yield();
            _ = a / b;
        }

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
        var attribute = new PropertyAttribute { Seed = 11 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Sum_is_small), attribute);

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
    public async Task PropertyTestCase_WithPartiallyGeneratedTypes_ShouldNameUnmatchedMembersOnceInTheOutput()
    {
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Orders_keep_defaults));

        var output = Assert.Single(messages.OfType<ITestPassed>()).Output;
        Assert.Contains("Passed 100 tests", output);
        var notes = output.Split(Environment.NewLine).Where(static line => line.StartsWith("QuickCheck leaves", StringComparison.Ordinal));
        Assert.Equivalent(
            new[] { "QuickCheck leaves Basket.Discount as constructed.", "QuickCheck leaves Delivery.Fee as constructed." },
            notes, strict: true);
    }

    [Fact]
    public async Task PropertyTestCase_WithFailingPlainClass_ShouldShowItsValuesAndNameTheUngeneratedMember()
    {
        var attribute = new PropertyAttribute { Seed = 11 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Basket_has_no_discount), attribute);

        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("QuickCheck leaves Basket.Discount as constructed.", failed.Output);
        Assert.Contains("Minimal counterexample: basket = Basket { Count = 0, Discount = 5 }", failed.Messages[0]);
    }

    [Fact]
    public async Task PropertyTestCase_WithFormatters_ShouldPrintEachArgumentWithThemUnderItsName()
    {
        var attribute = new PropertyAttribute { Seed = 11, Formatters = typeof(Formatters) };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Always_false), attribute);

        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Minimal counterexample: a = #0, b = object System.Collections.Generic.List`1[System.Int32], c = null", failed.Messages[0]);
    }

    [Fact]
    public async Task PropertyTestCase_WithMaxReportedItems_ShouldLimitTheItemsInTheReport()
    {
        var attribute = new PropertyAttribute { Seed = 11, MaxReportedItems = 1 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Lists_are_short), attribute);

        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Minimal counterexample: items = [0, … 2 more]", failed.Messages[0]);
    }

    [Fact]
    public void PropertyTestCase_WithFormattersInItsOptions_ShouldRejectThemRatherThanLoseThemInSerialization()
    {
        var testMethod = TestHost.TestMethod(typeof(Samples), nameof(Samples.Passes));
        var options = new CheckOptions { Report = new ReportOptions { Formatters = Formatters.All } };

        PropertyTestCase Act() => new(testMethod, "name", "id", @explicit: false, options: options);

        Assert.Throws<ArgumentException>("options", Act);
    }

    [Theory]
    [InlineData(nameof(Samples.Strings_are_short), "s = \"aaa\"")]
    [InlineData(nameof(Samples.Task_verdict), "s = \"aaa\"")]
    [InlineData(nameof(Samples.ValueTask_verdict), "s = \"aaa\"")]
    [InlineData(nameof(Samples.Async_bodies_fail_after_awaiting), "items = [1001]")]
    public async Task PropertyTestCase_WithFalseReturnOrAsyncBody_ShouldFalsifyAndShrink(string method, string minimal)
    {
        var attribute = new PropertyAttribute { Seed = 3 };

        var messages = await TestHost.Run(typeof(Samples), method, attribute);

        Assert.Contains($"Minimal counterexample: {minimal}", Assert.Single(messages.OfType<ITestFailed>()).Messages[0]);
    }

    [Fact]
    public async Task PropertyTestCase_WithTaskReturningBodyThatHandsBackATaskOfBool_ShouldHaveNoVerdict()
    {
        var attribute = new PropertyAttribute { Seed = 9 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Awaits_a_bool_returning_call), attribute);

        Assert.Empty(messages.OfType<ITestFailed>());
        Assert.Single(messages.OfType<ITestPassed>());
    }

    [Fact]
    public async Task PropertyTestCase_WithTaskReturningBodyThatHandsBackNull_ShouldFailRatherThanPass()
    {
        var attribute = new PropertyAttribute { Seed = 9 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Hands_back_a_null_task), attribute);

        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains(failed.ExceptionTypes, static type => type == typeof(InvalidOperationException).FullName);
        Assert.Contains("returned a null Task", failed.Messages[0]);
        Assert.Empty(messages.OfType<ITestPassed>());
    }

    [Fact]
    public async Task PropertyTestCase_WithPassingProperty_ShouldPassAndReportTheSeedInTheTestOutput()
    {
        Samples.Invocations = 0;
        var attribute = new PropertyAttribute { RunCount = 37, Seed = 5 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Passes), attribute);

        var passed = Assert.Single(messages.OfType<ITestPassed>());
        Assert.Contains("Passed 37 tests (seed 5).", passed.Output);
        Assert.Equal(37, Samples.Invocations);
    }

    [Fact]
    public async Task PropertyTestCase_WithClassifiedExamples_ShouldWriteTheDistributionToTheTestOutput()
    {
        var attribute = new PropertyAttribute { Seed = 5 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Classifies), attribute);

        var passed = Assert.Single(messages.OfType<ITestPassed>());
        Assert.Contains("Passed 100 tests (seed 5).", passed.Output);
        Assert.Contains("% non-negative", passed.Output);
    }

    [Fact]
    public async Task PropertyTestCase_WithUnmetCoverage_ShouldPassAndWriteTheWarning()
    {
        var attribute = new PropertyAttribute { Seed = 5 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Covers_the_impossible), attribute);

        var passed = Assert.Single(messages.OfType<ITestPassed>());
        Assert.Contains("Passed 100 tests (seed 5).", passed.Output);
        Assert.Contains("Only 0% never, but required 50%", passed.Output);
        Assert.Empty(messages.OfType<ITestFailed>());
    }

    [Fact]
    public async Task PropertyTestCase_WithUnmetCoverageAndCheckCoverage_ShouldFailWithTheCoverageReport()
    {
        var attribute = new PropertyAttribute { Seed = 5, CheckCoverage = true };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Covers_the_impossible), attribute);

        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Equal(typeof(PropertyFailedException).FullName, failed.ExceptionTypes[0]);
        Assert.Contains("Insufficient coverage after 100 tests (seed 5).", failed.Messages[0]);
        Assert.Contains("Only 0% never, but required 50%", failed.Messages[0]);
        Assert.Empty(messages.OfType<ITestPassed>());
    }

    [Fact]
    public async Task PropertyTestCase_WithReplayToken_ShouldCheckOnlyTheNamedExample()
    {
        var first = await TestHost.Run(typeof(Samples), nameof(Samples.Sum_is_small), new PropertyAttribute { Seed = 11 });
        var report = Assert.Single(first.OfType<ITestFailed>()).Messages[0];
        var token = report[(report.IndexOf("Replay = \"", StringComparison.Ordinal) + "Replay = \"".Length)..];
        token = token[..token.IndexOf('"')];

        var replayed = await TestHost.Run(typeof(Samples), nameof(Samples.Sum_is_small), new PropertyAttribute { Replay = token });

        var failed = Assert.Single(replayed.OfType<ITestFailed>());
        Assert.Contains("Falsified after 1 tests", failed.Messages[0]);
        Assert.Contains("Minimal counterexample: a = 0, b = 100", failed.Messages[0]);
    }

    [Fact]
    public async Task PropertyTestCase_WithExhaustedProperty_ShouldFail()
    {
        var attribute = new PropertyAttribute { RunCount = 5 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Assumes_the_impossible), attribute);

        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Gave up after 0 tests", failed.Messages[0]);
    }

    [Fact]
    public async Task PropertyTestCase_WithTwoFailureSitesOfOneType_ShouldShrinkToTheOneItFound()
    {
        var attribute = new PropertyAttribute { Seed = 2024, RunCount = 200 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Fails_at_two_sites), attribute);

        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Minimal counterexample: x = 101", failed.Messages[0]);
    }

    [Fact]
    public async Task PropertyTestCase_WithExceptionFromTheBody_ShouldReportItWithTheCounterexample()
    {
        var attribute = new PropertyAttribute { Seed = 1, RunCount = 500 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Divides), attribute);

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
        var messages = await TestHost.Run(typeof(Samples), method, new PropertyAttribute { Seed = 3 });

        var failed = Assert.Single(messages.OfType<ITestFailed>());
        var trace = string.Join(Environment.NewLine, failed.StackTraces);
        Assert.Contains($"{nameof(Samples)}.{method}(", trace);
        Assert.DoesNotContain(typeof(PropertyMethod).FullName!, trace);
    }

    [Fact]
    public async Task PropertyTestCase_WithThrowingGenerator_ShouldFailWithTheAttributeReplayHint()
    {
        var attribute = new PropertyAttribute { Seed = 4 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Draws_a_brittle_value), attribute);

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
        var attribute = new PropertyAttribute { Seed = 4 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Divides_with_a_pin), attribute);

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
        var attribute = new PropertyAttribute { Seed = 4, Formatters = typeof(PaddedNumbers) };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Fails_on_either_pin), attribute);

        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains("Counterexample: x = #10", failed.Messages[0]);
        Assert.DoesNotContain("Counterexample: x = #02", failed.Messages[0]);
    }

    [Fact]
    public async Task PropertyTestCase_WithPassingExplicitExamples_ShouldCountThemInTheTestOutput()
    {
        var attribute = new PropertyAttribute { RunCount = 20, Seed = 4 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Passes_with_pins), attribute);

        var passed = Assert.Single(messages.OfType<ITestPassed>());
        Assert.Contains("Passed 20 tests and 2 explicit examples (seed 4).", passed.Output);
    }

    [Fact]
    public async Task PropertyTestCase_WithCancelledTest_ShouldStopTheCheck()
    {
        var attribute = new PropertyAttribute { RunCount = 1000 };

        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Static_and_cancels), attribute);

        var failed = Assert.Single(messages.OfType<ITestFailed>());
        Assert.Contains(failed.ExceptionTypes, static type => type?.Contains("Cancel", StringComparison.Ordinal) == true);
    }
}
