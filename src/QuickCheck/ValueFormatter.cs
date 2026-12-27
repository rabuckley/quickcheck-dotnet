using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace QuickCheck;

/// <summary>
/// Formats values for failure reports. The default format quotes strings and characters,
/// prints <see langword="null"/> as <c>null</c> and expands tuples and collections.
/// For plain objects and records without a custom <c>ToString</c>, the formatter reads
/// public instance fields and calls public getters, skipping indexers.
/// </summary>
/// <remarks>
/// If a getter throws, only that property prints as <c>&lt;threw ExceptionType: message&gt;</c>.
/// Other formatting errors replace the value with <c>&lt;Name threw ExceptionType: message&gt;</c>.
/// References to an ancestor print as <c>&lt;cycle&gt;</c>, and nesting beyond
/// <see cref="MaxDepth"/> prints as <c>…</c>.
/// </remarks>
public static class ValueFormatter
{
    /// <summary>
    /// The report expands this many levels of nested values before printing <c>…</c>.
    /// </summary>
    public const int MaxDepth = 64;

    /// <summary>
    /// Formats <paramref name="value"/> with <see cref="ReportOptions.Default"/>.
    /// </summary>
    /// <remarks>
    /// Avoid parsing the output, which can change between versions. Formatting temporarily sets
    /// the current culture to <see cref="CultureInfo.InvariantCulture"/>. Trimming can hide
    /// members from reflection. The report may then omit them or use <c>ToString</c>,
    /// including for <see cref="Memory{T}"/>.
    /// </remarks>
    public static string Format(object? value) => Format(value, ReportOptions.Default);

