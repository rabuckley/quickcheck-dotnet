namespace QuickCheck.Running;

internal abstract class DistributionBuilder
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

    public int Count { get; private set; }
    public int NullCount { get; private set; }
    public int UnmeasuredCount { get; private set; }
    public int NonNullCount => Count - NullCount;
    protected int MeasuredCount => NonNullCount - UnmeasuredCount;

    public static bool Supports(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return IsCategorical(type) || NumericZeros.ContainsKey(type);
    }

    public static DistributionBuilder Create(Type type, bool exact = false)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        if (IsCategorical(underlying))
        {
            return new CategoryCounts(underlying == typeof(string), exact);
        }

        if (NumericZeros.TryGetValue(underlying, out var zero))
        {
            return new NumericSample(zero, exact);
        }

        throw new NotSupportedException(
            $"Cannot summarize {type.Name}. Project a number, boolean, enum or string instead.");
    }

    private static bool IsCategorical(Type type) => type.IsEnum || type == typeof(bool) || type == typeof(string);

    public void Add(object? value)
    {
        Count++;
        if (value is null)
        {
            NullCount++;
        }
        else
        {
            AddNonNull(value);
        }
    }

    public void AddUnmeasured()
    {
        Count++;
        UnmeasuredCount++;
    }

    protected abstract void AddNonNull(object value);

    public abstract Distribution Build();
}
