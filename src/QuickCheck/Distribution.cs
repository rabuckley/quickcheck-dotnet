using System.Collections.ObjectModel;
using System.Globalization;

namespace QuickCheck;

/// <summary>
/// Ranges and percentiles use only finite numbers and keep their type and precision.
/// </summary>
public sealed class Distribution
{
    private readonly object[] _percentiles;
    private readonly bool _strings;

    internal Distribution(object[] percentiles, bool strings)
    {
        _percentiles = percentiles;
        _strings = strings;
    }

    /// <summary>Gets the number of observations, including null and non-finite values.</summary>
    public int Count { get; internal init; }

    /// <summary>Counts nulls.</summary>
    public int NullCount { get; internal init; }

    /// <summary>Counts zeros, including negative zero.</summary>
    public int ZeroCount { get; internal init; }

    /// <summary>Counts finite nonzero numbers.</summary>
    public int NonZeroCount { get; internal init; }

    /// <summary>Counts NaNs and infinities.</summary>
    public int NonFiniteCount { get; internal init; }

    /// <summary>Gets the smallest finite number, or null if none.</summary>
    public object? Minimum => Percentile(0);

    /// <summary>Gets the largest finite number, or null if none.</summary>
    public object? Maximum => Percentile(100);

    /// <summary>
    /// Gets the median of finite numbers, or null if none. An even count gives the lower middle value.
    /// </summary>
    public object? Median => Percentile(50);

    /// <summary>Gets the smallest finite nonzero number, or null if none.</summary>
    public object? NonZeroMinimum { get; internal init; }

    /// <summary>Gets the largest finite nonzero number, or null if none.</summary>
    public object? NonZeroMaximum { get; internal init; }

    /// <summary>Gets the lower median of finite nonzero numbers, or null if none.</summary>
    public object? NonZeroMedian { get; internal init; }

    /// <summary>Gets the 95th percentile of finite nonzero numbers, or null if none.</summary>
    public object? NonZeroP95 { get; internal init; }

    /// <summary>
    /// True when a check samples more than 4,096 finite non-zero numbers and estimates
    /// percentiles from a reservoir. Generator inspection always computes exact percentiles.
    /// </summary>
    public bool PercentilesEstimated { get; internal init; }

    /// <summary>
    /// Gets up to 16 categories with the highest retained counts, excluding nulls and numbers.
    /// Ordinal key order breaks ties. Counts are lower bounds when <see cref="FrequencyErrorBound"/>
    /// is positive. Keys are <c>true</c>, <c>false</c>, enum names or exact projected strings.
    /// Enum values and flag combinations without a name use hexadecimal keys starting with <c>0x</c>.
    /// </summary>
    public IReadOnlyDictionary<string, int> Frequencies { get; internal init; } = ReadOnlyDictionary<string, int>.Empty;

    /// <summary>Counts non-null categorical observations unaccounted for by <see cref="Frequencies"/>.</summary>
    public int OtherCount { get; internal init; }

    /// <summary>
    /// Bounds the undercount per reported category. It is zero for inspection and checks
    /// with at most 4,096 distinct categories.
    /// </summary>
    public int FrequencyErrorBound { get; internal init; }

    /// <summary>
    /// Returns the nearest-rank percentile of finite numbers, or null if none.
    /// Even when <see cref="PercentilesEstimated"/> is true, 0 and 100 give the exact
    /// minimum and maximum.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="percentile"/> is below 0 or above 100.</exception>
    public object? Percentile(int percentile)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(percentile);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(percentile, 100);
        return _percentiles.Length == 0 ? null : _percentiles[percentile];
    }

    private static string FormatRange(object? minimum, object? maximum) => Equals(minimum, maximum)
        ? FormattableString.Invariant($"{minimum}")
        : FormattableString.Invariant($"{minimum}–{maximum}");

    /// <summary>
    /// Computes the null percentage over all observations and other percentages over non-null values.
    /// Quotes projected strings and truncates them after 64 characters.
    /// </summary>
    public override string ToString()
    {
        if (Count == 0)
        {
            return "no observations";
        }

        var parts = new List<string>();
        var present = Count - NullCount;
        if (Minimum is not null)
        {
            parts.Add(FormatRange(Minimum, Maximum));
            var estimate = PercentilesEstimated ? "estimated " : "";
            if (!Equals(Minimum, Maximum))
            {
                parts.Add(FormattableString.Invariant(
                    $"{estimate}p25 {Percentile(25)}, median {Median}, p75 {Percentile(75)}, p95 {Percentile(95)}"));
            }

            if (ZeroCount > 0)
            {
                parts.Add($"{Rate(ZeroCount, present)} zero");
            }

            if (ZeroCount > 0 && NonZeroCount > 0)
            {
                parts.Add($"non-zero {FormatRange(NonZeroMinimum, NonZeroMaximum)}");
                if (!Equals(NonZeroMinimum, NonZeroMaximum))
                {
                    parts.Add(FormattableString.Invariant($"{estimate}median {NonZeroMedian}, p95 {NonZeroP95}"));
                }
            }
        }

        if (NonFiniteCount > 0)
        {
            parts.Add($"{Rate(NonFiniteCount, present)} non-finite");
        }

        foreach (var (category, frequency) in Frequencies)
        {
            var name = _strings
                ? ValueFormatter.Format(Abbreviate(category))
                : category;
            parts.Add($"{name} {Rate(frequency, present)}");
        }

        if (OtherCount > 0)
        {
            parts.Add(FrequencyErrorBound > 0
                ? $"unassigned {Rate(OtherCount, present)} (category counts may be low by up to {FrequencyErrorBound} each)"
                : $"other categories {Rate(OtherCount, present)} (showing the {Frequencies.Count} most frequent)");
        }

        if (NullCount > 0)
        {
            parts.Add($"{Rate(NullCount, Count)} null");
        }

        return string.Join(", ", parts);
    }

    private static string Abbreviate(string text) => text.Length <= 64
        ? text
        : text[..(char.IsSurrogatePair(text, 63) ? 63 : 64)] + "…";

    private static string Rate(int count, int total)
    {
        var percent = count * 100.0 / total;
        return percent switch
        {
            < 0.1 => "<0.1%",
            > 99.9 and < 100 => ">99.9%",
            _ => percent.ToString("0.#", CultureInfo.InvariantCulture) + "%"
        };
    }
}
