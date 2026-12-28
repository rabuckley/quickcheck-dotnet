using System.Reflection;

namespace QuickCheck.Xunit;

internal sealed class PropertyArguments(ParameterInfo[] parameters, object?[] values) : INamedArguments
{
    public IReadOnlyList<ParameterInfo> Parameters => parameters;

    public object?[] Values { get; } = values;

    public override string ToString() => Format(ValueFormatter.Format);

    public string Format(Func<object?, string> formatValue) =>
        Format(parameters.Select(static parameter => parameter.Name!), Values, formatValue);

    public static string Format(IEnumerable<string> names, object?[] arguments, Func<object?, string> formatValue) =>
        arguments.Length == 0
            ? "(no arguments)"
            : string.Join(", ", names.Zip(arguments, (name, value) => $"{name} = {formatValue(value)}"));
}
