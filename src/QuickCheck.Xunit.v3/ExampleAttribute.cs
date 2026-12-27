namespace QuickCheck.Xunit;

/// <summary>
/// Pins one argument list for a <see cref="PropertyAttribute"/> method,
/// even if its generators change. Each parameter still needs a generator.
/// Discovery rejects explicit examples with <see cref="PropertyAttribute.Replay"/>.
/// </summary>
/// <remarks>
/// <para>
/// QuickCheck runs explicit examples before saved failures and fresh examples.
/// They do not count towards <see cref="PropertyAttribute.RunCount"/>.
/// The test output shows how many examples <see cref="Property.Assume"/> discarded.
/// QuickCheck stops at the first failure and reports it without shrinking.
/// </para>
/// <para>
/// Supply one value per parameter. QuickCheck accepts assignable values and uses
/// <see cref="Convert.ChangeType(object?, Type, IFormatProvider?)"/> with the invariant
/// culture for conversions. Enum parameters accept their underlying integers.
/// Use <see cref="MemberExampleAttribute"/> for values such as <c>0.01m</c> or a
/// <see cref="Guid"/>. Discovery reports wrong argument counts and failed conversions.
/// </para>
/// <para>
/// QuickCheck sorts inline examples by their default report text in ordinal order,
/// regardless of attribute order or custom formatters. <see cref="Property{T}.Example"/>
/// preserves the order in which you add examples.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class ExampleAttribute : Attribute
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExampleAttribute"/> class.
    /// </summary>
    /// <param name="values">
    /// One value for each parameter of the property method, in order. A single
    /// <see langword="null"/> binds to the array rather than to its one element, so it is read as a
    /// one-value list holding <see langword="null"/>.
    /// </param>
    public ExampleAttribute(params object?[]? values) => Values = values ?? [null];

    /// <summary>
    /// Gets the values to call the property method with, one for each parameter.
    /// </summary>
    public IReadOnlyList<object?> Values { get; }
}
