namespace QuickCheck;

internal interface ICommandSequence
{
    IReadOnlyList<object> Commands { get; }
}
