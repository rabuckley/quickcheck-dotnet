using System.Globalization;
using System.Reflection;

namespace QuickCheck.Xunit;

internal static class ExplicitExamples
{
    public static bool AreDefined(MethodInfo method) =>
        method.IsDefined(typeof(ExampleAttribute), inherit: true)
        || method.IsDefined(typeof(MemberExampleAttribute), inherit: true);

    public static PropertyArguments[] Read(MethodInfo method, ParameterInfo[] parameters, string[] names)
    {
        var examples = method.GetCustomAttributes<ExampleAttribute>()
            .Select(attribute => Bind(attribute.Values, parameters, names, "[Example]"))
            .ToList();

        examples.Sort(static (left, right) => StringComparer.Ordinal.Compare(left.ToString(), right.ToString()));

        var sources = Declarations(method)
            .SelectMany(declaration => declaration.GetCustomAttributes<MemberExampleAttribute>(inherit: false),
                (declaration, attribute) => (Type: attribute.Source ?? declaration.DeclaringType!, attribute.MemberName))
            .OrderBy(static source => source.Type.FullName, StringComparer.Ordinal)
            .ThenBy(static source => source.MemberName, StringComparer.Ordinal)
            .ThenBy(static source => source.Type.Assembly.FullName, StringComparer.Ordinal);

        foreach (var (type, name) in sources)
        {
            var member = Resolve(type, name);
            var source = $"'{StaticMember.Name(member)}'";
            var row = 1;

            try
            {
                var rows = (IEnumerable<object?[]>)StaticMember.Read(member);

                foreach (var values in rows)
                {
                    if (values is null)
                    {
                        throw new PropertyDefinitionException($"{source} row {row} is null.");
                    }

                    examples.Add(Bind(values, parameters, names, $"{source} row {row}"));
                    row++;
                }
            }
            catch (PropertyDefinitionException exception)
            {
                throw new PropertyDefinitionException($"[MemberExample] {exception.Message}", exception);
            }
            catch (Exception exception)
            {
                throw new PropertyDefinitionException(
                    $"[MemberExample] {source} threw {exception.GetType().Name} reading row {row}: {exception.Message}", exception);
            }
        }

        return examples.ToArray();
    }

    private static IEnumerable<MethodInfo> Declarations(MethodInfo method)
    {
        yield return method;

        var root = method.GetBaseDefinition();
        if (root.DeclaringType == method.DeclaringType)
        {
            yield break;
        }

        const BindingFlags flags = BindingFlags.DeclaredOnly | BindingFlags.Instance
            | BindingFlags.Public | BindingFlags.NonPublic;
        for (var type = method.DeclaringType!.BaseType; type is not null && type != root.DeclaringType; type = type.BaseType)
        {
            var declaration = type.GetMethods(flags)
                .FirstOrDefault(candidate => candidate.GetBaseDefinition().HasSameMetadataDefinitionAs(root));
            if (declaration is not null)
            {
                yield return declaration;
            }
        }

        yield return root;
    }

    private static MemberInfo Resolve(Type type, string name)
    {
        var members = StaticMember.VisibleMembers(type, BindingFlags.Public | BindingFlags.NonPublic)
            .Where(member => member.Name == name && member is not PropertyInfo { GetMethod: null })
            .ToList();

        var source = $"[MemberExample] '{GeneratorResolver.TypeName(type)}.{name}'";
        return members switch
        {
            [] => throw new PropertyDefinitionException(
                $"{source} must name a readable static property, field or parameterless method."),
            [var member] when typeof(IEnumerable<object?[]>).IsAssignableFrom(StaticMember.ValueType(member)) => member,
            [var member] => throw new PropertyDefinitionException(
                $"{source} must return IEnumerable<object?[]>, but returns {GeneratorResolver.TypeName(StaticMember.ValueType(member))}."),
            _ => throw new PropertyDefinitionException($"{source} is ambiguous.")
        };
    }

    private static PropertyArguments Bind(
        IReadOnlyList<object?> values, ParameterInfo[] parameters, string[] names, string source)
    {
        if (values.Count != parameters.Length)
        {
            throw new PropertyDefinitionException(
                $"{source} has {values.Count} value{Plural(values.Count)} but the method has "
                + $"{parameters.Length} parameter{Plural(parameters.Length)}.");
        }

        var arguments = new object?[parameters.Length];
        for (var argument = 0; argument < parameters.Length; argument++)
        {
            arguments[argument] = Coerce(values[argument], parameters[argument], source);
        }

        return new PropertyArguments(names, arguments);
    }

    private static object? Coerce(object? value, ParameterInfo parameter, string source)
    {
        var type = parameter.ParameterType;
        var target = Nullable.GetUnderlyingType(type) ?? type;

        string Describe() => $"{source} parameter '{parameter.Name}' ({GeneratorResolver.TypeName(type)})";

        if (value is null)
        {
            return target != type || !type.IsValueType
                ? null
                : throw new PropertyDefinitionException(
                    $"{Describe()}: cannot use null; {GeneratorResolver.TypeName(type)} cannot hold it.");
        }

        if (target.IsInstanceOfType(value))
        {
            return value;
        }

        try
        {
            return target.IsEnum
                ? Enum.ToObject(
                    target,
                    Convert.ChangeType(value, target.GetEnumUnderlyingType(), CultureInfo.InvariantCulture))
                : Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
        }
        catch (Exception exception) when (exception is InvalidCastException or OverflowException or FormatException)
        {
            throw new PropertyDefinitionException(
                $"{Describe()}: cannot use {ValueFormatter.Format(value)}. {exception.Message}");
        }
    }

    private static string Plural(int count) => count == 1 ? string.Empty : "s";
}
