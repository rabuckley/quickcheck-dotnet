using QuickCheck.Xunit.Tests.Harness;

namespace QuickCheck.Xunit.Tests;

public sealed class PropertyDiscovererTests
{
    private sealed class Samples
    {
        public void Fine(int x, string s) => _ = (x, s);

        public void Generic<T>(T value) => _ = value;

        public void ByRef(ref int x) => x = 0;

        public int Returns_int(int x) => x;

        public async void Async_void(int x) => await Task.Yield();

        public void Unsupported_type(Uri uri) => _ = uri;

        public void Nothing_generated(Settable settable) => _ = settable;

        public void Missing_named_generator([Generator("Nope")] int x) => _ = x;

        public void Wrongly_typed_generator([Generator(nameof(Text))] int x) => _ = x;

        [Trait("Category", "Integration")]
        public void Categorised_but_unsupported(Uri uri) => _ = uri;

        [Example(1)]
        public void Wrong_example_count(int x, string s) => _ = (x, s);

        [Example("nope")]
        public void Unconvertible_example(int x) => _ = x;

        [Example(300)]
        public void Out_of_range_example(byte b) => _ = b;

        [Example(null)]
        public void Null_example_on_a_value_type(int x) => _ = x;

        [Example(3)]
        public void Narrowing_example(byte b) => Assert.Equal(3, b);

        [Example(null)]
        public void Null_example(string? s) => Assert.Null(s);

        [Example(0, 0)]
        public void Pinned(int a, int b) => _ = (a, b);

        public static Generator<string> Text => Generate.String();
    }

    public sealed class Settable
    {
        public int Value { get; set; }
    }

    [Fact]
    public async Task Discover_WithValidMethod_ShouldCreateOnePropertyTestCaseCarryingItsSettings()
    {
        // Arrange
        var attribute = new PropertyAttribute
        {
            RunCount = 7,
            MinDuration = 1500,
            Seed = 9,
            MaxShrinkAttempts = 3,
            MaxShrinkWork = 4,
            MaxReportedItems = 5,
            CheckCoverage = true,
            Generators = typeof(Samples)
        };

        // Act
        var testCase = Assert.IsType<PropertyTestCase>(await TestHost.Discover(typeof(Samples), nameof(Samples.Fine), attribute));

        // Assert
        Assert.Equal(7, testCase.Options.RunCount);
        Assert.Equal(TimeSpan.FromSeconds(1.5), testCase.Options.MinDuration);
        Assert.Equal(9UL, testCase.Options.Seed);
        Assert.Equal(3, testCase.Options.MaxShrinkAttempts);
        Assert.Equal(4, testCase.Options.MaxShrinkWork);
        Assert.Equal(5, testCase.Options.Report.MaxItems);
        Assert.Equal(Confidence.Default, testCase.Options.CoverageConfidence);
        Assert.Null(testCase.Options.Replay);
        Assert.Equal(typeof(Samples), testCase.Generators);
        Assert.Equal("QuickCheck.Xunit.Tests.PropertyDiscovererTests+Samples.Fine", testCase.TestCaseDisplayName);
    }

    [Fact]
    public async Task Discover_WithUnsetAttributeValues_ShouldLeaveTheLibraryDefaults()
    {
        // Act
        var testCase = Assert.IsType<PropertyTestCase>(await TestHost.Discover(typeof(Samples), nameof(Samples.Fine)));

        // Assert
        Assert.Equal(CheckOptions.Default, testCase.Options);
        Assert.Null(testCase.Generators);
    }

