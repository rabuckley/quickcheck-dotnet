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
    /// Gets the number of generated examples that must pass before the property is reported as
    /// passed. When <see cref="MinDuration"/> or <see cref="CoverageConfidence"/> is set it is the
    /// fewest that must pass; the check may run longer. Examples pinned with
    /// <see cref="Property{T}.Example"/> are checked on top of this count rather than out of it. The
    /// default is 100.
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
    /// Gets the shortest time to keep generating examples for. Once <see cref="RunCount"/> examples
    /// have passed, the check carries on until this much time is up and passes on the next example
    /// that does. The default, <see cref="TimeSpan.Zero"/>, ends it at <see cref="RunCount"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The clock decides how many examples of the sequence are checked, never what they are, so a
    /// failure replays from its token as usual. The time starts after the examples pinned with
    /// <see cref="Property{T}.Example"/> and does not limit shrinking.
    /// </para>
    /// <para>
    /// When <see cref="CoverageConfidence"/> is set, the check also carries on until a look has found
    /// every requirement met. A check stops waiting for the time once it has drawn 1,000,000,000
    /// examples, because a <see cref="QuickCheck.Replay"/> token has to be able to number them.
    /// </para>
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
    /// Gets the seed that examples are generated from, or <see langword="null"/> to choose a fresh
    /// seed for each check. The same seed and options always generate the same examples, although
    /// with <see cref="MinDuration"/> the clock decides how many of them are checked. The seed used
    /// is reported in <see cref="PropertyResult{T}.Seed"/>.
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
    /// Gets the formatters that choose how values print in the report. They change only its text,
    /// not which examples are checked or how a failure shrinks. The default is
    /// <see cref="ReportFormatters.Empty"/>.
    /// </summary>
    public ReportFormatters Formatters
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = ReportFormatters.Empty;

    /// <summary>
    /// Gets the maximum number of items the report prints from each collection in a counterexample.
    /// A command sequence always prints in full. The default is 100.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is less than or equal to zero.
    /// </exception>
    public int MaxReportedItems
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 100;
}
