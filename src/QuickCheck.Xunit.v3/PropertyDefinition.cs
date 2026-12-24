namespace QuickCheck.Xunit;

/// <summary>
/// xUnit can serialize a test case to run it in another process, so this must hold only what can be
/// serialized. The <see cref="ReportOptions.Formatters"/> in <paramref name="Options"/> are always
/// empty, and <paramref name="Formatters"/> is the type that supplies them.
/// </summary>
internal sealed record PropertyDefinition(CheckOptions Options, Type? Generators = null, Type? Formatters = null);