    [Theory]
    [InlineData(nameof(Samples.Generic), "generic methods are not supported")]
    [InlineData(nameof(Samples.ByRef), "parameter 'x' is passed by reference")]
    [InlineData(nameof(Samples.Returns_int), "return type Int32 is not supported")]
    [InlineData(nameof(Samples.Async_void), "'async void' is not supported")]
    [InlineData(nameof(Samples.Unsupported_type), "Parameter 'uri' (Uri): QuickCheck has no built-in generator for Uri")]
    [InlineData(nameof(Samples.Nothing_generated), "Parameter 'settable' (Settable): QuickCheck would generate no values for Settable")]
    [InlineData(nameof(Samples.Missing_named_generator), "Parameter 'x' (Int32): no static generator member named 'Nope' was found on Samples")]
    [InlineData(nameof(Samples.Wrongly_typed_generator), "'Samples.Text' is a Generator<String>, not a Generator<Int32>")]
    public async Task Discover_WithInvalidMethod_ShouldCreateAnErrorTestCaseNamingTheProblem(string method, string expectedMessage)
    {
        // Act
        var testCase = Assert.IsType<PropertyTestCase>(await TestHost.Discover(typeof(Samples), method));

        // Assert
        Assert.StartsWith($"[Property] method Samples.{method}: ", testCase.Error);
        Assert.Contains(expectedMessage, testCase.Error);
    }

    public static class NoFormatters
    {
        internal static ReportFormatters Hidden => ReportFormatters.Empty;
    }

    public static class TwoFormatters
    {
        public static ReportFormatters First { get; } = ReportFormatters.Empty;

        public static ReportFormatters Second() => ReportFormatters.Empty;
    }

    public static class ThrowingFormatters
    {
        public static ReportFormatters All => throw new InvalidOperationException("boom");
    }

    public static class NullFormatters
    {
        public static readonly ReportFormatters All = null!;
    }

    [Theory]
    [InlineData(typeof(NoFormatters), "the Formatters type NoFormatters has no public static ReportFormatters property")]
    [InlineData(typeof(HidingFieldWithAnotherType), "HidingFieldWithAnotherType has no public static ReportFormatters property")]
    [InlineData(typeof(TwoFormatters), "has more than one public static ReportFormatters member")]
    [InlineData(typeof(AddingToBase), "has more than one public static ReportFormatters member")]
    [InlineData(typeof(ThrowingFormatters), "'ThrowingFormatters.All' threw InvalidOperationException: boom")]
    [InlineData(typeof(NullFormatters), "'NullFormatters.All' returned null")]
    public async Task Discover_WithInvalidFormattersType_ShouldCreateAnErrorTestCaseNamingTheProblem(
        Type formatters, string expectedMessage)
    {
        // Arrange
        var attribute = new PropertyAttribute { Formatters = formatters };

        // Act
        var testCase = Assert.IsType<PropertyTestCase>(await TestHost.Discover(typeof(Samples), nameof(Samples.Fine), attribute));

        // Assert
        Assert.StartsWith($"[Property] method Samples.{nameof(Samples.Fine)}: ", testCase.Error);
        Assert.Contains(expectedMessage, testCase.Error);
    }

    public class BaseFormatters
    {
        public static readonly ReportFormatters Field = ReportFormatters.Empty.Add<int>(static _ => "base");
    }

    public sealed class HidingField : BaseFormatters
    {
        public static new readonly ReportFormatters Field = ReportFormatters.Empty.Add<int>(static _ => "derived");
    }

    public sealed class HidingFieldWithProperty : BaseFormatters
    {
        public static new ReportFormatters Field => ReportFormatters.Empty.Add<int>(static _ => "derived");
    }

    public sealed class HidingFieldWithAnotherType : BaseFormatters
    {
        public static new string Field => "derived";
    }

    public sealed class AddingToBase : BaseFormatters
    {
        public static ReportFormatters Other => ReportFormatters.Empty;
    }

    public class BaseMethodFormatters
    {
        public static ReportFormatters Method() => ReportFormatters.Empty.Add<int>(static _ => "base");
    }

    public sealed class HidingMethod : BaseMethodFormatters
    {
        public static new ReportFormatters Method() => ReportFormatters.Empty.Add<int>(static _ => "derived");
    }

