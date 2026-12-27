using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace QuickCheck.Running;

internal sealed record InputPath(string Name, int? Index, FieldInfo? Field, Type Type)
{
    private const int PathLimit = 16;

    public bool IsLength { get; } = HasLength(Type);
    public Type ObservedType => IsLength ? typeof(int) : Type;

    public static (InputPath[] Paths, int TotalCount) Discover(Type type, IReadOnlyList<ParameterInfo>? parameters)
    {
        var arguments = new List<List<InputPath>>();
        var total = 0;
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (parameters is not null)
        {
            for (var i = 0; i < parameters.Count; i++)
            {
                var parameter = parameters[i];
                arguments.Add(Paths(parameter.ParameterType, parameter.Name ?? $"arg{i}", i, ref total));
            }
        }
        else if (IsTuple(type))
        {
            while (true)
            {
                var types = type.GetGenericArguments();
                foreach (var item in types.Take(7))
                {
                    arguments.Add(Paths(item, $"Item{arguments.Count + 1}", arguments.Count, ref total));
                }

                if (types.Length < 8)
                {
                    break;
                }

                if (!type.IsValueType || !IsTuple(types[7]))
                {
                    total++;
                    break;
                }

                type = types[7];
            }
        }
        else
        {
            arguments.Add(Paths(type, type.Name.Split('`')[0], index: null, ref total));
        }

        var selected = arguments.SelectMany(paths => paths.Select((path, rank) => (path, rank)))
            .OrderBy(item => item.rank)
            .Take(PathLimit)
            .Select(item => item.path)
            .ToArray();
        return (selected, total);
    }

    public static bool IsTuple(Type type) =>
        type.Assembly == typeof(ValueTuple).Assembly && type.IsGenericType && typeof(ITuple).IsAssignableFrom(type);

    [UnconditionalSuppressMessage(
        "Trimming", "IL2070",
        Justification = "Only members with available metadata are observed. Missing members do not affect the check.")]
    private static List<InputPath> Paths(Type type, string name, int? index, ref int total)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (CanObserve(type))
        {
            total++;
            return [new InputPath(name, index, null, type)];
        }

        var members = type.GetMembers(BindingFlags.Instance | BindingFlags.Public)
            .Where(member => member is FieldInfo or PropertyInfo)
            .GroupBy(member => member.Name)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToArray();
        total += Math.Max(1, members.Length);
        var paths = new List<InputPath>();
        foreach (var group in members)
        {
            var field = group.Count() == 1 ? Storage(group.First()) : null;
            if (field is not null && CanObserve(field.FieldType))
            {
                paths.Add(new InputPath($"{name}.{group.Key}", index, field, field.FieldType));
            }
        }

        return paths;
    }

    [UnconditionalSuppressMessage(
        "Trimming", "IL2075",
        Justification = "If trimming removes the backing field, the property is counted as omitted.")]
    private static FieldInfo? Storage(MemberInfo member)
    {
        if (member is FieldInfo field)
        {
            return field;
        }

        var property = (PropertyInfo)member;
        if (property.GetMethod is not { IsPublic: true } getter
            || (getter.IsVirtual && !getter.IsFinal)
            || property.GetIndexParameters().Length != 0
            || !getter.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
        {
            return null;
        }

        var storage = property.DeclaringType!.GetField(
            $"<{property.Name}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        return storage?.FieldType == property.PropertyType
            && storage.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false) ? storage : null;
    }

    private static bool CanObserve(Type type) => HasLength(type) || DistributionBuilder.Supports(type);

    private static bool HasLength(Type type) =>
        type == typeof(string) || type.IsArray || type == typeof(Array) || IsList(type)
        || (type.IsInterface && typeof(IEnumerable).IsAssignableFrom(type));

    public static bool IsList(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);
}
