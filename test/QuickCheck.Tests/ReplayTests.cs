namespace QuickCheck.Tests;

public sealed class ReplayTests
{
    [Fact]
    public void Constructor_WithNegativeRun_ShouldThrow()
    {
        Assert.Throws<ArgumentOutOfRangeException>("Run", () => new Replay(Seed: 1, Run: -1));
    }

    [Fact]
    public void WithExpression_WithNegativeRun_ShouldThrow()
    {
        var replay = new Replay(1, 0);

        Assert.Throws<ArgumentOutOfRangeException>(() => replay with { Run = int.MinValue });
    }

    [Fact]
    public void Parse_WithBoundaryValues_ShouldRoundTrip()
    {
        var first = new Replay(ulong.MaxValue, 0);
        var last = first with { Run = int.MaxValue };

        Assert.Equal(first, Replay.Parse(first.ToString()));
        Assert.Equal(last, Replay.Parse(last.ToString()));
        Assert.Equal(default(Replay), Replay.Parse(default(Replay).ToString()));
    }
}
