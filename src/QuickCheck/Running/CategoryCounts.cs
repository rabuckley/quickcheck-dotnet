namespace QuickCheck.Running;

internal readonly record struct CategoryComparison(double Distance, string? Category, InputRate Rate);

internal sealed class CategoryCounts(bool strings, bool exact) : DistributionBuilder
{
    private const int TrackingLimit = 4096;

    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);

    private int _frequencyErrorBound;

    protected override void AddNonNull(object value)
    {
        var category = value switch
        {
            bool flag => flag ? "true" : "false",
            Enum member => Enum.GetName(member.GetType(), member) ?? $"0x{member:X}",
            _ => (string)value
        };

        if (_counts.TryGetValue(category, out var count) || exact || _counts.Count < TrackingLimit)
        {
            _counts[category] = count + 1;
            return;
        }

        // Each Misra–Gries cancellation hides at most one occurrence per category.
        _frequencyErrorBound++;
        foreach (var key in _counts.Keys.ToArray())
        {
            if (--_counts[key] == 0)
            {
                _counts.Remove(key);
            }
        }
    }

    public double? EffectiveCount => MeasuredCount == 0 || _frequencyErrorBound > 0
        ? null
        : (double)MeasuredCount * MeasuredCount / _counts.Values.Sum(static n => (long)n * n);

    public override Distribution Build()
    {
        var frequencies = _counts.OrderByDescending(static pair => pair.Value)
            .ThenBy(static pair => pair.Key, StringComparer.Ordinal)
            .Take(16)
            .ToDictionary(StringComparer.Ordinal)
            .AsReadOnly();

        return new Distribution(strings)
        {
            Count = Count,
            NullCount = NullCount,
            UnmeasuredCount = UnmeasuredCount,
            Frequencies = frequencies,
            OtherCount = MeasuredCount - frequencies.Values.Sum(),
            FrequencyErrorBound = _frequencyErrorBound
        };
    }

    public CategoryComparison? Compare(CategoryCounts discarded)
    {
        if (Count == 0 || discarded.Count == 0 || UnmeasuredCount > 0 || discarded.UnmeasuredCount > 0
            || _frequencyErrorBound > 0 || discarded._frequencyErrorBound > 0)
        {
            return null;
        }

        var nulls = new InputRate(NullCount, Count, discarded.NullCount, discarded.Count);
        var gain = Math.Max(0L, nulls.ChangeNumerator);

        string? category = null;
        var largest = new InputRate(0, Count, 0, discarded.Count);
        foreach (var key in _counts.Keys.Union(discarded._counts.Keys, StringComparer.Ordinal))
        {
            var rate = new InputRate(_counts.GetValueOrDefault(key), Count,
                discarded._counts.GetValueOrDefault(key), discarded.Count);
            gain += Math.Max(0L, rate.ChangeNumerator);
            var change = Math.Abs(rate.ChangeNumerator);
            var previous = Math.Abs(largest.ChangeNumerator);
            if (change > previous || (change == previous && string.CompareOrdinal(key, category) < 0))
            {
                category = key;
                largest = rate;
            }
        }

        var distance = gain / ((double)Count * (Count + (long)discarded.Count));
        return new CategoryComparison(distance, category, largest);
    }
}
