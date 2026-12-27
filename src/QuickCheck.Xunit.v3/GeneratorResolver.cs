using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace QuickCheck.Xunit;

internal sealed class GeneratorResolver
{
    internal const int MaxRecursionDepth = 4;

    private const BindingFlags MembersByName = BindingFlags.Public | BindingFlags.NonPublic;

    private const BindingFlags MembersByType = BindingFlags.Public;

    private static readonly HashSet<Type> ListTypes =
    [
        typeof(List<>), typeof(IList<>), typeof(ICollection<>), typeof(IEnumerable<>),
        typeof(IReadOnlyList<>), typeof(IReadOnlyCollection<>)
    ];

    private static readonly HashSet<Type> SetTypes =
    [
        typeof(HashSet<>), typeof(ISet<>), typeof(IReadOnlySet<>)
    ];

    private static readonly HashSet<Type> DictionaryTypes =
    [
        typeof(Dictionary<,>), typeof(IDictionary<,>), typeof(IReadOnlyDictionary<,>)
    ];

    private readonly Type? _registry;
    private readonly Type _testClass;
    private readonly OrderedDictionary<Type, ParameterInfo[]> _derived = [];
    private readonly List<Type> _ancestors = [];

    private GeneratorResolver(Type? registry, Type testClass)
    {
        _registry = registry;
        _testClass = testClass;
    }

    public static (Generator<object?>[] Generators, IEnumerable<string> Notes) ForParameters(
        ParameterInfo[] parameters, Type? registry, Type testClass)
    {
        var resolver = new GeneratorResolver(registry, testClass);
        var generators = Array.ConvertAll(parameters, resolver.ForParameter);

        // Keep notes lazy so discovery skips the extra reflection.
        var notes = resolver._derived
            .Select(static pair => UnmatchedMembersNote(pair.Key, pair.Value))
            .OfType<string>();
        return (generators, notes);
    }

    private Generator<object?> ForParameter(ParameterInfo parameter)
    {
        var type = parameter.ParameterType;

        if (type.IsByRef)
        {
            throw new PropertyDefinitionException(
                $"parameter '{parameter.Name}' is passed by reference (ref, in, or out), which is not supported.");
        }

        try
        {
            return GeneratorReflection.Box(type, ForParameterCore(parameter));
        }
        catch (PropertyDefinitionException exception)
        {
            throw new PropertyDefinitionException(
                $"Parameter '{parameter.Name}' ({TypeName(type)}): {exception.Message}", exception);
        }
    }

    private object ForParameterCore(ParameterInfo parameter, ParameterNullability? declaringType = null) =>
        parameter.GetCustomAttribute<GeneratorAttribute>() is { } named
            ? Named(named, parameter.ParameterType)
            : ResolveTyped(parameter.ParameterType, ParameterNullability.Create(parameter, declaringType));

    private object Named(GeneratorAttribute attribute, Type type)
    {
        Type[] sources = attribute.Source is { } source
            ? [source]
            : _registry is { } registry && registry != _testClass ? [_testClass, registry] : [_testClass];

        var matches = sources
            .SelectMany(static s => StaticMember.VisibleMembers(s, MembersByName))
            .Where(member => member.Name == attribute.MemberName && IsGeneratorType(StaticMember.ValueType(member)))
            .ToList();

        var sourceNames = string.Join(" or ", sources.Select(TypeName));

        return matches switch
        {
            [] => throw new PropertyDefinitionException(
                $"no static generator member named '{attribute.MemberName}' was found on {sourceNames}."),
            [var member] => CheckedMemberGenerator(member, type),
            _ => throw new PropertyDefinitionException(
                $"the generator name '{attribute.MemberName}' is ambiguous: it matches members on {sourceNames}.")
        };
    }

    private object CheckedMemberGenerator(MemberInfo member, Type type)
    {
        var expected = GeneratorReflection.GeneratorTypeFor(type);
        var actual = StaticMember.ValueType(member);

        if (!expected.IsAssignableFrom(actual))
        {
            throw new PropertyDefinitionException(
                $"'{StaticMember.Name(member)}' is a {TypeName(actual)}, not a {TypeName(expected)}.");
        }

