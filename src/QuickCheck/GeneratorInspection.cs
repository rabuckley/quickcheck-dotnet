using QuickCheck.Running;

namespace QuickCheck;

/// <summary>
/// Summarizes generator draws without running a property.
/// </summary>
public sealed class GeneratorInspection
{
    internal GeneratorInspection(
        ulong seed,
        int requestedCount,
        DistributionBuilder observations,
        IReadOnlyDictionary<DiscardReason, int> discardsByReason)
    {
        Seed = seed;
        RequestedCount = requestedCount;
        Distribution = observations.Build();
        EffectiveCategoryCount = (observations as CategoryCounts)?.EffectiveCount;
        DiscardsByReason = discardsByReason;
        Discards = discardsByReason.Values.Sum();
    }

    /// <summary>Gets the sample seed.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the requested sample size.</summary>
    public int RequestedCount { get; }

    /// <summary>Counts successful draws, including projections that return null.</summary>
    public int AcceptedCount => Distribution.Count;

    /// <summary>Returns true if the sample reached the requested size.</summary>
    public bool IsComplete => AcceptedCount == RequestedCount;

    /// <summary>Counts discarded draws, excluding retries within a draw.</summary>
    public int Discards { get; }

    /// <summary>Counts discarded draws by reason.</summary>
    public IReadOnlyDictionary<DiscardReason, int> DiscardsByReason { get; }

    /// <summary>Summarizes projections of successful draws.</summary>
    public Distribution Distribution { get; }

    /// <summary>
    /// Gets the inverse Simpson index, the equivalent number of equally common categories.
    /// It includes categories in <see cref="Distribution.OtherCount"/> and excludes nulls.
    /// Returns null for numeric, empty or all-null samples.
    /// </summary>
    public double? EffectiveCategoryCount { get; }

    /// <summary>Summarizes the sample size, discard count, seed and distribution.</summary>
    public override string ToString() =>
        FormattableString.Invariant($"Accepted {AcceptedCount} of {RequestedCount} samples, discarded {Discards} (seed {Seed}). {Distribution}");
}
