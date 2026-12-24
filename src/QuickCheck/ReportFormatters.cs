using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace QuickCheck;

/// <summary>
/// Represents an immutable set of functions that choose how values of a type print in failure
/// reports, in place of the format <see cref="ValueFormatter"/> would use.
/// </summary>
/// <remarks>
/// A formatter applies wherever a matching value appears in a counterexample, including inside
/// tuples, collections, records and command sequences. It does not apply inside a type that prints
/// its contents with its own <c>ToString</c>. <see langword="null"/> always prints as <c>null</c>.
/// Formatters run with the invariant culture as the current culture.
/// </remarks>
public sealed class ReportFormatters
{
    private readonly Entry[] _entries;

    private ReportFormatters(Entry[] entries)
    {
        _entries = entries;
    }

    /// <summary>
    /// Gets the set with no formatters.
    /// </summary>
    public static ReportFormatters Empty { get; } = new([]);

    /// <summary>
    /// Returns a set that also prints every value that is a <typeparamref name="T"/>, derived types
    /// included, with <paramref name="format"/>. When several formatters match a value, the report
    /// uses the last one added.
    /// </summary>
    public ReportFormatters Add<T>(Func<T, string> format)
    {
        ArgumentNullException.ThrowIfNull(format);

        return Add<T>((value, _) => format(value));
    }

    /// <summary>
    /// Returns a set that also prints every value that is a <typeparamref name="T"/>, derived types
    /// included, with <paramref name="format"/>. The context passed to <paramref name="format"/>
    /// prints parts of the value, or the value without this formatter. When several formatters match
    /// a value, the report uses the last one added.
    /// </summary>
    public ReportFormatters Add<T>(Func<T, ReportFormatContext, string> format)
    {
        ArgumentNullException.ThrowIfNull(format);

        return new ReportFormatters(
        [
            .. _entries,
            new Entry(static value => value is T && !IsReinterpreted(value.GetType(), typeof(T)), (value, context) => format((T)value, context))
        ]);
    }

    internal int Count => _entries.Length;

    /// <summary>
    /// Finds the last matching formatter among the first <paramref name="remaining"/> added, and sets
    /// <paramref name="remaining"/> to the number added before it.
    /// </summary>
    internal Func<object, ReportFormatContext, string>? Find(object value, ref int remaining)
    {
        while (remaining > 0)
        {
            var entry = _entries[--remaining];

            if (entry.Matches(value))
            {
                return entry.Format;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether reading a <paramref name="source"/> as a <paramref name="target"/> it is assignable to
    /// would reinterpret the bits of its items. The runtime, unlike C#, converts a <c>uint[]</c> or an
    /// enum array to <c>int[]</c>, and so a <c>List&lt;uint[]&gt;</c> to
    /// <c>IEnumerable&lt;int[]&gt;</c>.
    /// </summary>
    private static bool IsReinterpreted(Type source, Type target)
    {
        if (source == target)
        {
            return false;
        }

        if (source.IsArray)
        {
            // Every generic interface an array implements has the item type as its only argument.
            var targetItem = target.IsArray ? target.GetElementType()
                : target.IsGenericType ? target.GetGenericArguments()[0]
                : null;

            if (targetItem is null)
            {
                return false;
            }

            var sourceItem = source.GetElementType()!;

            return targetItem.IsValueType ? sourceItem != targetItem : IsReinterpreted(sourceItem, targetItem);
        }

        if (!target.IsGenericType)
        {
            return false;
        }

        var definition = target.GetGenericTypeDefinition();
        var parameters = definition.GetGenericArguments();
        var targetArguments = target.GetGenericArguments();

        // A type can implement the interface more than once, and one sound conversion is enough.
        var conversions = Interfaces(source).Prepend(source)
            .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == definition && target.IsAssignableFrom(type))
            .ToList();

        return conversions.Count > 0 && conversions.All(conversion =>
            conversion.GetGenericArguments().Where((argument, i) => IsArgumentReinterpreted(argument, i)).Any());

        // Arguments that differ belong to a variant parameter, since the types would not convert otherwise.
        bool IsArgumentReinterpreted(Type argument, int i) =>
            parameters[i].GenericParameterAttributes.HasFlag(GenericParameterAttributes.Contravariant)
                ? IsReinterpreted(targetArguments[i], argument)
                : IsReinterpreted(argument, targetArguments[i]);
    }

    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2070:UnrecognizedReflectionPattern",
        Justification = "A formatter's own type is kept because it is cast to, and a trimmed-away "
            + "interface only means that a reinterpreted array is not recognised.")]
    private static Type[] Interfaces(Type type) => type.GetInterfaces();

    private readonly record struct Entry(
        Func<object, bool> Matches,
        Func<object, ReportFormatContext, string> Format);
}
