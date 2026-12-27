using QuickCheck.Running;

namespace QuickCheck;

/// <summary>Identifies a pattern common to all fresh passes.</summary>
public enum InputWarning
{
    /// <summary>The value was always null.</summary>
    AlwaysNull,

    /// <summary>The string or collection was always empty.</summary>
    AlwaysEmpty,

    /// <summary>The number was always zero.</summary>
    AlwaysZero
}

/// <summary>
/// Summarizes an argument or member before the property body runs.
/// Distances compare fresh passes with those passes plus body discards.
/// </summary>
public sealed class InputDistribution
{
    internal const int MinimumPasses = 100;

    internal InputDistribution(
        string path, bool isLength, DistributionBuilder passed, DistributionBuilder? discarded,
        int passes, int bodyDiscards)
    {
        Path = path;
        Distribution = passed.Build();
        IsLength = isLength;
        DiscardedObservedCount = discarded?.Count ?? 0;
        DiscardedNonNullCount = discarded?.NonNullCount ?? 0;
        FullyObserved = passes > 0 && Distribution.Count == passes && DiscardedObservedCount == bodyDiscards
            && Distribution.UnmeasuredCount == 0 && discarded is not { UnmeasuredCount: > 0 };

        switch (passed, discarded)
        {
            case (NumericSample numbers, NumericSample removed):
                DiscardedNonZeroCount = removed.NonZeroCount;
                NumericComparison = numbers.Compare(removed);
                break;
            case (CategoryCounts categories, CategoryCounts removed):
                CategoryComparison = categories.Compare(removed);
                break;
        }

        if (passes >= MinimumPasses && Distribution.Count == passes)
        {
            if (Distribution.NullCount == passes)
            {
                Warning = InputWarning.AlwaysNull;
            }
            else if (Distribution.ZeroCount == passes)
            {
                Warning = isLength ? InputWarning.AlwaysEmpty : InputWarning.AlwaysZero;
            }
        }
    }

    /// <summary>Gets the argument, tuple item or type name, plus any member name.</summary>
    public string Path { get; }

    /// <summary>Summarizes fresh passes that reached this path.</summary>
    public Distribution Distribution { get; }

    /// <summary>Returns true for string or collection lengths.</summary>
    public bool IsLength { get; }

    /// <summary>Counts body discards that reached this path, including unmeasured values.</summary>
    public int DiscardedObservedCount { get; }

    /// <summary>Counts non-null values in body discards, including unmeasured values.</summary>
    public int DiscardedNonNullCount { get; }

    /// <summary>
    /// Counts finite nonzero numbers or positive lengths in body discards.
    /// </summary>
    public int DiscardedNonZeroCount { get; }

    /// <summary>
    /// Gets the total variation distance (0 to 1) for booleans or enums at body entry and in passes.
    /// Null counts as a category. Returns null for other types or if passes or body discards
    /// lack observations, include unmeasured values or use estimated counts.
    /// </summary>
    public double? CategoryDistance => CategoryComparison?.Distance;

    /// <summary>
    /// Gets the Kolmogorov–Smirnov distance (0 to 1) for finite numbers or lengths at body
    /// entry and in passes. Returns null if passes or body discards lack finite values
    /// or use estimated percentiles.
    /// </summary>
    public double? NumericDistance => NumericComparison is { } comparison ? Math.Abs(comparison.Above.Change) : null;

    /// <summary>
    /// Gets the lowest observed value where cumulative proportions differ most, in its original
    /// numeric type. Returns null when <see cref="NumericDistance"/> is null.
    /// </summary>
    public object? NumericThreshold => NumericComparison?.Threshold;

    /// <summary>
    /// Requires at least 100 fresh passes and an observation in each.
    /// Warnings never affect the outcome.
    /// </summary>
    public InputWarning? Warning { get; }

    internal bool FullyObserved { get; }

    internal double LargestChange
    {
        get
        {
            if (!FullyObserved)
            {
                return 0;
            }

            var change = NumericDistance ?? Math.Abs(CategoryComparison?.Rate.Change ?? 0);
            return Math.Max(change, Math.Max(Math.Abs(NonNull.Change), Math.Abs(NonZero.Change)));
        }
    }

    internal CategoryComparison? CategoryComparison { get; }
    internal NumericComparison? NumericComparison { get; }

    internal InputRate NonNull => new(Distribution.Count - Distribution.NullCount, Distribution.Count,
        DiscardedNonNullCount, DiscardedObservedCount);

    internal InputRate NonZero => new(Distribution.NonZeroCount, Distribution.Count,
        DiscardedNonZeroCount, DiscardedObservedCount);
}

internal readonly record struct InputRate(int Hits, int Passes, int DiscardedHits, int Discards)
{
    public int BeforeHits => Hits + DiscardedHits;
    public int BeforeTotal => Passes + Discards;

    // With equal denominators, integer comparisons preserve ties.
    public long ChangeNumerator => (long)Hits * Discards - (long)DiscardedHits * Passes;
    public double Change => ChangeNumerator / ((double)Passes * BeforeTotal);
}
