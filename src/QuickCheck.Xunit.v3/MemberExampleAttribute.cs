namespace QuickCheck.Xunit;

/// <summary>
/// Pins one example per row from a static property, field or parameterless method
/// that returns <c>IEnumerable&lt;object?[]&gt;</c>. The member may be private.
/// Supply a finite, repeatable sequence. QuickCheck reads it at discovery and again at execution.
/// </summary>
/// <remarks>
/// Each row follows the conversion and failure rules of <see cref="ExampleAttribute"/>.
/// Each parameter needs a generator. QuickCheck runs inline examples first, then sources
/// in ordinal order by full type name and member name. It keeps each source's row order.
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class MemberExampleAttribute : Attribute
{
    /// <summary>
    /// Looks up the member on the type where you applied the attribute,
    /// even when an override inherits it.
    /// </summary>
    public MemberExampleAttribute(string memberName)
    {
        ArgumentException.ThrowIfNullOrEmpty(memberName);
        MemberName = memberName;
    }

    /// <summary>Looks up the static member on <paramref name="source"/>.</summary>
    public MemberExampleAttribute(Type source, string memberName)
        : this(memberName)
    {
        ArgumentNullException.ThrowIfNull(source);
        Source = source;
    }

    /// <summary>Gets the static member's case-sensitive name.</summary>
    public string MemberName { get; }

    /// <summary>
    /// Gets the type to search, or <see langword="null"/> to search the type
    /// where you applied the attribute.
    /// </summary>
    public Type? Source { get; }
}
