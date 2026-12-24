using System.Collections.ObjectModel;

namespace QuickCheck.Running;

/// <summary>
/// Accumulates the <see cref="ExampleStatistics"/> of the examples that passed during one check,
/// and produces the <see cref="PropertyStatistics"/> snapshot a result carries.
/// </summary>
internal sealed class RunStatistics
{
    private readonly Dictionary<string, int> _labels = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, int>> _tables = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _coverMinimums = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets whether a <see cref="CoverageLook"/> has found every requirement stated so far met.
    /// </summary>
    public bool IsCoverageSettled { get; private set; }

    /// <summary>
    /// Records that every requirement stated so far is met. It holds until an example states a new
    /// requirement or raises a minimum.
    /// </summary>
    public void SettleCoverage() => IsCoverageSettled = true;

    /// <summary>
    /// Counts one passed example: each label it hit counts once, a label it registered without
    /// hitting still appears (at its existing count), each collected value counts once, and a covered
    /// label keeps the largest minimum required so far.
    /// </summary>
    public void Merge(ExampleStatistics? example)
    {
        if (example is null)
        {
            return;
        }

        foreach (var (label, hit) in example.Labels)
        {
            _labels[label] = _labels.GetValueOrDefault(label) + (hit ? 1 : 0);
        }

        foreach (var (name, value) in example.Collected)
        {
            if (!_tables.TryGetValue(name, out var table))
            {
                table = new Dictionary<string, int>(StringComparer.Ordinal);
                _tables.Add(name, table);
            }

            table[value] = table.GetValueOrDefault(value) + 1;
        }

        foreach (var (label, minimumPercent) in example.CoverMinimums)
        {
            if (!_coverMinimums.TryGetValue(label, out var existing) || minimumPercent > existing)
            {
                _coverMinimums[label] = minimumPercent;
                IsCoverageSettled = false;
            }
        }
    }

    /// <summary>
    /// Gets each <see cref="Property.Cover"/> requirement's minimum and the number of passed examples
    /// that hit its label, for a <see cref="CoverageLook"/> to decide without a snapshot.
    /// </summary>
    public IEnumerable<(double MinimumPercent, int Count)> CoverRequirements =>
        _coverMinimums.Select(requirement => (requirement.Value, _labels[requirement.Key]));

    /// <summary>
    /// Takes a snapshot in which every requirement is met, for a check whose coverage is settled and
    /// for a replayed example, which is never held to a coverage requirement.
    /// </summary>
    public PropertyStatistics ToPropertyStatistics() => ToPropertyStatistics(static (_, _) => true);

    /// <summary>
    /// Takes an immutable snapshot in which a <see cref="Property.Cover"/> requirement is met when
    /// its count reaches the minimum share of <paramref name="testsRun"/>, the number of examples
    /// that passed.
    /// </summary>
    public PropertyStatistics ToPropertyStatistics(int testsRun) =>
        // Compared without dividing, so that 100 means every example and 0 is met even when no
        // example passed.
        ToPropertyStatistics((minimumPercent, count) => count * 100.0 >= minimumPercent * testsRun);

    /// <summary>
    /// Takes an immutable snapshot in which a <see cref="Property.Cover"/> requirement is met
    /// unless <paramref name="look"/> finds it <see cref="CoverageVerdict.Unmet"/>.
    /// </summary>
    public PropertyStatistics ToPropertyStatistics(CoverageLook look) =>
        ToPropertyStatistics((minimumPercent, count) => look.Verdict(minimumPercent, count) != CoverageVerdict.Unmet);

    private PropertyStatistics ToPropertyStatistics(Func<double, int, bool> isMet)
    {
        // Every coverage requirement registers a label, even if it never hits.
        if (_labels.Count == 0 && _tables.Count == 0)
        {
            return PropertyStatistics.Empty;
        }

        var labels = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(_labels, StringComparer.Ordinal));

        var tables = new ReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>(
            _tables.ToDictionary(
                static table => table.Key,
                static IReadOnlyDictionary<string, int> (table) =>
                    new ReadOnlyDictionary<string, int>(
                        new Dictionary<string, int>(table.Value, StringComparer.Ordinal)),
                StringComparer.Ordinal));

        var coverage = _coverMinimums
            .OrderBy(static requirement => requirement.Key, StringComparer.Ordinal)
            .Select(requirement => new CoverageRequirement(
                requirement.Key,
                requirement.Value,
                _labels[requirement.Key],
                isMet(requirement.Value, _labels[requirement.Key])))
            .ToArray()
            .AsReadOnly();

        return new PropertyStatistics(labels, tables, coverage);
    }
}
