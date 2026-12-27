using System.Diagnostics;
using System.Reflection;

namespace QuickCheck.Xunit;

internal static class StaticMember
{
    public static IEnumerable<MemberInfo> VisibleMembers(Type source, BindingFlags visibility)
    {
        var members = source.GetMembers(visibility | BindingFlags.Static | BindingFlags.FlattenHierarchy);

        return members.Where(member => IsReadable(member) && !members.Any(other => Hides(other, member)));
    }

    private static bool Hides(MemberInfo other, MemberInfo readable) =>
        other.Name == readable.Name
        && other.DeclaringType!.IsSubclassOf(readable.DeclaringType!)
        // A method with another signature overloads an inherited method instead of hiding it.
        && (other is not MethodInfo || readable is not MethodInfo || IsReadable(other));

    private static bool IsReadable(MemberInfo member) => member switch
    {
        PropertyInfo property => property.GetIndexParameters().Length == 0,
        FieldInfo => true,
        MethodInfo method => method.GetParameters().Length == 0 && !method.IsGenericMethodDefinition
                             && !method.IsSpecialName,
        _ => false
    };

    public static Type ValueType(MemberInfo member) => member switch
    {
        PropertyInfo property => property.PropertyType,
        FieldInfo field => field.FieldType,
        MethodInfo method => method.ReturnType,
        _ => throw new UnreachableException()
    };

    public static object Read(MemberInfo member)
    {
        object? value;

        try
        {
            value = member switch
            {
                PropertyInfo property => property.GetValue(null),
                FieldInfo field => field.GetValue(null),
                MethodInfo method => method.Invoke(null, null),
                _ => throw new UnreachableException()
            };
        }
        catch (Exception exception) when (exception is TargetInvocationException or TypeInitializationException)
        {
            var cause = Unwrap(exception);

            throw new PropertyDefinitionException(
                $"'{Name(member)}' threw {cause.GetType().Name}: {cause.Message}", cause);
        }

        return value ?? throw new PropertyDefinitionException($"'{Name(member)}' returned null.");
    }

    public static string Name(MemberInfo member) =>
        $"{GeneratorResolver.TypeName(member.DeclaringType!)}.{member.Name}";

    private static Exception Unwrap(Exception exception) =>
        exception is TargetInvocationException or TypeInitializationException && exception.InnerException is { } inner
            ? Unwrap(inner)
            : exception;
}
