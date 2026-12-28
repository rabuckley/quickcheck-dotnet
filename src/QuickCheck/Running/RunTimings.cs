namespace QuickCheck.Running;

internal enum RunPhase
{
    Generation,
    Body,
    PinnedExamples,
    SavedFailures,
    Replay,
    Shrinking,
    Counterexamples
}

internal sealed class RunTimings(TimeProvider clock)
{
    private static readonly int PhaseCount = Enum.GetValues<RunPhase>().Length;
    private readonly long[] _elapsed = new long[PhaseCount];

    public Measurement Measure(RunPhase phase) => new(this, phase, clock.GetTimestamp());

    private void Finish(RunPhase phase, long start) => _elapsed[(int)phase] += clock.GetTimestamp() - start;

    private TimeSpan Elapsed(RunPhase phase) => clock.GetElapsedTime(0, _elapsed[(int)phase]);

    public CheckTimings Snapshot() => new()
    {
        Generation = Elapsed(RunPhase.Generation),
        Body = Elapsed(RunPhase.Body),
        PinnedExamples = Elapsed(RunPhase.PinnedExamples),
        SavedFailures = Elapsed(RunPhase.SavedFailures),
        Replay = Elapsed(RunPhase.Replay),
        Shrinking = Elapsed(RunPhase.Shrinking),
        Counterexamples = Elapsed(RunPhase.Counterexamples)
    };

    public readonly struct Measurement(RunTimings timings, RunPhase phase, long start) : IDisposable
    {
        public void Dispose() => timings.Finish(phase, start);
    }
}