    [Theory]
    [InlineData(typeof(HidingField))]
    [InlineData(typeof(HidingFieldWithProperty))]
    [InlineData(typeof(HidingMethod))]
    public void Resolve_WithAMemberThatHidesAnInheritedOne_ShouldReadTheDerivedMember(Type source)
    {
        // Act
        var result = Property.ForAll(Generate.Constant(1), static _ => false)
            .Check(new CheckOptions { Report = new ReportOptions { Formatters = FormattersResolver.Resolve(source) } });

        // Assert
        Assert.Contains("counterexample: derived", result.ToString());
    }

    [Theory]
    [InlineData("not-a-token", "not a valid replay token")]
    [InlineData("1:2:3", "not a valid replay token")]
    public async Task Discover_WithInvalidReplayToken_ShouldReportItAtDiscovery(string replay, string expectedMessage)
    {
        // Arrange
        var attribute = new PropertyAttribute { Replay = replay };

        // Act
        var testCase = Assert.IsType<PropertyTestCase>(await TestHost.Discover(typeof(Samples), nameof(Samples.Fine), attribute));

        // Assert
        Assert.Contains(expectedMessage, testCase.Error);
    }

    [Fact]
    public async Task Discover_WithMaxDiscardRatio_ShouldSetTheOption()
    {
        // Act
        var set = Assert.IsType<PropertyTestCase>(await TestHost.Discover(
            typeof(Samples), nameof(Samples.Fine), new PropertyAttribute { MaxDiscardRatio = 3 }));
        var unset = Assert.IsType<PropertyTestCase>(await TestHost.Discover(typeof(Samples), nameof(Samples.Fine)));
        var negative = Assert.IsType<PropertyTestCase>(await TestHost.Discover(
            typeof(Samples), nameof(Samples.Fine), new PropertyAttribute { MaxDiscardRatio = -1 }));

        // Assert
        Assert.Equal(3, set.Options.MaxDiscardRatio);
        Assert.Equal(CheckOptions.Default.MaxDiscardRatio, unset.Options.MaxDiscardRatio);
        Assert.Contains("MaxDiscardRatio", negative.Error);
    }

    [Fact]
    public async Task Discover_WithNegativeMinDuration_ShouldReportItAtDiscovery()
    {
        // Arrange
        var attribute = new PropertyAttribute { MinDuration = -1 };

        // Act
        var testCase = Assert.IsType<PropertyTestCase>(await TestHost.Discover(typeof(Samples), nameof(Samples.Fine), attribute));

        // Assert
        Assert.Contains("MinDuration", testCase.Error);
    }

    [Fact]
    public async Task Discover_WithNegativeMaxReportedItems_ShouldReportItAtDiscovery()
    {
        // Arrange
        var attribute = new PropertyAttribute { MaxReportedItems = -1 };

        // Act
        var testCase = Assert.IsType<PropertyTestCase>(await TestHost.Discover(typeof(Samples), nameof(Samples.Fine), attribute));

        // Assert
        Assert.Contains("MaxReportedItems", testCase.Error);
    }

    [Fact]
    public async Task Discover_WithOutOfRangeSettings_ShouldReportThemAtDiscovery()
    {
        // Arrange
        var attribute = new PropertyAttribute { RunCount = -1 };

        // Act
        var testCase = Assert.IsType<PropertyTestCase>(await TestHost.Discover(typeof(Samples), nameof(Samples.Fine), attribute));

        // Assert
        Assert.StartsWith($"[Property] method Samples.{nameof(Samples.Fine)}: ", testCase.Error);
        Assert.Contains("RunCount", testCase.Error);
    }

