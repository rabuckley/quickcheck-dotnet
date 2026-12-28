using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using Xunit;
using Xunit.v3;

namespace QuickCheck.Xunit;

/// <summary>
/// Marks a test method as a property: xUnit generates each parameter from a
/// <see cref="Generator{T}"/>, runs the method on many examples, and on failure
/// reports the smallest example it can shrink to.
/// </summary>
/// <remarks>
/// <para>
/// Each parameter's generator is found, in order, from: a
/// <see cref="GeneratorAttribute"/> on the parameter; a public static
/// <c>Generator&lt;T&gt;</c> member of the <see cref="Generators"/> type; the
/// parameter type's <see cref="IArbitrary{TSelf}"/> implementation; or a
/// built-in default for primitives, strings, enums, nullables, arrays and
/// lists, tuples, and types with a single public constructor (records
/// included), applied recursively.
/// </para>
/// <para>
/// The method may return <see langword="void"/>, <see cref="bool"/>,
/// <see cref="Task"/>, <see cref="ValueTask"/>, or their <see cref="bool"/>
/// forms; a <see langword="false"/> return falsifies the property just as an
/// exception does. Call <see cref="Property.Assume"/> to discard an example.
/// </para>
/// </remarks>
[XunitTestCaseDiscoverer(typeof(PropertyDiscoverer))]
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public class PropertyAttribute(
    [CallerFilePath] string? sourceFilePath = null,
    [CallerLineNumber] int sourceLineNumber = -1)
    : FactAttribute(sourceFilePath, sourceLineNumber)
{
    /// <summary>
    /// Adds input distributions and discards to test output.
    /// See <see cref="CheckOptions.Diagnostics"/>.
    /// </summary>
    public bool Diagnostics { get; set; }

    /// <summary>Reports phase timings. See <see cref="CheckOptions.MeasureTime"/>.</summary>
    public bool MeasureTime { get; set; }

    /// <summary>
    /// Sets <see cref="CheckOptions.RunCount"/> for fresh examples.
    /// Zero (the default) uses the library default.
    /// </summary>
    public int RunCount { get; set; }

    /// <summary>
    /// The shortest time to keep generating examples for, in milliseconds; see
    /// <see cref="CheckOptions.MinDuration"/>. Zero (the default) stops at
    /// <see cref="RunCount"/>. A <see cref="FactAttribute.Timeout"/> on the same
    /// test must be longer.
    /// </summary>
    public int MinDuration { get; set; }

    /// <summary>
    /// Sets <see cref="CheckOptions.Seed"/> for fresh examples. The default is a new
    /// seed per run. The test output reports the seed used.
    /// </summary>
    public ulong Seed
    {
        get;
        set
        {
            field = value;
            HasSeed = true;
        }
    }

    internal bool HasSeed { get; private set; }

    /// <summary>
    /// A replay token (<c>seed:run</c>) from an earlier failure report; see
    /// <see cref="CheckOptions.Replay"/>. Checks only that example.
    /// </summary>
    public string? Replay { get; set; }

    /// <summary>
    /// Sets the directory for saved failures. Discovery resolves relative paths
    /// against <see cref="AppContext.BaseDirectory"/>. The default, <see langword="null"/>,
    /// disables <see cref="CheckOptions.FailureStore"/>.
    /// </summary>
    public string? FailureStoreDirectory { get; set; }

    /// <summary>
    /// The number of discards tolerated per passed example; see
    /// <see cref="CheckOptions.MaxDiscardRatio"/>. Zero (the default) uses the
    /// library default.
    /// </summary>
    public int MaxDiscardRatio { get; set; }

    /// <summary>
    /// The shrinking budget; see <see cref="CheckOptions.MaxShrinkAttempts"/>.
    /// Negative (the default) uses the library default; zero disables shrinking.
    /// </summary>
    public int MaxShrinkAttempts { get; set; } = -1;

    /// <summary>
    /// The shrinking work budget; see <see cref="CheckOptions.MaxShrinkWork"/>.
    /// Negative (the default) uses the library default; zero disables shrinking.
    /// </summary>
    public int MaxShrinkWork { get; set; } = -1;

    /// <summary>
    /// The maximum number of items to print from each collection; see
    /// <see cref="ReportOptions.MaxItems"/>. Zero (the default) uses the
    /// library default.
    /// </summary>
    public int MaxReportedItems { get; set; }

    /// <summary>
    /// Sets <see cref="CheckOptions.CoverageConfidence"/> to <see cref="Confidence.Default"/>: an
    /// unmet <see cref="Property.Cover"/> requirement fails the test instead of printing a warning,
    /// and the property may run many more than <see cref="RunCount"/> examples to decide. A true
    /// rate near the stated minimum is the slowest to decide, and the smaller the minimum the more
    /// examples it takes: thousands to tens of thousands at 50%, a million or more at 1%. Set
    /// <see cref="FactAttribute.Timeout"/> on a test whose minimum is small.
    /// </summary>
    public bool CheckCoverage { get; set; }

    /// <summary>
    /// A type whose public static <c>Generator&lt;T&gt;</c> properties, fields, or
    /// parameterless methods supply the generator for any parameter (or
    /// nested member) of type <c>T</c>. A <see cref="GeneratorAttribute"/> can
    /// also name its members, private ones included.
    /// </summary>
    public Type? Generators { get; set; }

    /// <summary>
    /// A type with one public static <see cref="ReportFormatters"/> property,
    /// field, or parameterless method, which chooses how arguments print in the
    /// report; see <see cref="ReportOptions.Formatters"/>.
    /// </summary>
    public Type? Formatters { get; set; }

    /// <summary>
    /// The <see cref="CheckOptions"/> these settings describe.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A setting is out of range.</exception>
    /// <exception cref="FormatException"><see cref="Replay"/> is not a valid token.</exception>
    internal CheckOptions ToCheckOptions(IXunitTestMethod testMethod)
    {
        var options = CheckOptions.Default;

        if (Diagnostics || MeasureTime)
        {
            options = options with { Diagnostics = Diagnostics, MeasureTime = MeasureTime };
        }

        if (RunCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(RunCount), RunCount, "RunCount must be positive, or zero for the default.");
        }

        if (RunCount != 0)
        {
            options = options with { RunCount = RunCount };
        }

        if (MinDuration < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MinDuration), MinDuration, "MinDuration must be positive, or zero to stop at RunCount.");
        }

        if (MinDuration != 0)
        {
            options = options with { MinDuration = TimeSpan.FromMilliseconds(MinDuration) };
        }

        if (HasSeed)
        {
            options = options with { Seed = Seed };
        }

        if (Replay is not null)
        {
            options = options with { Replay = QuickCheck.Replay.Parse(Replay) };
        }

        if (FailureStoreDirectory is not null)
        {
            if (string.IsNullOrWhiteSpace(FailureStoreDirectory))
            {
                throw new PropertyDefinitionException($"{nameof(FailureStoreDirectory)} cannot be empty.");
            }

            var directory = Path.GetFullPath(FailureStoreDirectory, AppContext.BaseDirectory);
            options = options with { FailureStore = new FailureStore(directory, PropertyId(testMethod)) };
        }

        if (MaxDiscardRatio < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxDiscardRatio), MaxDiscardRatio, "MaxDiscardRatio must be positive, or zero for the default.");
        }

        if (MaxDiscardRatio != 0)
        {
            options = options with { MaxDiscardRatio = MaxDiscardRatio };
        }

        if (MaxShrinkAttempts >= 0)
        {
            options = options with { MaxShrinkAttempts = MaxShrinkAttempts };
        }

        if (MaxShrinkWork >= 0)
        {
            options = options with { MaxShrinkWork = MaxShrinkWork };
        }

        if (MaxReportedItems < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxReportedItems), MaxReportedItems, "MaxReportedItems must be positive, or zero for the default.");
        }

        if (MaxReportedItems != 0)
        {
            options = options with { Report = new ReportOptions { MaxItems = MaxReportedItems } };
        }

        if (CheckCoverage)
        {
            options = options with { CoverageConfidence = Confidence.Default };
        }

        return options;
    }

    private static string PropertyId(IXunitTestMethod testMethod)
    {
        var testClass = testMethod.TestClass.Class;
        var assembly = testClass.Assembly;
        var framework = assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
        if (assembly.GetCustomAttribute<TargetPlatformAttribute>() is { } platform)
        {
            framework = $"{framework}:{platform.PlatformName}";
        }

        var method = testMethod.Method;
        var types = method.GetParameters().Select(static parameter => parameter.ParameterType.ToString());
        return $"{assembly.GetName().Name}:{framework}:{testClass}.{method.Name}({string.Join(",", types)})";
    }
}
