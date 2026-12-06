using QuickCheck.Examples.Timestamps;
using Xunit;

namespace QuickCheck.Examples.Tests;

public sealed class TimestampProperties(ITestOutputHelper output)
{
    private sealed record ShiftInput(int Day, int Days, int FractionTicks, int OffsetMinutes)
    {
        public DateTimeOffset Original => new DateTimeOffset(2027, 3, 15, 9, 30, 0,
            TimeSpan.FromMinutes(OffsetMinutes)).AddDays(Day).AddTicks(FractionTicks);
    }

    private static readonly Generator<ShiftInput> s_inputs =
        from day in Generate.Between(0, 1000)
        from days in Generate.Between(-366, 366)
        from fraction in Generate.Between(0, 9_999_999)
        from offset in Generate.Between(-14 * 60, 14 * 60)
        select new ShiftInput(day, days, fraction, offset);

    private static readonly CheckOptions s_options = new() { Seed = 20261206UL, RunCount = 256 };

    // Model in elapsed 100 ns ticks. It intentionally does not constrain the output offset.
    private static long ExpectedTicks(ShiftInput input) =>
        input.Original.UtcTicks + (long)input.Days * TimeSpan.TicksPerDay;

    private static Property<ShiftInput> ShiftLaw(Func<DateTimeOffset, int, DateTimeOffset> shift) =>
        Property.ForAll(s_inputs, input => shift(input.Original, input.Days).UtcTicks == ExpectedTicks(input));

    [Fact]
    public void Whole_days_preserve_the_exact_instant()
    {
        var result = ShiftLaw(TimestampShift.Shift).Check(s_options, TestContext.Current.CancellationToken);
        output.WriteLine($"Timestamp shift: {result.Outcome}; {result.TestsRun} examples; seed {result.Seed}");
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.Equal(s_options.RunCount, result.TestsRun);
    }

    [Fact]
    public void Calibration_catches_precision_loss_and_replays_it()
    {
        // This is a separate implementation, not a Stryker mutation. It must
        // produce a wrong value, not crash, and its failure must reproduce.
        var precisionLosingShift = ShiftLaw((original, days) =>
        {
            var shifted = original.AddDays(days);
            return shifted.AddTicks(-(shifted.Ticks % TimeSpan.TicksPerMillisecond));
        });
        var result = precisionLosingShift.Check(s_options, TestContext.Current.CancellationToken);
        Assert.Equal(PropertyOutcome.Falsified, result.Outcome);
        var minimal = Assert.IsType<Counterexample<ShiftInput>>(result.Minimal);
        Assert.Null(minimal.Exception);
        var token = Assert.IsType<Replay>(result.Replay);
        Assert.Equal(1, minimal.Value.FractionTicks);
        Assert.Equal(0, minimal.Value.Days);
        output.WriteLine($"Calibration: {result.Outcome}; original {result.Original}; minimal {minimal}; replay {token}");

        var replay = precisionLosingShift.Check(s_options with { Replay = Replay.Parse(token.ToString()) }, TestContext.Current.CancellationToken);
        Assert.Equal(PropertyOutcome.Falsified, replay.Outcome);
        Assert.Equal(minimal.Value, replay.Minimal?.Value);
    }

    [Fact]
    public void Calibration_accepts_an_equivalent_offset()
    {
        var alternate = ShiftLaw((original, days) =>
            original.AddDays(days).ToOffset(TimeSpan.FromMinutes(5 * 60 + 45)));
        var result = alternate.Check(s_options, TestContext.Current.CancellationToken);
        output.WriteLine($"Equivalent offset: {result.Outcome}; {result.TestsRun} examples");
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
    }

    [Theory]
    [InlineData(-3654, false)]
    [InlineData(-3653, true)]
    [InlineData(3653, true)]
    [InlineData(3654, false)]
    public void Offset_limit_matches_contract(int days, bool allowed)
    {
        var input = new ShiftInput(0, days, 1, 345);
        if (allowed)
        {
            Assert.Equal(ExpectedTicks(input), TimestampShift.Shift(input.Original, days).UtcTicks);
        }
        else
        {
            Assert.Throws<ArgumentOutOfRangeException>("days", () => TimestampShift.Shift(input.Original, days));
        }
    }
}
