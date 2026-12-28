namespace QuickCheck.Running;

internal abstract record BodyOutcome
{
    private BodyOutcome()
    {
    }

    public sealed record Passed : BodyOutcome
    {
        public static Passed Empty { get; } = new();

        public ExampleStatistics? Statistics { get; init; }
    }

    public sealed record Discarded(DiscardReason Reason) : BodyOutcome;

    public sealed record Failed : BodyOutcome
    {
        public required Exception? Exception { get; init; }

        public required Type? Step { get; init; }
    }
}
