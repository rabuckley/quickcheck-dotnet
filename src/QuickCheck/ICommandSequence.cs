namespace QuickCheck;

/// <summary>
/// Lets <see cref="ValueFormatter"/> print a command sequence without knowing its type arguments.
/// </summary>
internal interface ICommandSequence
{
    IReadOnlyList<object> Commands { get; }
}