        return StaticMember.Read(member);
    }

    private object ResolveTyped(Type type, ParameterNullability? nullability)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            if (Registered(type) is { } registered)
            {
                return registered;
            }

            return Depth(underlying) >= MaxRecursionDepth
                ? GeneratorReflection.NullStruct(underlying)
                : GeneratorReflection.Nullable(underlying, ResolveNonNull(underlying, nullability));
        }

        if (!type.IsValueType && nullability?.IsNullable == true)
        {
            return Depth(type) >= MaxRecursionDepth
                ? GeneratorReflection.NullClass(type)
                : GeneratorReflection.OrNull(type, ResolveNonNull(type, nullability));
        }

        return ResolveNonNull(type, nullability);
    }

    private object ResolveNonNull(Type type, ParameterNullability? nullability)
    {
        if (Registered(type) is { } registered)
        {
            return registered;
        }

        if (Arbitrary(type) is { } arbitrary)
        {
            return arbitrary;
        }

        if (BuiltIn(type) is { } builtIn)
        {
            return builtIn;
        }

        if (type.IsArray && type.GetArrayRank() == 1)
        {
            var item = type.GetElementType()!;

            return Depth(item) >= MaxRecursionDepth
                ? GeneratorReflection.EmptyArray(item)
                : GeneratorReflection.Array(item, ResolveTyped(item, nullability?.ElementType));
        }

        if (type.IsGenericType && ListTypes.Contains(type.GetGenericTypeDefinition()))
        {
            var item = type.GetGenericArguments()[0];

            return Depth(item) >= MaxRecursionDepth
                ? GeneratorReflection.EmptyList(item, type)
                : GeneratorReflection.List(item, type, ResolveTyped(item, nullability?.GenericTypeArguments.FirstOrDefault()));
        }

        if (type.IsGenericType && SetTypes.Contains(type.GetGenericTypeDefinition()))
        {
            var item = type.GetGenericArguments()[0];

            return Depth(item) >= MaxRecursionDepth
                ? GeneratorReflection.EmptySet(item, type)
                : GeneratorReflection.Set(item, type, ResolveTyped(item, nullability?.GenericTypeArguments.FirstOrDefault()));
        }

        if (type.IsGenericType && DictionaryTypes.Contains(type.GetGenericTypeDefinition()))
        {
            var arguments = type.GetGenericArguments();
            var (key, value) = (arguments[0], arguments[1]);
            var info = nullability?.GenericTypeArguments is { Length: 2 } pair ? pair : null;

            // Check T because _ancestors never contains Nullable<T> and dictionaries reject null keys.
            return Depth(Nullable.GetUnderlyingType(key) ?? key) >= MaxRecursionDepth || Depth(value) >= MaxRecursionDepth
                ? GeneratorReflection.EmptyDictionary(key, value, type)
                : GeneratorReflection.Dictionary(key, value, type, ResolveTyped(key, info?[0]), ResolveTyped(value, info?[1]));
        }

        return Construct(type, nullability);
    }

    private object? Registered(Type type)
    {
        if (_registry is null)
        {
            return null;
        }

        var expected = GeneratorReflection.GeneratorTypeFor(type);
        var matches = StaticMember.VisibleMembers(_registry, MembersByType)
            .Where(member => expected.IsAssignableFrom(StaticMember.ValueType(member)))
            .ToList();

        return matches switch
        {
            [] => null,
            [var member] => StaticMember.Read(member),
            _ => throw new PropertyDefinitionException(
                $"{TypeName(_registry)} has more than one {TypeName(expected)} member "
                + $"({string.Join(", ", matches.Select(static m => m.Name))}); name one with [Generator].")
        };
    }

    private static object? Arbitrary(Type type)
    {
        var declaresArbitrary = type.GetInterfaces().Any(candidate =>
            candidate.IsGenericType
            && candidate.GetGenericTypeDefinition() == typeof(IArbitrary<>)
            && candidate.GetGenericArguments()[0] == type);

        return declaresArbitrary ? GeneratorReflection.Arbitrary(type) : null;
    }

    private static object? BuiltIn(Type type)
    {
        if (type == typeof(bool))
        {
            return Generate.Boolean();
        }

        if (type == typeof(char))
        {
            return Generate.Char();
        }

        if (type == typeof(Rune))
        {
            return Generate.Rune();
        }

        if (type == typeof(string))
        {
            return Generate.String();
        }

        if (type.IsEnum)
        {
            return GeneratorReflection.Enum(type);
        }

        if (type == typeof(DateTime))
        {
            return Generate.DateTime();
        }

        if (type == typeof(DateTimeOffset))
        {
            return Generate.DateTimeOffset();
        }

        if (type == typeof(DateOnly))
        {
            return Generate.DateOnly();
        }

        if (type == typeof(TimeOnly))
        {
            return Generate.TimeOnly();
        }

        if (type == typeof(TimeSpan))
        {
            return Generate.TimeSpan();
        }

        if (type == typeof(Guid))
        {
            return Generate.Guid();
        }

        if (type == typeof(sbyte) || type == typeof(byte) || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
            || type == typeof(nint) || type == typeof(nuint))
        {
            return GeneratorReflection.Integer(type);
        }

        if (type == typeof(double) || type == typeof(float) || type == typeof(Half) || type == typeof(NFloat))
        {
            return GeneratorReflection.FloatingPoint(type);
        }

#if NET11_0_OR_GREATER
        if (type == typeof(BFloat16) || type == typeof(Decimal32) || type == typeof(Decimal64) || type == typeof(Decimal128))
        {
            return GeneratorReflection.FloatingPoint(type);
        }
#endif

        if (type == typeof(decimal))
        {
            return Generate.Decimal();
        }

        return null;
    }

    private object Construct(Type type, ParameterNullability? nullability)
    {
        if (type.IsAbstract || type.IsPointer || type.IsByRef || type.IsByRefLike || type.ContainsGenericParameters
            || typeof(Delegate).IsAssignableFrom(type) || type == typeof(object))
        {
            throw new PropertyDefinitionException($"no generator can be derived for {TypeName(type)}.");
        }

        var isFrameworkType = type.Namespace is "System" || type.Namespace?.StartsWith("System.", StringComparison.Ordinal) == true;

        if (isFrameworkType && !typeof(ITuple).IsAssignableFrom(type)
            && !(type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>)))
        {
            throw new PropertyDefinitionException(
                $"QuickCheck has no built-in generator for {TypeName(type)}; "
                + "supply one with [Generator] or a public static Generator<T> member on the Generators type.");
        }

        if (Depth(type) >= MaxRecursionDepth)
        {
            throw new PropertyDefinitionException(
                $"{TypeName(type)} is recursive without a nullable or collection member to end the recursion.");
        }

        var constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);

        if (constructors.Length != 1)
        {
            throw new PropertyDefinitionException(constructors.Length == 0
                ? $"{TypeName(type)} has no public constructor to derive a generator from."
                : $"{TypeName(type)} has {constructors.Length} public constructors; a derived generator needs exactly one.");
        }

        var constructor = constructors[0];
        var parameters = constructor.GetParameters();
        var required = RequiredMembers(type, constructor);

        if (parameters.Length == 0 && required.Length == 0)
        {
            ThrowIfWritable(type, constructor);
        }
        else
        {
            // Caching generators by type would ignore the remaining recursion depth.
            _derived.TryAdd(type, parameters);
        }

        _ancestors.Add(type);

        try
        {
            var arguments = parameters
                .Select(parameter => ForMember(
                    type, parameter.Name!, parameter.ParameterType, () => ForParameterCore(parameter, nullability)))
                .ToArray();

            var requiredValues = required
                .Select(member =>
                {
                    var memberType = StaticMember.ValueType(member);

                    return ForMember(
                        type, member.Name, memberType,
                        () => ResolveTyped(memberType, ParameterNullability.Create(member, nullability)));
                })
                .ToArray();

            return GeneratorReflection.Construct(type, constructor, arguments, required, requiredValues);
        }
        finally
        {
            _ancestors.RemoveAt(_ancestors.Count - 1);
        }
    }

    private static Generator<object?> ForMember(Type declaringType, string name, Type type, Func<object> resolve)
    {
        try
        {
            return GeneratorReflection.Box(type, resolve());
        }
        catch (PropertyDefinitionException exception)
        {
            throw new PropertyDefinitionException(
                $"in {TypeName(declaringType)}, member '{name}' ({TypeName(type)}): {exception.Message}");
        }
    }

    // Sort by name so reordering declarations preserves seeded examples.
    private static MemberInfo[] RequiredMembers(Type type, ConstructorInfo constructor) =>
        constructor.IsDefined(typeof(SetsRequiredMembersAttribute))
            ? []
            : [.. type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(IsRequired)
                .OrderBy(static member => member.Name, StringComparer.Ordinal)];

    private static bool IsRequired(MemberInfo member) =>
        member is PropertyInfo or FieldInfo && member.IsDefined(typeof(RequiredMemberAttribute), inherit: false);

    private static IEnumerable<MemberInfo> WritableMembers(Type type) =>
        type.GetMembers(BindingFlags.Public | BindingFlags.Instance)
            .Where(static member => member switch
            {
                PropertyInfo property => property.SetMethod is { IsPublic: true } && property.GetIndexParameters().Length == 0,
                FieldInfo field => !field.IsInitOnly,
                _ => false
            })
            .OrderBy(static member => member.Name, StringComparer.Ordinal);

    private static string? UnmatchedMembersNote(Type type, ParameterInfo[] parameters)
    {
        var unmatched = WritableMembers(type)
            .Where(static member => !IsRequired(member))
            .Select(static member => member.Name)
            .Where(name => !parameters.Any(parameter => string.Equals(parameter.Name, name, StringComparison.OrdinalIgnoreCase)))
            .Distinct()
            .ToArray();

        if (unmatched.Length == 0)
        {
            return null;
        }

        var name = TypeName(type);
        var members = string.Join(", ", unmatched.Select(member => $"{name}.{member}"));
        return $"QuickCheck leaves {members} as constructed.";
    }

    private static void ThrowIfWritable(Type type, ConstructorInfo constructor)
    {
        var writable = WritableMembers(type).Select(static member => member.Name).Distinct().ToArray();

        if (writable.Length == 0)
        {
            return;
        }

        var name = TypeName(type);
        var fix = constructor.IsDefined(typeof(SetsRequiredMembersAttribute))
            ? "Accept the values to generate in the constructor"
            : "Mark the members to generate as required, accept them in the constructor";

        throw new PropertyDefinitionException(
            $"QuickCheck would generate no values for {name}. Its constructor has no parameters, and QuickCheck "
            + $"does not set {string.Join(", ", writable)}. {fix}, or supply a generator with [Generator] or a "
            + $"public static Generator<{name}> member on the Generators type.");
    }

    private int Depth(Type type) => _ancestors.Count(ancestor =>
        ancestor == type
        || (type.IsGenericType && ancestor.IsGenericType
            && ancestor.GetGenericTypeDefinition() == type.GetGenericTypeDefinition()
            && !ContainsType(ancestor, type)));

    private static bool ContainsType(Type outer, Type target) =>
        outer == target
        || (outer.IsArray && ContainsType(outer.GetElementType()!, target))
        || outer.GetGenericArguments().Any(argument => ContainsType(argument, target));

    private static bool IsGeneratorType(Type type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(Generator<>))
            {
                return true;
            }
        }

        return false;
    }

    internal static string TypeName(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return TypeName(underlying) + "?";
        }

        if (type.IsArray)
        {
            return TypeName(type.GetElementType()!) + "[]";
        }

        if (!type.IsGenericType)
        {
            return type.Name;
        }

        var arguments = type.GetGenericArguments();
        var outerCount = type.DeclaringType?.GetGenericArguments().Length ?? 0;
        var outer = outerCount > 0 ? TypeName(type.DeclaringType!.MakeGenericType(arguments[..outerCount])) + "." : "";
        var own = arguments[outerCount..];

        return own.Length == 0
            ? outer + type.Name
            : $"{outer}{type.Name[..type.Name.IndexOf('`')]}<{string.Join(", ", own.Select(TypeName))}>";
    }
}
