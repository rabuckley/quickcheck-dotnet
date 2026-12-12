namespace QuickCheck.Tests;

public sealed class GenerateTimeZoneTests
{
    private static readonly DateOnly First = new(2024, 1, 1);
    private static readonly DateOnly Last = new(2024, 12, 31);

    private static TimeZoneInfo Zone(int minutes, bool floating = false)
    {
        var clock = new DateTime(1, 1, 1, 2, 0, 0);
        TimeZoneInfo.TransitionTime Transition(int month) => floating
            ? TimeZoneInfo.TransitionTime.CreateFloatingDateRule(clock, month, 5, DayOfWeek.Sunday)
            : TimeZoneInfo.TransitionTime.CreateFixedDateRule(clock, month, 10);

        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            new DateTime(2020, 1, 1), new DateTime(2030, 12, 31),
            TimeSpan.FromMinutes(minutes), Transition(3), Transition(10));
        return TimeZoneInfo.CreateCustomTimeZone(
            "Test", TimeSpan.FromHours(2), "Test", "Standard", "Daylight", [rule]);
    }

    [Fact]
    public void TimeZone_ShouldSnapshotTheSuppliedZonesAndShrinkTowardsTheFirst()
    {
        var zone = Zone(30);
        var zones = new List<TimeZoneInfo> { zone, TimeZoneInfo.Utc };
        var generator = Generate.TimeZone(zones);
        zones.Clear();

        var samples = generator.Sample(count: 100, seed: 1);
        Assert.Equal(2, samples.Distinct().Count());
        Assert.Contains(zone, samples);
        Assert.Contains(TimeZoneInfo.Utc, samples);
        var result = Property.ForAll(generator, _ => false).Check(new CheckOptions { Seed = 19 });
        Assert.Same(zone, result.Minimal!.Value);
        Assert.Throws<ArgumentException>(() => Generate.TimeZone());
        Assert.Throws<ArgumentException>(() => Generate.TimeZone(zone, null!));
    }

    [Fact]
    public void AmbiguousTime_ShouldFollowTheSelectedZoneWhenShrinking()
    {
        var first = Zone(30);
        var second = Zone(60, floating: true);
        var overlaps =
            from zone in Generate.TimeZone(first, second)
            from local in Generate.AmbiguousTime(zone, First, Last)
            select (zone, local);

        var samples = overlaps.Sample(count: 100, seed: 42);
        Assert.Contains(samples, sample => sample.zone == second);
        var attempts = new List<(TimeZoneInfo zone, DateTime local)>();
        var result = Property.ForAll(overlaps, sample =>
        {
            attempts.Add(sample);
            return false;
        }).Check(new CheckOptions { Seed = 19 });

        Assert.Same(first, result.Minimal!.Value.zone);
        Assert.All(samples.Concat(attempts), sample =>
        {
            var (zone, local) = sample;
            Assert.True(zone.IsAmbiguousTime(local));
            var instants = zone.GetAmbiguousTimeOffsets(local)
                .Select(offset => new DateTimeOffset(local, offset).ToUniversalTime())
                .Order().ToArray();
            Assert.Equal(TimeSpan.FromMinutes(zone == first ? 30 : 60), instants[1] - instants[0]);
            Assert.All(instants, instant => Assert.Equal(local, TimeZoneInfo.ConvertTime(instant, zone).DateTime));
        });
    }

    [Theory]
    [InlineData(true, 30, 10, 1, 30)]
    [InlineData(false, 30, 3, 2, 0)]
    [InlineData(true, -30, 3, 1, 30)]
    [InlineData(false, -30, 10, 2, 0)]
    public void WallTimes_ShouldKeepTheirClassificationThroughShrinking(
        bool ambiguous, int delta, int month, int hour, int minute)
    {
        var zone = Zone(delta);
        var start = new DateTime(2024, month, 10, hour, minute, 0);
        var end = start.AddMinutes(30).AddTicks(-1);
        var generator = ambiguous
            ? Generate.AmbiguousTime(zone, First, Last)
            : Generate.InvalidTime(zone, First, Last);

        void Verify(DateTime time)
        {
            Assert.Equal(DateTimeKind.Unspecified, time.Kind);
            Assert.InRange(time, start, end);
            Assert.True(ambiguous ? zone.IsAmbiguousTime(time) : zone.IsInvalidTime(time));
        }

        var samples = generator.Sample(count: 500, seed: 42);
        Assert.All(samples, Verify);
        Assert.Contains(start, samples);
        Assert.Contains(end, samples);
        Assert.Contains(samples, time => time > start && time < end);

        var attempts = new List<DateTime>();
        var result = Property.ForAll(generator, time =>
        {
            attempts.Add(time);
            return false;
        }).Check(new CheckOptions { Seed = 19 });
        Assert.True(attempts.Count > 1);
        Assert.All(attempts, Verify);
        Verify(result.Minimal!.Value);
    }

    [Theory]
    [InlineData(false, 10, 10)]
    [InlineData(true, 31, 27)]
    public void TransitionInstant_ShouldStraddleBothHalfHourChangesToTheTick(bool floating, int march, int october)
    {
        var zone = Zone(30, floating);
        var spring = new DateTimeOffset(2024, 3, march, 0, 0, 0, TimeSpan.Zero);
        var autumn = new DateTimeOffset(2024, 10, october, 0, 0, 0, TimeSpan.Zero).AddMinutes(-30);
        var generator = Generate.TransitionInstant(zone, First, Last);

        var samples = generator.Sample(count: 200, seed: 1);
        Assert.All(samples, instant => Assert.Equal(TimeSpan.Zero, instant.Offset));
        Assert.Equal([spring.AddTicks(-1), spring, spring.AddTicks(1), autumn.AddTicks(-1), autumn, autumn.AddTicks(1)],
            samples.Distinct().Order());
        var date = DateOnly.FromDateTime(spring.UtcDateTime);
        var midnight = Generate.TransitionInstant(zone, date, date).Sample(count: 100, seed: 2);
        Assert.Equal([spring, spring.AddTicks(1)], midnight.Distinct().Order());
    }

    [Fact]
    public void MissingTransitionsAndInvalidArguments_ShouldFailAtConstruction()
    {
        var zone = Zone(30);
        Assert.Throws<ArgumentException>(() => Generate.InvalidTime(TimeZoneInfo.Utc, DateOnly.MinValue, DateOnly.MaxValue));
        Assert.Throws<ArgumentException>(() => Generate.AmbiguousTime(zone, First, First.AddMonths(6)));
        Assert.Throws<ArgumentException>(() => Generate.TransitionInstant(zone, Last, Last));
        Assert.Throws<ArgumentOutOfRangeException>(() => Generate.InvalidTime(zone, Last, First));
        Assert.Throws<ArgumentNullException>(() => Generate.TransitionInstant(null!, First, Last));
    }
}