    /// <summary>
    /// Previews how a report would print <paramref name="value"/> with the given
    /// <see cref="CheckOptions.Report"/> settings.
    /// </summary>
    /// <inheritdoc cref="Format(object?)" path="/remarks"/>
    public static string Format(object? value, ReportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        try
        {
            var rendering = new Rendering(options);
            rendering.Append(value);
            return rendering.ToString();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    private sealed class Rendering
    {
        private readonly StringBuilder _builder = new();
        private readonly HashSet<object> _ancestors = new(ReferenceEqualityComparer.Instance);
        private readonly ReportOptions _options;
        private int _depth;

        public Rendering(ReportOptions options)
        {
            _options = options;
        }

        public override string ToString() => _builder.ToString();

        public void Append(object? value) => Append(value, _options.Formatters);

        private void Append(object? value, ReportFormatters formatters)
        {
            var start = _builder.Length;

            try
            {
                AppendValue(value, formatters);
            }
            catch (Exception exception)
            {
                _builder.Length = start;
                AppendThrew(value?.GetType().Name, exception);
            }
        }

        private void AppendValue(object? value, ReportFormatters formatters)
        {
            if (value is not null && formatters.Resolve(value) is { } registration)
            {
                AppendExpanded(value, container => AppendFormatted(container, registration));
                return;
            }

            switch (value)
            {
                case null:
                    _builder.Append("null");
                    break;

                case string text:
                    AppendQuoted(text, '"');
                    break;

                case Rune rune:
                    _builder.Append("U+").Append(rune.Value.ToString("X4", CultureInfo.InvariantCulture));
                    break;

                case char character:
                    AppendQuoted(character.ToString(), '\'');
                    break;

                case bool flag:
                    _builder.Append(flag ? "true" : "false");
                    break;

                case DateTime dateTime:
                    _builder.Append(dateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK", CultureInfo.InvariantCulture));
                    break;

                case DateTimeOffset dateTimeOffset:
                    _builder.Append(dateTimeOffset.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture));
                    break;

                case DateOnly date:
                    _builder.Append(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                    break;

                case TimeOnly time:
                    _builder.Append(time.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture));
                    break;

                case IFormattable formattable:
                    _builder.Append(formattable.ToString(format: null, CultureInfo.InvariantCulture));
                    break;

                case ICommandSequence sequence:
                    AppendExpanded(sequence, AppendCommands);
                    break;

                case ITuple tuple:
                    AppendExpanded(tuple, AppendTuple);
                    break;

                case IEnumerable items:
                    AppendExpanded(items, AppendCollection);
                    break;

                case not null when AsArray(value) is { } array:
                    AppendExpanded(value, _ => AppendCollection(array));
                    break;

                case not null when AsKeyValuePair(value) is { } pair:
                    AppendExpanded(value, _ => AppendPair(pair));
                    break;

                case not null when ShouldPrintMembers(value.GetType()):
                    AppendExpanded(value, AppendMembers);
                    break;

                default:
                    _builder.Append(value);
                    break;
            }
        }

        private void AppendExpanded<TContainer>(TContainer container, Action<TContainer> expand)
            where TContainer : notnull
        {
            if (_depth == MaxDepth)
            {
                _builder.Append('…');
                return;
            }

            var isReference = !container.GetType().IsValueType;

            if (isReference && !_ancestors.Add(container))
            {
                _builder.Append("<cycle>");
                return;
            }

            _depth++;

            try
            {
                expand(container);
            }
            finally
            {
                _depth--;

                if (isReference)
                {
                    _ancestors.Remove(container);
                }
            }
        }

        private void AppendFormatted(object value, ReportFormatters.Registration registration)
        {
            var context = new ReportFormatContext(
                part => Capture(() => Append(part)),
                replacement => Capture(() => AppendInPlaceOf(value, replacement, registration.Previous)));

            var text = registration.Format(value, context)
                ?? throw new InvalidOperationException("The formatter returned null.");

            _builder.Append(text);
        }

        private string Capture(Action append)
        {
            var start = _builder.Length;
            append();
            var text = _builder.ToString(start, _builder.Length - start);
            _builder.Length = start;
            return text;
        }

        // FormatDefault prints the replacement at the same depth as the original.
        private void AppendInPlaceOf(object value, object? replacement, ReportFormatters formatters)
        {
            var wasAncestor = ReferenceEquals(value, replacement) && _ancestors.Remove(value);
            _depth--;

            try
            {
                Append(replacement, formatters);
            }
            finally
            {
                _depth++;

                if (wasAncestor)
                {
                    _ancestors.Add(value);
                }
            }
        }

        private void AppendCommands(ICommandSequence sequence)
        {
            if (sequence.Commands.Count == 0)
            {
                _builder.Append("[]");
                return;
            }

            for (var i = 0; i < sequence.Commands.Count; i++)
            {
                if (i > 0)
                {
                    _builder.AppendLine();
                }

                Append(sequence.Commands[i]);
            }
        }

        private void AppendTuple(ITuple tuple)
        {
            _builder.Append('(');

            for (var i = 0; i < tuple.Length; i++)
            {
                if (i > 0)
                {
                    _builder.Append(", ");
                }

                Append(tuple[i]);
            }

            _builder.Append(')');
        }

        private void AppendPair((object? Key, object? Value) pair)
        {
            Append(pair.Key);
            _builder.Append(": ");
            Append(pair.Value);
        }

        private void AppendMembers(object instance)
        {
            _builder.Append(instance.GetType().Name).Append(" {");
            var index = 0;

            foreach (var (name, read) in PrintedMembers(instance))
            {
                _builder.Append(index++ == 0 ? " " : ", ").Append(name).Append(" = ");

                object? value;

                try
                {
                    value = read();
                }
                catch (Exception exception)
                {
                    AppendThrew(subject: null, exception);
                    continue;
                }

                Append(value);
            }

            _builder.Append(" }");
        }

        private void AppendCollection(IEnumerable items)
        {
            _builder.Append('[');
            var count = 0;

            foreach (var item in items)
            {
                if (count == _options.MaxItems)
                {
                    _builder.Append(", …");

                    if (KnownCount(items) is { } total && total > count)
                    {
                        _builder.Append(' ').Append(total - count).Append(" more");
                    }

                    break;
                }

                if (count > 0)
                {
                    _builder.Append(", ");
                }

                Append(item);
                count++;
            }

            _builder.Append(']');
        }

        private void AppendQuoted(string text, char quote)
        {
            _builder.Append(quote);

            foreach (var character in text)
            {
                switch (character)
                {
                    case '\\': _builder.Append(@"\\"); break;
                    case '\n': _builder.Append(@"\n"); break;
                    case '\r': _builder.Append(@"\r"); break;
                    case '\t': _builder.Append(@"\t"); break;
                    case '\0': _builder.Append(@"\0"); break;
                    case var c when c == quote: _builder.Append('\\').Append(c); break;
                    case var c when char.IsControl(c) || char.IsSurrogate(c):
                        _builder.Append(@"\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                        break;
                    default: _builder.Append(character); break;
                }
            }

            _builder.Append(quote);
        }

        private void AppendThrew(string? subject, Exception exception)
        {
            var cause = exception is TargetInvocationException { InnerException: { } inner } ? inner : exception;

            _builder.Append('<');

            if (subject is not null)
            {
                _builder.Append(subject).Append(' ');
            }

            _builder.Append("threw ").Append(cause.GetType().Name).Append(": ").Append(SafeMessage(cause)).Append('>');
        }
    }

    internal static string SafeMessage(Exception exception)
    {
        try
        {
            return exception.Message;
        }
        catch (Exception)
        {
            return "<Message threw>";
        }
    }

    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2075:MembersOnUnannotatedType",
        Justification = "If trimming removes the collection interface or its Count property, "
            + "the report still shows the ellipsis and omits only the 'N more' count.")]
    private static int? KnownCount(IEnumerable items)
    {
        if (items is Array array)
        {
            return array.Length;
        }

        var itemsType = items.GetType();

        if (itemsType.Namespace is not ("System.Collections.Generic"
            or "System.Collections.Concurrent"
            or "System.Collections.Frozen"
            or "System.Collections.Immutable"))
        {
            return null;
        }

        if (items is ICollection collection)
        {
            return collection.Count;
        }

        foreach (var type in itemsType.GetInterfaces())
        {
            if (type.IsGenericType
                && (type.GetGenericTypeDefinition() == typeof(IReadOnlyCollection<>)
                    || type.GetGenericTypeDefinition() == typeof(ICollection<>)))
            {
                return (int?)type.GetProperty(nameof(ICollection.Count))?.GetValue(items);
            }
        }

        return null;
    }

    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2075:MembersOnUnannotatedType",
        Justification = "ToArray is looked up on a live instance's own type, and a trimmed-away "
            + "lookup yields null, which falls back to the value's ToString.")]
    private static Array? AsArray(object value)
    {
        var type = value.GetType();

        if (!type.IsGenericType)
        {
            return null;
        }

        var definition = type.GetGenericTypeDefinition();

        if (definition != typeof(Memory<>) && definition != typeof(ReadOnlyMemory<>))
        {
            return null;
        }

        return (Array?)type.GetMethod(nameof(Memory<byte>.ToArray), Type.EmptyTypes)?.Invoke(value, null);
    }

    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2075:MembersOnUnannotatedType",
        Justification = "Key and Value are looked up on a live instance's own type, and a "
            + "trimmed-away lookup yields null, which falls back to the value's ToString.")]
    private static (object? Key, object? Value)? AsKeyValuePair(object value)
    {
        var type = value.GetType();

        if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(KeyValuePair<,>))
        {
            return null;
        }

        var key = type.GetProperty(nameof(KeyValuePair<,>.Key));
        var pairValue = type.GetProperty(nameof(KeyValuePair<,>.Value));

        if (key is null || pairValue is null)
        {
            return null;
        }

        return (key.GetValue(value), pairValue.GetValue(value));
    }

    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2070:UnrecognizedReflectionPattern",
        Justification = "A ToString override is not trimmed while its type is reachable, and a "
            + "missing member only disables member expansion.")]
    private static bool ShouldPrintMembers(Type type)
    {
        var toString = type.GetMethod(nameof(ToString), BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);
        return toString?.DeclaringType == typeof(object)
            || toString?.DeclaringType == typeof(ValueType)
            || (toString?.DeclaringType == type && toString.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false));
    }

    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2075:MembersOnUnannotatedType",
        Justification = "Best-effort report formatting: a member removed by trimming is merely "
            + "omitted from the report.")]
    private static IEnumerable<(string Name, Func<object?> Read)> PrintedMembers(object instance)
    {
        const BindingFlags PublicInstance = BindingFlags.Public | BindingFlags.Instance;
        var type = instance.GetType();

        var properties = type.GetProperties(PublicInstance)
            .Where(static property => property.GetMethod is { IsPublic: true } && property.GetIndexParameters().Length == 0)
            .Select(property => (Depth: InheritanceDepth(property.DeclaringType), property.Name, Read: new Func<object?>(() => property.GetValue(instance))));

        var fields = type.GetFields(PublicInstance)
            .Select(field => (Depth: InheritanceDepth(field.DeclaringType), field.Name, Read: new Func<object?>(() => field.GetValue(instance))));

        return properties.Concat(fields)
            .OrderBy(static member => member.Depth)
            .Select(static member => (member.Name, member.Read));
    }

    private static int InheritanceDepth(Type? type)
    {
        var depth = 0;

        for (var current = type; current is not null; current = current.BaseType)
        {
            depth++;
        }

        return depth;
    }
}
