using System.Reflection;
using System.Runtime.CompilerServices;

namespace QuickCheck.Xunit;

/// <summary>
/// A parameter's nullable annotations after substituting its declaring type's arguments.
/// For example, the constructor of Box&lt;string&gt; and Box&lt;string?&gt; is the same at
/// runtime. Only the enclosing parameter tells us which annotation to use for T.
/// </summary>
internal sealed record ParameterNullability(
    bool IsNullable,
    ParameterNullability? ElementType,
    ParameterNullability[] GenericTypeArguments)
{
    public static ParameterNullability Create(
        NullabilityInfoContext context, ParameterInfo parameter, ParameterNullability? declaringType)
    {
        if (declaringType is { GenericTypeArguments.Length: > 0 })
        {
            // Derivation requires exactly one public constructor. Its open signature
            // identifies the type parameter even when two arguments have the same type.
            var definition = parameter.Member.DeclaringType!.GetGenericTypeDefinition();
            parameter = definition.GetConstructors().Single().GetParameters()[parameter.Position];
        }

        var info = context.Create(parameter);
        var flags = info.Type.ContainsGenericParameters ? NullableFlags(parameter) : [];
        var index = 0;
        return Bind(info);

        ParameterNullability Bind(NullabilityInfo node)
        {
            // The compiler emits flags in preorder, skipping non-generic value
            // types and the Nullable<> wrapper around a value type.
            var type = Nullable.GetUnderlyingType(node.Type) ?? node.Type;
            // A context flag covers the entire signature.
            var flag = flags.Length == 1 ? flags[0] : flags.ElementAtOrDefault(index);
            if (!type.IsValueType || type.IsGenericType)
            {
                index++;
            }

            if (type.IsGenericParameter && declaringType is not null)
            {
                var argument = declaringType.GenericTypeArguments[type.GenericParameterPosition];
                return flag == 2 ? argument with { IsNullable = true } : argument;
            }

            return new ParameterNullability(
                node.ReadState == NullabilityState.Nullable,
                node.ElementType is { } element ? Bind(element) : null,
                node.GenericTypeArguments.Select(Bind).ToArray());
        }
    }

    // NullabilityInfo reports both T and T? as Nullable for an unconstrained T.
    // Only an explicit T? (flag 2) adds nulls on top of the supplied argument.
    private static byte[] NullableFlags(ParameterInfo parameter)
    {
        if (parameter.GetCustomAttribute<NullableAttribute>() is { } attribute)
        {
            return attribute.NullableFlags;
        }

        for (MemberInfo? member = parameter.Member; member is not null; member = member.DeclaringType)
        {
            if (member.GetCustomAttribute<NullableContextAttribute>() is { } context)
            {
                return [context.Flag];
            }
        }

        return [];
    }
}
