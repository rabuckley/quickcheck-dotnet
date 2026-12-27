using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace QuickCheck.Xunit;

// Box<string> and Box<string?> are the same type at runtime, so whether T accepts null has to come
// from the declaration that uses Box.
internal sealed record ParameterNullability(
    bool IsNullable,
    ParameterNullability? ElementType,
    ParameterNullability[] GenericTypeArguments)
{
    public static ParameterNullability Create(ParameterInfo parameter, ParameterNullability? reflectedType)
    {
        var method = (MethodBase)Definition(parameter.Member);
        var definition = method.GetParameters()[parameter.Position];
        var declared = Bind(
            definition.ParameterType, NullableFlags(definition, method), DeclaringType(parameter.Member, reflectedType));

        return WithInputContract(declared, definition);
    }

    public static ParameterNullability Create(MemberInfo member, ParameterNullability? reflectedType)
    {
        var definition = Definition(member);
        var declared = Bind(
            StaticMember.ValueType(definition),
            NullableFlags(definition, definition.DeclaringType),
            DeclaringType(member, reflectedType));

        return WithInputContract(
            declared,
            definition is PropertyInfo { SetMethod: { } setter } ? setter.GetParameters()[^1] : definition);
    }

    private static MemberInfo Definition(MemberInfo member) =>
        member.DeclaringType is { IsGenericType: true } type
            ? type.GetGenericTypeDefinition().GetMemberWithSameMetadataDefinitionAs(member)
            : member;

    // The compiler stores the annotations on a base type's arguments on the derived type. For
    // Derived<T> : Base<List<T?>>, only Derived's metadata says that the list items accept null.
    private static ParameterNullability DeclaringType(MemberInfo member, ParameterNullability? reflectedType)
    {
        var type = member.ReflectedType!;
        var nullability = reflectedType ?? Unannotated(type);

        while (type != member.DeclaringType)
        {
            var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
            nullability = Bind(definition.BaseType!, NullableFlags(definition, definition), nullability);
            type = type.BaseType!;
        }

        return nullability;
    }

    private static ParameterNullability Unannotated(Type type) =>
        new(
            IsNullable: false,
            type.IsArray ? Unannotated(type.GetElementType()!) : null,
            [.. type.GetGenericArguments().Select(Unannotated)]);

    private static ParameterNullability Bind(Type root, byte[] flags, ParameterNullability declaringType)
    {
        var index = 0;
        return Bind(root);

        ParameterNullability Bind(Type node)
        {
            // The compiler emits flags in preorder. It skips non-generic value types and Nullable<>,
            // but not type parameters constrained to struct. If all flags match, it emits only one.
            // https://github.com/dotnet/roslyn/blob/main/docs/features/nullable-metadata.md
            var type = Nullable.GetUnderlyingType(node) ?? node;
            var hasFlag = !type.IsValueType || type.IsGenericType || type.IsGenericParameter;
            var isNullable = hasFlag && (flags.Length == 1 ? flags[0] : flags.ElementAtOrDefault(index++)) == 2;

            if (type.IsGenericParameter)
            {
                var argument = declaringType.GenericTypeArguments[type.GenericParameterPosition];
                return isNullable ? argument with { IsNullable = true } : argument;
            }

            return new ParameterNullability(
                isNullable,
                type.IsArray ? Bind(type.GetElementType()!) : null,
                [.. type.GetGenericArguments().Select(Bind)]);
        }
    }

    // [NotNull] and [MaybeNull] are left out because they describe outputs, not accepted inputs.
    private static ParameterNullability WithInputContract(ParameterNullability declared, ICustomAttributeProvider input) =>
        input.IsDefined(typeof(DisallowNullAttribute), inherit: false) ? declared with { IsNullable = false }
        : input.IsDefined(typeof(AllowNullAttribute), inherit: false) ? declared with { IsNullable = true }
        : declared;

    private static byte[] NullableFlags(ICustomAttributeProvider annotated, MemberInfo? scope)
    {
        if (annotated.GetCustomAttributes(typeof(NullableAttribute), inherit: false) is [NullableAttribute attribute])
        {
            return attribute.NullableFlags;
        }

        for (var member = scope; member is not null; member = member.DeclaringType)
        {
            if (member.GetCustomAttribute<NullableContextAttribute>() is { } context)
            {
                return [context.Flag];
            }
        }

        return [];
    }
}
