namespace QuickCheck.Xunit;

/// <summary>
/// What a <see cref="PropertyAttribute"/> declares, in a form that can be serialized: a test case
/// may run in a different process from the one that discovered it. <see cref="PropertyMethod"/>
/// combines it with the method to give a property that can be checked.
/// </summary>
/// <param name="Options">The declared options.</param>
/// <param name="Generators">The <see cref="PropertyAttribute.Generators"/> type, if any.</param>
internal sealed record PropertyDefinition(CheckOptions Options, Type? Generators = null);
