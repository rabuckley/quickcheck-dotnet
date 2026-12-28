using QuickCheck.Choices;

namespace QuickCheck.Running;

internal readonly record struct NumericComparison(object Threshold, bool ThresholdIsZero, InputRate Above);

internal sealed class NumericSample(object zero, bool exact) : DistributionBuilder
{
    private const int SampleLimit = 4096;
    private readonly IComparable _zero = (IComparable)zero;
    private readonly Reservoir _negative = new();
    private readonly Reservoir _positive = new();
    private Xoshiro256StarStar? _random;
    private int _zeroCount;
    private object? _nonZeroMinimum;
    private object? _nonZeroMaximum;

    public int NonZeroCount => _negative.Observed + _positive.Observed;
    private int FiniteCount => _zeroCount + NonZeroCount;
    private bool Estimated => _negative.Estimated || _positive.Estimated;

    protected override void AddNonNull(object value)
    {
        if (value is double d && !double.IsFinite(d)
            || value is float f && !float.IsFinite(f)
            || value is Half h && !Half.IsFinite(h))
        {
            return;
        }

        var number = (IComparable)value;
        var sign = number.CompareTo(_zero);
        if (sign == 0)
        {
            _zeroCount++;
            return;
        }

        if (_nonZeroMinimum is null || number.CompareTo(_nonZeroMinimum) < 0)
        {
            _nonZeroMinimum = number;
        }

        if (_nonZeroMaximum is null || number.CompareTo(_nonZeroMaximum) > 0)
        {
            _nonZeroMaximum = number;
        }

        var (sample, other) = sign < 0 ? (_negative, _positive) : (_positive, _negative);
        if (exact || NonZeroCount < SampleLimit)
        {
            sample.Append(number);
            return;
        }

        _random ??= Xoshiro256StarStar.ForRun(0, 0);

        // Always dropping the last slot would favour earlier draws.
        if (sample.Retained < SampleLimit / 2)
        {
            other.Evict(_random);
            sample.Append(number);
            return;
        }

        sample.Consider(number, _random);
    }

    public override Distribution Build() => new(Percentiles())
    {
        Count = Count,
        NullCount = NullCount,
        UnmeasuredCount = UnmeasuredCount,
        NonFiniteCount = MeasuredCount - FiniteCount,
        ZeroCount = _zeroCount,
        NonZeroCount = NonZeroCount,
        NonZeroMinimum = _nonZeroMinimum,
        NonZeroMaximum = _nonZeroMaximum,
        NonZeroMedian = NonZeroCount == 0 ? null : Percentile(50, zeros: 0),
        NonZeroP95 = NonZeroCount == 0 ? null : Percentile(95, zeros: 0),
        PercentilesEstimated = Estimated
    };

    private object[] Percentiles()
    {
        if (NonZeroCount == 0)
        {
            return _zeroCount == 0 ? [] : Enumerable.Repeat<object>(_zero, 101).ToArray();
        }

        var percentiles = new object[101];
        percentiles[0] = _negative.Observed == 0 && _zeroCount > 0 ? _zero : _nonZeroMinimum!;
        percentiles[100] = _positive.Observed == 0 && _zeroCount > 0 ? _zero : _nonZeroMaximum!;
        for (var p = 1; p < 100; p++)
        {
            percentiles[p] = Percentile(p, _zeroCount);
        }

        return percentiles;
    }

    private IComparable Percentile(int percentile, int zeros)
    {
        var rank = (percentile * (long)(NonZeroCount + zeros) + 99) / 100;
        return AtRank(rank, zeros);
    }

    private IComparable AtRank(long rank, int zeros)
    {
        if (rank <= _negative.Observed)
        {
            return _negative.AtRank(rank);
        }

        rank -= _negative.Observed;
        return rank <= zeros ? _zero : _positive.AtRank(rank - zeros);
    }

    public NumericComparison? Compare(NumericSample discarded)
    {
        if (FiniteCount == 0 || discarded.FiniteCount == 0 || Estimated || discarded.Estimated)
        {
            return null;
        }

        var passes = new Cursor(this);
        var discards = new Cursor(discarded);
        NumericComparison? largest = null;

        while (passes.Remaining > 0 && discards.Remaining > 0)
        {
            var kept = passes.Current;
            var removed = discards.Current;
            var threshold = kept.CompareTo(removed) <= 0 ? kept : removed;
            passes.AdvancePast(threshold);
            discards.AdvancePast(threshold);
            var above = new InputRate(passes.Remaining, FiniteCount, discards.Remaining, discarded.FiniteCount);
            if (largest is null || Math.Abs(above.ChangeNumerator) > Math.Abs(largest.Value.Above.ChangeNumerator))
            {
                largest = new NumericComparison(threshold, threshold.CompareTo(_zero) == 0, above);
            }
        }

        return largest;
    }

    private sealed class Reservoir
    {
        private readonly List<IComparable> _values = [];
        private bool _sorted;

        public int Observed { get; private set; }
        public int Retained => _values.Count;
        public bool Estimated => Observed > Retained;

        public void Append(IComparable number)
        {
            Observed++;
            _values.Add(number);
            _sorted = false;
        }

        public void Consider(IComparable number, Xoshiro256StarStar random)
        {
            Observed++;
            var slot = (int)random.NextUInt64Inclusive((ulong)(Observed - 1));
            if (slot < Retained)
            {
                _values[slot] = number;
                _sorted = false;
            }
        }

        public void Evict(Xoshiro256StarStar random)
        {
            var slot = (int)random.NextUInt64Inclusive((ulong)(Retained - 1));
            _values[slot] = _values[^1];
            _values.RemoveAt(Retained - 1);
            _sorted = false;
        }

        public IComparable AtRank(long rank)
        {
            if (!_sorted)
            {
                _values.Sort();
                _sorted = true;
            }

            return _values[(int)((rank * Retained - 1) / Observed)];
        }
    }

    private sealed class Cursor(NumericSample sample)
    {
        public int Remaining { get; private set; } = sample.FiniteCount;
        public IComparable Current => sample.AtRank(sample.FiniteCount - Remaining + 1, sample._zeroCount);

        public void AdvancePast(IComparable threshold)
        {
            if (threshold.CompareTo(sample._zero) == 0)
            {
                Remaining = sample._positive.Observed;
                return;
            }

            while (Remaining > 0 && Current.CompareTo(threshold) == 0)
            {
                Remaining--;
            }
        }
    }
}
