using System.Collections.ObjectModel;

namespace QuickCheck.Running;

internal sealed class DistributionBuilder
{
    private static readonly Dictionary<Type, object> NumericZeros = new()
    {
        [typeof(sbyte)] = (sbyte)0,
        [typeof(byte)] = (byte)0,
        [typeof(short)] = (short)0,
        [typeof(ushort)] = (ushort)0,
        [typeof(int)] = 0,
        [typeof(uint)] = 0U,
        [typeof(long)] = 0L,
        [typeof(ulong)] = 0UL,
        [typeof(nint)] = (nint)0,
        [typeof(nuint)] = (nuint)0,
        [typeof(Int128)] = Int128.Zero,
        [typeof(UInt128)] = UInt128.Zero,
        [typeof(decimal)] = 0M,
        [typeof(Half)] = Half.Zero,
        [typeof(float)] = 0F,
        [typeof(double)] = 0D
    };

    private readonly bool _strings;
    private readonly CategoryCounts? _categories;
    private readonly NumericSample? _numbers;
    private int _count;
    private int _nullCount;
    private int _nonFiniteCount;

    public DistributionBuilder(Type type, bool exact = false)
    {
        if (!Supports(type))
        {
            throw new NotSupportedException(
                $"Cannot summarize {type.Name}. Project a number, boolean, enum or string instead.");
        }

        _strings = type == typeof(string);
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (IsCategorical(type))
        {
            _categories = new CategoryCounts(exact);
        }
        else
        {
            _numbers = new NumericSample(NumericZeros[type], exact);
        }
    }

    public static bool Supports(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return IsCategorical(type) || NumericZeros.ContainsKey(type);
    }

    private static bool IsCategorical(Type type) => type.IsEnum || type == typeof(bool) || type == typeof(string);

    public static bool IsZero(object? value) =>
        value is not null && NumericZeros.TryGetValue(value.GetType(), out var zero) && zero.Equals(value);

    public static bool IsFinite(object value) => value switch
    {
        Half h => Half.IsFinite(h),
        float f => float.IsFinite(f),
        double d => double.IsFinite(d),
        _ => true
    };

    public void Add(object? value)
    {
        _count++;
        switch (value)
        {
            case null:
                _nullCount++;
                return;
            case object when _categories is not null:
                _categories.Add(value);
                return;
            case object when !IsFinite(value):
                _nonFiniteCount++;
                return;
        }

        _numbers!.Add((IComparable)value);
    }

    public Distribution Snapshot()
    {
        var frequencies = _categories?.MostFrequent() ?? ReadOnlyDictionary<string, int>.Empty;
        var percentiles = _numbers?.Percentiles();
        return new Distribution(percentiles?.All ?? [], _strings)
        {
            PercentilesEstimated = _numbers is { Estimated: true },
            NonZeroMinimum = _numbers?.NonZeroMinimum,
            NonZeroMaximum = _numbers?.NonZeroMaximum,
            NonZeroMedian = percentiles?.NonZeroMedian,
            NonZeroP95 = percentiles?.NonZeroP95,
            Count = _count,
            NullCount = _nullCount,
            ZeroCount = _numbers?.ZeroCount ?? 0,
            NonZeroCount = _numbers?.NonZeroCount ?? 0,
            NonFiniteCount = _nonFiniteCount,
            OtherCount = _categories is null ? 0 : _count - _nullCount - frequencies.Values.Sum(),
            FrequencyErrorBound = _categories?.FrequencyErrorBound ?? 0,
            Frequencies = frequencies
        };
    }

    public double? EffectiveCategoryCount => _categories?.EffectiveCount(_count - _nullCount);
}
