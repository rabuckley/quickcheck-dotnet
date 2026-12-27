namespace QuickCheck;

/// <summary>
/// Represents the options that control how a <see cref="Property{T}"/> or an
/// <see cref="AsyncProperty{T}"/> is checked.
/// </summary>
public sealed record CheckOptions
{
    /// <summary>
    /// Gets the default options.
    /// </summary>
    public static CheckOptions Default { get; } = new();

    /// <summary>
    /// Gets the number of fresh examples that must pass. The default is 100.
    /// Pinned examples and saved failures do not count. <see cref="MinDuration"/>
    /// and <see cref="CoverageConfidence"/> can extend the run.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is less than or equal to zero.
    /// </exception>
    public int RunCount
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 100;

    /// <summary>
    /// Gets the minimum time to spend generating and checking fresh examples.
    /// The timer starts after pinned examples and saved failures. It does not limit
    /// shrinking. The default, <see cref="TimeSpan.Zero"/>, adds no time to the run.
    /// </summary>
    /// <remarks>
    /// The run ends successfully on the first pass that meets the time requirement,
    /// <see cref="RunCount"/> and any <see cref="CoverageConfidence"/> requirements.
    /// After 1,000,000,000 draws, QuickCheck ignores the time requirement.
    /// Timing changes how many examples run but preserves the sequence for replay.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is negative.
    /// </exception>
    public TimeSpan MinDuration
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
            field = value;
        }
    }

    /// <summary>
    /// Gets the seed for fresh examples. Use <see langword="null"/> for a new seed
    /// per check. The same seed repeats the sequence. <see cref="FailureStore"/>
    /// and <see cref="Replay"/> use each token's seed. See <see cref="PropertyResult{T}.Seed"/>.
    /// </summary>
    public ulong? Seed { get; init; }

    /// <summary>
    /// Gets the token identifying the single example to check, as reported by an earlier failure, or
    /// <see langword="null"/> to generate examples as usual. A replayed example is shrunk in the same
    /// way as a freshly generated failure. A property with examples pinned by
    /// <see cref="Property{T}.Example"/> cannot be replayed, because a replay would leave those
    /// examples unchecked.
    /// </summary>
    public Replay? Replay { get; init; }

    /// <summary>
    /// Saves tokens for generated counterexamples and generator failures.
    /// QuickCheck skips the store by default (<see langword="null"/>) and on <see cref="Replay"/>.
    /// </summary>
    /// <remarks>
    /// After pinned examples, QuickCheck retries tokens in ordinal file name order
    /// with the current generator, even with a fixed <see cref="Seed"/>. It tries to delete
    /// the token after a pass or discard. On failure it shrinks any counterexample and reports
    /// the original token. Retries do not affect <see cref="RunCount"/>, <see cref="MinDuration"/>,
    /// discard limits or statistics.
    /// </remarks>
    public FailureStore? FailureStore { get; init; }

    /// <summary>
    /// Gets the number of discarded examples tolerated for each example that must pass, before the
    /// check gives up with <see cref="PropertyOutcome.Exhausted"/>. The check may give up before
    /// the budget is spent, when the discards so far make spending it all but certain. The
    /// default is 10.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is less than or equal to zero.
    /// </exception>
    public int MaxDiscardRatio
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 10;

    /// <summary>
    /// Gets the confidence to which <see cref="Property.Cover"/> requirements are checked. The
    /// default, <see langword="null"/>, prints an unmet requirement as a warning and passes. When
    /// set, <see cref="RunCount"/> is the fewest examples that must pass; the check looks at the
    /// coverage at <see cref="RunCount"/> and after 100, 200, 400, … passes until every requirement
    /// is known to be met or one is known to be missed, so a run can be much longer than
    /// <see cref="RunCount"/>, and a known miss fails with
    /// <see cref="PropertyOutcome.InsufficientCoverage"/> even before <see cref="RunCount"/>.
    /// </summary>
    public Confidence? CoverageConfidence { get; init; }

    /// <summary>
    /// Gets the maximum number of candidate examples the shrinker may evaluate while minimising a
    /// failure. The default is 10,000; zero disables shrinking. See
    /// <see cref="MaxShrinkWork"/>, which bounds the replay work those candidates may cost.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is negative.
    /// </exception>
    public int MaxShrinkAttempts
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    } = 10_000;

    /// <summary>
    /// Gets the maximum total number of choices the shrinker may replay while minimising a failure,
    /// summed over the candidates it evaluates: a candidate costs one attempt and as many choices as
    /// replaying it consumes, padding included. Shrinking stops when this or <see cref="MaxShrinkAttempts"/> is spent, whichever
    /// comes first, so a counterexample with a very large choice sequence gives up early instead of
    /// spending the whole attempt budget replaying it. The default is 5,000,000, which leaves
    /// examples of up to 500 choices limited only by <see cref="MaxShrinkAttempts"/>; zero disables
    /// shrinking.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is negative.
    /// </exception>
    public int MaxShrinkWork
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    } = 5_000_000;

    /// <summary>
    /// Reports input distributions and discards for fresh examples. Output may include
    /// numbers and enum names. Defaults to false.
    /// </summary>
    public bool Diagnostics { get; init; }

    /// <summary>
    /// Times each phase in <see cref="CheckTimings"/> even when <see cref="Diagnostics"/> is off.
    /// Defaults to false.
    /// </summary>
    public bool MeasureTime { get; init; }

    /// <summary>
    /// Gets the options that control how the report prints a counterexample. The default is
    /// <see cref="ReportOptions.Default"/>.
    /// </summary>
    public ReportOptions Report
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = ReportOptions.Default;
}