    [Theory]
    [InlineData(nameof(Samples.Wrong_example_count), "[Example] has 1 value but the method has 2 parameters.")]
    [InlineData(nameof(Samples.Unconvertible_example), "[Example] parameter 'x' (Int32): cannot use \"nope\".")]
    [InlineData(nameof(Samples.Out_of_range_example), "[Example] parameter 'b' (Byte): cannot use 300.")]
    [InlineData(nameof(Samples.Null_example_on_a_value_type), "[Example] parameter 'x' (Int32): cannot use null")]
    public async Task Discover_WithInvalidExample_ShouldCreateAnErrorTestCaseNamingTheProblem(
        string method, string expectedMessage)
    {
        // Act
        var testCase = Assert.IsType<PropertyTestCase>(await TestHost.Discover(typeof(Samples), method));

        // Assert
        Assert.StartsWith($"[Property] method Samples.{method}: ", testCase.Error);
        Assert.Contains(expectedMessage, testCase.Error);
    }

    [Theory]
    [InlineData(nameof(Samples.Narrowing_example))]
    [InlineData(nameof(Samples.Null_example))]
    public async Task Discover_WithExampleTheParameterCanHold_ShouldDiscoverCleanly(string method)
    {
        // Act
        var testCase = Assert.IsType<PropertyTestCase>(await TestHost.Discover(typeof(Samples), method));

        // Assert
        Assert.Null(testCase.Error);
    }

    [Fact]
    public async Task Discover_WithReplayAndExample_ShouldReportThemAsIncompatible()
    {
        // Arrange
        var attribute = new PropertyAttribute { Replay = "1:2" };

        // Act
        var testCase = Assert.IsType<PropertyTestCase>(
            await TestHost.Discover(typeof(Samples), nameof(Samples.Pinned), attribute));

        // Assert
        Assert.StartsWith($"[Property] method Samples.{nameof(Samples.Pinned)}: ", testCase.Error);
        Assert.Contains("would never be checked", testCase.Error);
    }

    [Fact]
    public async Task Run_WithErrorTestCase_ShouldFail()
    {
        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Generic));

        // Assert
        var failed = Assert.Single(messages.OfType<global::Xunit.Sdk.ITestFailed>());
        Assert.Contains("generic methods are not supported", failed.Messages[0]);
    }

    [Fact]
    public async Task Discover_WithErrorTestCase_ShouldKeepItsTraitsSoFiltersCanStillExcludeIt()
    {
        // Act
        var testCase = Assert.IsType<PropertyTestCase>(
            await TestHost.Discover(typeof(Samples), nameof(Samples.Categorised_but_unsupported)));

        // Assert
        Assert.NotNull(testCase.Error);
        Assert.Equal(["Integration"], testCase.Traits["Category"]);
    }

    [Fact]
    public async Task Run_WithSkippedErrorTestCase_ShouldSkipItRatherThanFail()
    {
        // Arrange
        var attribute = new PropertyAttribute { Skip = "not yet" };

        // Act
        var messages = await TestHost.Run(typeof(Samples), nameof(Samples.Generic), attribute);

        // Assert
        var skipped = Assert.Single(messages.OfType<global::Xunit.Sdk.ITestSkipped>());
        Assert.Equal("not yet", skipped.Reason);
        Assert.Empty(messages.OfType<global::Xunit.Sdk.ITestFailed>());
    }
}

public sealed class PropertyTestCaseSerializationTests
{
    public static class Formatters
    {
        public static ReportFormatters All => ReportFormatters.Empty;
    }

    private sealed class Samples
    {
        public void Fine(int x) => _ = x;
    }

