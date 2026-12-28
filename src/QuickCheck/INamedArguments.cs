using System.Reflection;

namespace QuickCheck;

internal interface INamedArguments
{
    IReadOnlyList<ParameterInfo> Parameters { get; }

    object?[] Values { get; }
}
