using QuickCheck.Running;

namespace QuickCheck;

/// <summary>
/// Input and discard statistics count only fresh examples. Timings also cover pinned
/// examples, saved failures, replay and shrinking. Diagnostics do not change coverage rules.
/// </summary>
public sealed class PropertyDiagnostics
{
    internal PropertyDiagnostics(
        InputObservations? observations,
        IReadOnlyDictionary<DiscardReason, int> generationDiscards,
        IReadOnlyDictionary<DiscardReason, int> bodyDiscards,
        CheckTimings? timings,
        int attempts,
        int passes)
    {
        Inputs = observations?.Inputs ?? [];
        OmittedCount = observations?.OmittedCount ?? 0;
        InputsEnabled = observations.HasValue;
        GenerationDiscards = generationDiscards;
        BodyDiscards = bodyDiscards;
        Timings = timings;
        FreshAttempts = attempts;
        FreshPasses = passes;
        FreshDiscards = generationDiscards.Values.Sum() + bodyDiscards.Values.Sum();
    }

    /// <summary>
    /// Gets up to 16 paths from fresh passes or body discards. Timing alone leaves the list empty.
    /// </summary>
    public IReadOnlyList<InputDistribution> Inputs { get; }

    /// <summary>Counts known paths QuickCheck skipped.</summary>
    public int OmittedCount { get; }

    /// <summary>Counts discarded fresh draws by reason, excluding retries within a draw.</summary>
    public IReadOnlyDictionary<DiscardReason, int> GenerationDiscards { get; }

    /// <summary>Counts fresh examples the body discarded for each reason.</summary>
    public IReadOnlyDictionary<DiscardReason, int> BodyDiscards { get; }

    /// <summary>Gets phase timings, or null if timing is off.</summary>
    public CheckTimings? Timings { get; }

    /// <summary>Counts fresh draws, including any final failure.</summary>
    public int FreshAttempts { get; }

    /// <summary>Counts fresh passes, excluding pinned examples and replays.</summary>
    public int FreshPasses { get; }

    /// <summary>Counts fresh examples the generator or body discarded.</summary>
    public int FreshDiscards { get; }

    /// <summary>
    /// Returns true if the discard rate reaches 80% for 100 or more fresh attempts,
    /// or 100% for 1 to 99. Returns false for zero attempts.
    /// </summary>
    public bool HasHighDiscardRate => FreshAttempts >= 100
        ? FreshDiscards * 5L >= FreshAttempts * 4L
        : FreshAttempts > 0 && FreshDiscards == FreshAttempts;

    internal bool InputsEnabled { get; }
}