    [Fact]
    public async Task Serialization_WithEverySettingSet_ShouldRoundTripTheTestCase()
    {
        // Arrange
        var attribute = new PropertyAttribute { RunCount = 7, Seed = 9, Replay = "9:3", MaxShrinkAttempts = 3, MaxShrinkWork = 4, Generators = typeof(Samples), Formatters = typeof(Formatters) };
        var original = Assert.IsType<PropertyTestCase>(await Harness.TestHost.Discover(typeof(Samples), nameof(Samples.Fine), attribute));

        // Act
        var serialized = global::Xunit.Sdk.SerializationHelper.Instance.Serialize(original);
        var deserialized = Assert.IsType<PropertyTestCase>(global::Xunit.Sdk.SerializationHelper.Instance.Deserialize(serialized));

        // Assert
        Assert.Equal(original.UniqueID, deserialized.UniqueID);
        Assert.Equal(original.TestCaseDisplayName, deserialized.TestCaseDisplayName);
        Assert.Equal(original.Options, deserialized.Options);
        Assert.Equal(typeof(Samples), deserialized.Generators);
        Assert.Equal(typeof(Formatters), deserialized.Formatters);
        Assert.Equal(nameof(Samples.Fine), deserialized.TestMethod.MethodName);
        Assert.Null(deserialized.Error);
    }

    [Fact]
    public void SerializedCheckOptions_WithEveryOptionNonDefault_ShouldRoundTripEveryOption()
    {
        // Arrange
        var options = new CheckOptions
        {
            RunCount = 7,
            MinDuration = TimeSpan.FromSeconds(20),
            Diagnostics = true,
            MeasureTime = true,
            Seed = 9,
            Replay = new Replay(9, 3),
            MaxDiscardRatio = 3,
            MaxShrinkAttempts = 5,
            MaxShrinkWork = 6,
            Report = new ReportOptions { MaxItems = 8 },
            CoverageConfidence = new Confidence { Certainty = 1_000_000, Tolerance = 0.8 }
        };
        Assert.NotEqual(CheckOptions.Default, options);

        // Act
        var serialized = global::Xunit.Sdk.SerializationHelper.Instance.Serialize(new SerializedCheckOptions(options));
        var deserialized = Assert.IsType<SerializedCheckOptions>(global::Xunit.Sdk.SerializationHelper.Instance.Deserialize(serialized));

        // Assert
        Assert.Equal(options, deserialized.Options);
    }

    [Fact]
    public void SerializedCheckOptions_WithMissingKeys_ShouldUseDefaultsForOnlyTheMissingSettings()
    {
        // Arrange
        var info = new global::Xunit.Sdk.XunitSerializationInfo(global::Xunit.Sdk.SerializationHelper.Instance);
        info.AddValue("cc", 1_000_000L);
        var serialized = new SerializedCheckOptions();

        // Act
        serialized.Deserialize(info);

        // Assert
        Assert.Equal(CheckOptions.Default with
        {
            CoverageConfidence = Confidence.Default with { Certainty = 1_000_000 }
        }, serialized.Options);
    }

    [Fact]
    public async Task Serialization_WithErrorTestCase_ShouldRoundTripTheErrorSoTheExecutionProcessReportsIt()
    {
        // Arrange
        var original = Assert.IsType<PropertyTestCase>(
            await Harness.TestHost.Discover(typeof(Samples), nameof(Samples.Fine), new PropertyAttribute { RunCount = -1 }));

        // Act
        var serialized = global::Xunit.Sdk.SerializationHelper.Instance.Serialize(original);
        var deserialized = Assert.IsType<PropertyTestCase>(global::Xunit.Sdk.SerializationHelper.Instance.Deserialize(serialized));

        // Assert
        Assert.Equal(original.Error, deserialized.Error);
        Assert.Contains("RunCount", deserialized.Error);
    }

    [Fact]
    public async Task Serialization_WithDefaultSettings_ShouldRoundTripTheDefaults()
    {
        // Arrange
        var original = Assert.IsType<PropertyTestCase>(await Harness.TestHost.Discover(typeof(Samples), nameof(Samples.Fine)));

        // Act
        var serialized = global::Xunit.Sdk.SerializationHelper.Instance.Serialize(original);
        var deserialized = Assert.IsType<PropertyTestCase>(global::Xunit.Sdk.SerializationHelper.Instance.Deserialize(serialized));

        // Assert
        Assert.Equal(CheckOptions.Default, deserialized.Options);
        Assert.Null(deserialized.Generators);
    }
}
