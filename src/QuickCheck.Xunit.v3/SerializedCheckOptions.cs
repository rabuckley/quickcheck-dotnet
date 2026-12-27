using Xunit.Sdk;

namespace QuickCheck.Xunit;

internal sealed class SerializedCheckOptions : IXunitSerializable
{
    private CheckOptions? _options;

    // Called by the deserializer via `Activator.CreateInstance`
    public SerializedCheckOptions()
    {
    }

    public SerializedCheckOptions(CheckOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    public CheckOptions Options => _options
        ?? throw new InvalidOperationException("The options have not been initialized or deserialized.");

    public void Serialize(IXunitSerializationInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        info.AddValue("diag", Options.Diagnostics);
        info.AddValue("time", Options.MeasureTime);
        info.AddValue("rc", Options.RunCount);
        info.AddValue("md", Options.MinDuration);
        info.AddValue("seed", Options.Seed);
        info.AddValue("replay", Options.Replay?.ToString());
        info.AddValue("fsd", Options.FailureStore?.DirectoryPath);
        info.AddValue("fsi", Options.FailureStore?.PropertyId);
        info.AddValue("mdr", Options.MaxDiscardRatio);
        info.AddValue("msa", Options.MaxShrinkAttempts);
        info.AddValue("msw", Options.MaxShrinkWork);
        info.AddValue("mri", Options.Report.MaxItems);
        info.AddValue("cc", Options.CoverageConfidence?.Certainty);
        info.AddValue("ct", Options.CoverageConfidence?.Tolerance);
    }

    public void Deserialize(IXunitSerializationInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        _options = new CheckOptions
        {
            Diagnostics = info.GetValue<bool?>("diag") ?? false,
            MeasureTime = info.GetValue<bool?>("time") ?? false,
            RunCount = info.GetValue<int?>("rc") ?? CheckOptions.Default.RunCount,
            MinDuration = info.GetValue<TimeSpan?>("md") ?? CheckOptions.Default.MinDuration,
            Seed = info.GetValue<ulong?>("seed"),
            Replay = info.GetValue<string>("replay") is { } replay ? Replay.Parse(replay) : null,
            FailureStore = info.GetValue<string>("fsd") is { } directory && info.GetValue<string>("fsi") is { } id
                ? new FailureStore(directory, id)
                : null,
            MaxDiscardRatio = info.GetValue<int?>("mdr") ?? CheckOptions.Default.MaxDiscardRatio,
            MaxShrinkAttempts = info.GetValue<int?>("msa") ?? CheckOptions.Default.MaxShrinkAttempts,
            MaxShrinkWork = info.GetValue<int?>("msw") ?? CheckOptions.Default.MaxShrinkWork,
            Report = new ReportOptions { MaxItems = info.GetValue<int?>("mri") ?? ReportOptions.Default.MaxItems },
            CoverageConfidence = info.GetValue<long?>("cc") is { } certainty
                ? new Confidence { Certainty = certainty, Tolerance = info.GetValue<double?>("ct") ?? Confidence.Default.Tolerance }
                : null
        };
    }
}
