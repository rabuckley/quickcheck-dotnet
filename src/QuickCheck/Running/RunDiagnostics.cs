namespace QuickCheck.Running;

internal sealed class RunDiagnostics(CheckOptions options, TimeProvider clock)
{
    private readonly Dictionary<DiscardReason, int> _generationDiscards = [];
    private readonly Dictionary<DiscardReason, int> _bodyDiscards = [];
    private readonly InputObserver? _inputs = options.Diagnostics ? new(options.Report.Formatters) : null;
    private int _attempts;

    public RunTimings? Timings { get; } = options.MeasureTime ? new(clock) : null;

    public RunTimings.Measurement? BeginGeneration()
    {
        _attempts++;
        return Timings?.Measure(RunPhase.Generation);
    }

    public void DiscardGeneration(DiscardReason reason) =>
        _generationDiscards[reason] = _generationDiscards.GetValueOrDefault(reason) + 1;

    public RunTimings.Measurement? BeginBody<T>(T value)
    {
        _inputs?.Capture(value);
        return Timings?.Measure(RunPhase.Body);
    }

    public void RecordBody(BodyOutcome outcome)
    {
        switch (outcome)
        {
            case BodyOutcome.Passed:
                _inputs?.Commit(passed: true);
                break;
            case BodyOutcome.Discarded discarded:
                _bodyDiscards[discarded.Reason] = _bodyDiscards.GetValueOrDefault(discarded.Reason) + 1;
                _inputs?.Commit(passed: false);
                break;
        }
    }

    public PropertyDiagnostics Snapshot(int testsRun)
    {
        var passes = _attempts == 0 ? 0 : testsRun;
        var observations = _attempts == 0 ? null : _inputs?.Snapshot(passes, _bodyDiscards.Values.Sum());
        return new PropertyDiagnostics(
            observations, _generationDiscards.AsReadOnly(), _bodyDiscards.AsReadOnly(),
            Timings?.Snapshot(), _attempts, passes);
    }
}
