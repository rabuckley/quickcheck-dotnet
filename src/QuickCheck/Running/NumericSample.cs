using QuickCheck.Choices;

namespace QuickCheck.Running;

internal sealed class NumericSample(object zero, bool exact)
{
    private const int SampleLimit = 4096;
    private readonly List<object> _nonZeros = [];
    private Xoshiro256StarStar? _random;
    private IComparable? _zero;

    public int ZeroCount { get; private set; }
    public int NonZeroCount { get; private set; }
    public object? NonZeroMinimum { get; private set; }
    public object? NonZeroMaximum { get; private set; }
    public bool Estimated => NonZeroCount > _nonZeros.Count;

    public void Add(IComparable number)
    {
        // Preserve the exact zero count so rare non-zero values get the whole reservoir.
        if (zero.Equals(number))
        {
            _zero ??= number;
            ZeroCount++;
            return;
        }

        if (NonZeroMinimum is null || number.CompareTo(NonZeroMinimum) < 0)
        {
            NonZeroMinimum = number;
        }

        if (NonZeroMaximum is null || number.CompareTo(NonZeroMaximum) > 0)
        {
            NonZeroMaximum = number;
        }

        NonZeroCount++;
        if (exact || NonZeroCount <= SampleLimit)
        {
            _nonZeros.Add(number);
            return;
        }

        _random ??= Xoshiro256StarStar.ForRun(0, 0);
        var slot = (int)_random.NextUInt64Inclusive((ulong)(NonZeroCount - 1));
        if (slot < SampleLimit)
        {
            _nonZeros[slot] = number;
        }
    }

    public (object[] All, object? NonZeroMedian, object? NonZeroP95) Percentiles()
    {
        if (NonZeroCount == 0)
        {
            return (ZeroCount == 0 ? [] : Enumerable.Repeat<object>(_zero!, 101).ToArray(), null, null);
        }

        _nonZeros.Sort();
        var percentiles = new object[101];
        percentiles[0] = _zero?.CompareTo(NonZeroMinimum) < 0 ? _zero : NonZeroMinimum!;
        percentiles[100] = _zero?.CompareTo(NonZeroMaximum) > 0 ? _zero : NonZeroMaximum!;

        // Each retained non-zero represents NonZeroCount / sample size observations.
        // Multiply both weights by the sample size to keep rank comparisons integral.
        var negatives = _zero is null ? 0 : ~_nonZeros.BinarySearch(_zero);
        long weight = Estimated ? NonZeroCount : 1;
        var negativeWeight = negatives * weight;
        var zeroWeight = ZeroCount * (Estimated ? (long)_nonZeros.Count : 1);
        var totalWeight = zeroWeight + _nonZeros.Count * weight;
        for (var p = 1; p < 100; p++)
        {
            var rank = Rank(p, totalWeight);
            if (rank > negativeWeight && rank <= negativeWeight + zeroWeight)
            {
                percentiles[p] = _zero!;
                continue;
            }

            var nonZeroRank = rank > negativeWeight ? rank - zeroWeight : rank;
            percentiles[p] = _nonZeros[(int)((nonZeroRank - 1) / weight)];
        }

        return (percentiles, NonZeroPercentile(50), NonZeroPercentile(95));
    }

    private object NonZeroPercentile(int percentile) => _nonZeros[(int)Rank(percentile, _nonZeros.Count) - 1];

    private static long Rank(int percentile, long count) => (percentile * count + 99) / 100;
}
