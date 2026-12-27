namespace QuickCheck.Running;

internal sealed class CategoryCounts(bool exact = false)
{
    private const int TrackingLimit = 4096;

    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);

    public int FrequencyErrorBound { get; private set; }

    public void Add(object value)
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
        FrequencyErrorBound++;
        foreach (var key in _counts.Keys.ToArray())
        {
            if (--_counts[key] == 0)
            {
                _counts.Remove(key);
            }
        }
    }

    public IReadOnlyDictionary<string, int> MostFrequent() =>
        _counts.OrderByDescending(static pair => pair.Value)
            .ThenBy(static pair => pair.Key, StringComparer.Ordinal)
            .Take(16)
            .ToDictionary(StringComparer.Ordinal)
            .AsReadOnly();

    public double? EffectiveCount(int present) =>
        present == 0 || FrequencyErrorBound > 0 ? null : (double)present * present / _counts.Values.Sum(static n => (long)n * n);
}
