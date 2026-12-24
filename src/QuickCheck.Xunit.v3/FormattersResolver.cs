using System.Reflection;

namespace QuickCheck.Xunit;

internal static class FormattersResolver
{
    public static ReportFormatters Resolve(Type source)
    {
        var matches = StaticMember.Readable(source, BindingFlags.Public)
            .Where(static member => StaticMember.ValueType(member) == typeof(ReportFormatters))
            .ToList();

        // Combining several would let reflection, which does not order members, decide which
        // formatter wins.
        return matches switch
        {
            [var member] => (ReportFormatters)StaticMember.Read(member),
            [] => throw new PropertyDefinitionException(
                $"the Formatters type {GeneratorResolver.TypeName(source)} has no public static "
                + $"{nameof(ReportFormatters)} property, field or parameterless method."),
            _ => throw new PropertyDefinitionException(
                $"the Formatters type {GeneratorResolver.TypeName(source)} has more than one public static "
                + $"{nameof(ReportFormatters)} member ({string.Join(", ", matches.Select(static m => m.Name))}); it must have one.")
        };
    }
}
