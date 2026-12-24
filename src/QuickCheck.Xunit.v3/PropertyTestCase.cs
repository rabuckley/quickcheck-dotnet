using Xunit.Sdk;
using Xunit.v3;

namespace QuickCheck.Xunit;

/// <summary>
/// The test case for a <see cref="PropertyAttribute"/> method. It runs
/// through the standard xUnit pipeline (fixtures, before/after attributes,
/// timeouts, output capture) but replaces the final method invocation with a
/// property check over generated arguments, or, when the method cannot be run
/// as a property, with the <see cref="Error"/> describing why.
/// </summary>
public sealed class PropertyTestCase : XunitTestCase, ISelfExecutingXunitTestCase
{
    private CheckOptions? _options;

    /// <summary>
    /// Called by the de-serializer; should only be called by deriving classes
    /// for de-serialization purposes.
    /// </summary>
    [Obsolete("Called by the de-serializer; should only be called by deriving classes for de-serialization purposes")]
    public PropertyTestCase()
    {
    }

    /// <summary>
    /// Initializes a test case that checks a property with <paramref name="options"/>, or that
    /// reports <paramref name="error"/> if it is not <see langword="null"/>.
    /// <paramref name="generators"/> and <paramref name="formatters"/> are the
    /// <see cref="PropertyAttribute.Generators"/> and <see cref="PropertyAttribute.Formatters"/>
    /// types. The other parameters are those of <see cref="XunitTestCase"/>.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="options"/> sets <see cref="CheckOptions.Formatters"/>. Pass
    /// <paramref name="formatters"/> instead.
    /// </exception>
    public PropertyTestCase(
        IXunitTestMethod testMethod,
        string testCaseDisplayName,
        string uniqueID,
        bool @explicit,
        Type[]? skipExceptions = null,
        string? skipReason = null,
        Type? skipType = null,
        string? skipUnless = null,
        string? skipWhen = null,
        Dictionary<string, HashSet<string>>? traits = null,
        string? sourceFilePath = null,
        int? sourceLineNumber = null,
        int? timeout = null,
        CheckOptions? options = null,
        Type? generators = null,
        string? error = null,
        Type? formatters = null)
        : base(
            testMethod,
            testCaseDisplayName,
            uniqueID,
            @explicit,
            skipExceptions,
            skipReason,
            skipType,
            skipUnless,
            skipWhen,
            traits,
            testMethodArguments: null,
            sourceFilePath,
            sourceLineNumber,
            timeout)
    {
        if (options is not null && options.Formatters != ReportFormatters.Empty)
        {
            throw new ArgumentException(
                $"Formatters cannot be serialized with the test case. Name the type that supplies them with {nameof(formatters)}.",
                nameof(options));
        }

        _options = options ?? CheckOptions.Default;
        Formatters = formatters;
        Generators = generators;
        Error = error;
    }

    /// <summary>
    /// The options the <see cref="PropertyAttribute"/> declares, except for
    /// <see cref="CheckOptions.Formatters"/>, which the runner reads from the
    /// <see cref="Formatters"/> type.
    /// </summary>
    public CheckOptions Options =>
        _options ?? throw new InvalidOperationException("The test case has not been initialized or deserialized.");

    /// <summary>
    /// The <see cref="PropertyAttribute.Generators"/> type, if any.
    /// </summary>
    public Type? Generators { get; private set; }

    /// <summary>
    /// The <see cref="PropertyAttribute.Formatters"/> type, if any.
    /// </summary>
    public Type? Formatters { get; private set; }

    /// <summary>
    /// Why the method cannot be run as a property, or <see langword="null"/>
    /// when it can. Running the test reports this instead of checking
    /// anything; discovery, skipping, traits, and filtering are unaffected, so
    /// a broken property can still be skipped or filtered out like any test.
    /// </summary>
    public string? Error { get; private set; }

    /// <inheritdoc />
    public async ValueTask<RunSummary> Run(
        ExplicitOption explicitOption,
        IMessageBus messageBus,
        object?[] constructorArguments,
        ExceptionAggregator aggregator,
        CancellationTokenSource cancellationTokenSource,
        ParallelMode parallelMode,
        ExecutionScheduler scheduler,
        FixtureMappingManager methodFixtureMappings)
    {
        var tests = await CreateTests().ConfigureAwait(false);

        return await PropertyTestCaseRunner.Instance.Run(
            this,
            tests,
            messageBus,
            aggregator,
            cancellationTokenSource,
            parallelMode,
            scheduler,
            TestCaseDisplayName,
            SkipReason,
            explicitOption,
            constructorArguments,
            methodFixtureMappings).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override void Serialize(IXunitSerializationInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        base.Serialize(info);

        info.AddValue("qc.options", new SerializedCheckOptions(Options));
        info.AddValue("qc.generators", Generators);
        info.AddValue("qc.formatters", Formatters);
        info.AddValue("qc.error", Error);
    }

    /// <inheritdoc />
    protected override void Deserialize(IXunitSerializationInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        base.Deserialize(info);

        _options = info.GetValue<SerializedCheckOptions>("qc.options")?.Options ?? CheckOptions.Default;
        Generators = info.GetValue<Type>("qc.generators");
        Formatters = info.GetValue<Type>("qc.formatters");
        Error = info.GetValue<string>("qc.error");
    }
}
