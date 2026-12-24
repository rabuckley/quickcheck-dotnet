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
/// <para>
/// If trimming removes interface metadata, a formatter for <c>IEnumerable&lt;int[]&gt;</c>, for
/// example, can match a collection of <c>uint[]</c> and print large unsigned values as negative.
/// </para>
/// </remarks>
public sealed class ReportFormatters
{
    private readonly Registration? _last;

    private ReportFormatters(Registration? last)
    {
        _last = last;
    }

    /// <summary>
    /// Gets the set with no formatters.
    /// </summary>
    public static ReportFormatters Empty { get; } = new(last: null);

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

        return new ReportFormatters(new Registration(
            static value => value is T && !IsReinterpreted(value.GetType(), typeof(T)),
            (value, context) => format((T)value, context),
            Previous: this));
    }

    internal Registration? Resolve(object value)
    {
        for (var registration = _last; registration is not null; registration = registration.Previous._last)
        {
            if (registration.Matches(value))
            {
                return registration;
            }
        }

        return null;
    }

    /// <summary>
    /// The runtime, unlike C#, converts a <c>uint[]</c> or an enum array to <c>int[]</c>, and so a
    /// <c>List&lt;uint[]&gt;</c> to <c>IEnumerable&lt;int[]&gt;</c>. A formatter for the target type
    /// would then print the wrong values.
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

        // A formatter for an interface can also call the interfaces it inherits.
        var targets = target.IsInterface ? Interfaces(target).Prepend(target) : [target];

        return targets.Any(type => type.IsGenericType && HasReinterpretedConversion(source, type));
    }

    /// <summary>
    /// Checks every conversion, because a type can implement an interface more than once and the
    /// runtime can pick a reinterpreting conversion even when another matches exactly.
    /// </summary>
    private static bool HasReinterpretedConversion(Type source, Type target)
    {
        var definition = target.GetGenericTypeDefinition();
        var parameters = definition.GetGenericArguments();
        var targetArguments = target.GetGenericArguments();

        return Interfaces(source).Prepend(source)
            .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == definition && target.IsAssignableFrom(type))
            .Any(conversion => conversion.GetGenericArguments().Where((argument, i) => IsArgumentReinterpreted(argument, i)).Any());

        // Arguments that differ belong to a variant parameter, or the types would not convert.
        bool IsArgumentReinterpreted(Type argument, int i) =>
            parameters[i].GenericParameterAttributes.HasFlag(GenericParameterAttributes.Contravariant)
                ? IsReinterpreted(targetArguments[i], argument)
                : IsReinterpreted(argument, targetArguments[i]);
    }

    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2070:UnrecognizedReflectionPattern",
        Justification = "The cast keeps the formatter's target type. If trimming removes another "
            + "interface, the check can miss an array reinterpretation and the formatter can print "
            + "incorrect values, such as negative numbers for unsigned elements.")]
    private static Type[] Interfaces(Type type) => type.GetInterfaces();

    internal sealed record Registration(
        Func<object, bool> Matches,
        Func<object, ReportFormatContext, string> Format,
        ReportFormatters Previous);
}
