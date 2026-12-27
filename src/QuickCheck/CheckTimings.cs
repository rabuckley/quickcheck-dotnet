namespace QuickCheck;

/// <summary>
/// With <see cref="CheckOptions.MeasureTime"/>, totals include failures, discards and time
/// awaiting the body. They exclude input observation and reporting. Skipped phases take
/// <see cref="TimeSpan.Zero"/>.
/// </summary>
public sealed class CheckTimings
{
    internal CheckTimings()
    {
    }

    /// <summary>Gets total draw time for fresh examples.</summary>
    public TimeSpan Generation { get; internal init; }

    /// <summary>Gets total body time for fresh examples.</summary>
    public TimeSpan Body { get; internal init; }

    /// <summary>Gets total body time for pinned examples.</summary>
    public TimeSpan PinnedExamples { get; internal init; }

    /// <summary>Gets total draw and body time for saved failures.</summary>
    public TimeSpan SavedFailures { get; internal init; }

    /// <summary>Gets draw and body time for the <see cref="CheckOptions.Replay"/> example.</summary>
    public TimeSpan Replay { get; internal init; }

    /// <summary>Gets total shrinking time, including candidate runs.</summary>
    public TimeSpan Shrinking { get; internal init; }

    /// <summary>Gets the time to rebuild the original and minimal counterexamples.</summary>
    public TimeSpan Counterexamples { get; internal init; }
}
