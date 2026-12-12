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

    private sealed record Change(TimeZoneInfo Zone, DateTime Local, TimeSpan Before, TimeSpan After)
    {
        public DateTimeOffset Utc => new DateTimeOffset(Local, Before).ToUniversalTime();
        public bool Ambiguous => Before > After;
        public DateTime FirstWall => Ambiguous ? Local + (After - Before) : Local;
        public DateTime LastWall => (Ambiguous ? Local : Local + (After - Before)).AddTicks(-1);

        public Generator<DateTime> WallTimes(DateOnly date) => Ambiguous
            ? Generate.AmbiguousTime(Zone, date, date)
            : Generate.InvalidTime(Zone, date, date);

        public void VerifyWall(DateOnly date, DateTime wall)
        {
            Assert.Equal(DateTimeKind.Unspecified, wall.Kind);
            Assert.Equal(date, DateOnly.FromDateTime(wall));
            Assert.InRange(wall, FirstWall, LastWall);
            Assert.Equal(Ambiguous, Zone.IsAmbiguousTime(wall));
            Assert.Equal(!Ambiguous, Zone.IsInvalidTime(wall));
            if (Ambiguous)
            {
                var offsets = Zone.GetAmbiguousTimeOffsets(wall);
                Assert.Equal([After, Before], offsets.Order());
                foreach (var offset in offsets)
                {
                    Assert.Equal(wall, TimeZoneInfo.ConvertTime(new DateTimeOffset(wall, offset), Zone).DateTime);
                }
            }
        }
    }

    // Start with known dates, then encode them as rules. This keeps the expected
    // instants independent of the generator's floating-date and UTC calculations.
    private static Generator<Change> Changes() => Generate.From(source =>
    {
        var year = source.Draw(Generate.Int32(2000, 2030));
        var standard = TimeSpan.FromMinutes(source.Draw(Generate.Elements(0, 345, -210, 570, -600, 720)));
        var delta = TimeSpan.FromMinutes(source.Draw(Generate.Elements(15, 30, 45, 60, 120, -15, -30, -45, -60, -120)));
        var southern = source.Draw(Generate.Boolean());
        var floating = source.Draw(Generate.Boolean());
        var minute = source.Draw(Generate.Elements(0, 5, 30, 120, 1435));
        var early = source.Draw(Generate.Elements(
            new DateTime(year, 1, 1, 4, 0, 0),
            new DateTime(year, 2, DateTime.DaysInMonth(year, 2)).AddMinutes(minute),
            new DateTime(year, 3, 10).AddMinutes(minute)));
        var late = source.Draw(Generate.Elements(
            new DateTime(year, 10, 31).AddMinutes(minute),
            new DateTime(year, 12, 31, 20, 0, 0)));

        TimeZoneInfo.TransitionTime Rule(DateTime date)
        {
            var clock = DateTime.MinValue.Add(date.TimeOfDay);
            var week = date.AddDays(7).Month != date.Month ? 5 : (date.Day - 1) / 7 + 1;
            return floating
                ? TimeZoneInfo.TransitionTime.CreateFloatingDateRule(clock, date.Month, week, date.DayOfWeek)
                : TimeZoneInfo.TransitionTime.CreateFixedDateRule(clock, date.Month, date.Day);
        }

        var (start, end) = southern ? (late, early) : (early, late);
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            new DateTime(year - 1, 1, 1), new DateTime(year + 1, 12, 31), delta, Rule(start), Rule(end));
        var zone = TimeZoneInfo.CreateCustomTimeZone("Generated", standard, "Generated", "Standard", "Daylight", [rule]);
        return source.Draw(Generate.Boolean())
            ? new Change(zone, start, standard, standard + delta)
            : new Change(zone, end, standard + delta, standard);
    });

    [Fact]
    public void TransitionInstant_ShouldFindKnownChangesOnTheirUtcDate()
    {
        Property.ForAll(Changes(), change =>
        {
            var utc = change.Utc;
            Assert.Equal(change.Before, change.Zone.GetUtcOffset(utc.AddTicks(-1)));
            Assert.Equal(change.After, change.Zone.GetUtcOffset(utc));
            var date = DateOnly.FromDateTime(utc.UtcDateTime);
            var generator = Generate.TransitionInstant(change.Zone, date, date);
            var samples = generator.Sample(count: 64, seed: 42);
            Assert.Contains(utc, samples);
            Assert.All(samples, instant =>
            {
                Assert.Equal(TimeSpan.Zero, instant.Offset);
                Assert.Equal(date, DateOnly.FromDateTime(instant.UtcDateTime));
                // December 31 and January 1 transitions can share a UTC date.
                Assert.Contains(new[] { instant.AddTicks(-1), instant, instant.AddTicks(1) }, candidate =>
                    DateOnly.FromDateTime(candidate.UtcDateTime) == date
                    && change.Zone.GetUtcOffset(candidate.AddTicks(-1)) != change.Zone.GetUtcOffset(candidate));
            });
        }).Assert(new CheckOptions { Seed = 71, RunCount = 500 });
    }

    [Fact]
    public void WallTimes_ShouldFindEveryLocalDateTouchedByTheChange()
    {
        Property.ForAll(Changes(), change =>
        {
            var first = DateOnly.FromDateTime(change.FirstWall);
            var last = DateOnly.FromDateTime(change.LastWall);
            for (var date = first; date <= last; date = date.AddDays(1))
            {
                var samples = change.WallTimes(date).Sample(count: 16, seed: 42);
                Assert.All(samples, wall => change.VerifyWall(date, wall));
            }
        }).Assert(new CheckOptions { Seed = 71, RunCount = 500 });
    }

    [Fact]
    public void WallTimes_ShouldStayValidAsTheRuleAndDateShrink()
    {
        var cases =
            from change in Changes()
            from date in Generate.Elements(DateOnly.FromDateTime(change.FirstWall), DateOnly.FromDateTime(change.LastWall))
            from wall in change.WallTimes(date)
            select (change, date, wall);

        Property.ForAll(Generate.Int32(0, 100000), seed =>
        {
            var attempts = new List<(Change change, DateOnly date, DateTime wall)>();
            var result = Property.ForAll(cases, sample =>
            {
                attempts.Add(sample);
                return false;
            }).Check(new CheckOptions { Seed = (ulong)seed });

            Assert.NotNull(result.Minimal);
            Assert.All(attempts, sample => sample.change.VerifyWall(sample.date, sample.wall));
        }).Assert(new CheckOptions { Seed = 92 });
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
    [InlineData("Pacific/Honolulu", 1945, 9, 30, 1, -570, -630)]
    [InlineData("America/Scoresbysund", 2023, 10, 29, 0, 0, -60)]
    public void AmbiguousTime_ShouldFindHistoricalOverlapsEvenWhenReportedOffsetsDisagree(
        string id, int year, int month, int day, int hour, int beforeMinutes, int afterMinutes)
    {
        var date = new DateOnly(year, month, day);
        var middle = date.ToDateTime(new TimeOnly(hour, 30));
        TimeSpan[] offsets = [TimeSpan.FromMinutes(beforeMinutes), TimeSpan.FromMinutes(afterMinutes)];
        // Historical rules vary by platform. On Unix before .NET 11, Honolulu
        // classifies the middle of the repeated hour but neither endpoint.
        Assert.SkipUnless(TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
            && zone.IsAmbiguousTime(middle)
            && offsets.All(offset => zone.GetUtcOffset(new DateTimeOffset(middle, offset)) == offset), "The installed rules lack this historical overlap.");

        var generator = Generate.AmbiguousTime(zone, date, date);
        var attempts = new List<DateTime>();
        var result = Property.ForAll(generator, wall =>
        {
            attempts.Add(wall);
            return false;
        }).Check(new CheckOptions { Seed = 19 });

        Assert.NotNull(result.Minimal);
        Assert.All(generator.Sample(count: 100, seed: 42).Concat(attempts), wall =>
        {
            Assert.Equal(date, DateOnly.FromDateTime(wall));
            Assert.Equal(DateTimeKind.Unspecified, wall.Kind);
            Assert.True(zone.IsAmbiguousTime(wall));

            // Use the actual offsets on either side of the change as an independent
            // check. GetAmbiguousTimeOffsets can report a different historical pair.
            foreach (var offset in offsets)
            {
                var instant = new DateTimeOffset(wall, offset);
                Assert.Equal(wall, TimeZoneInfo.ConvertTime(instant, zone).DateTime);
            }

            var verified = zone.GetAmbiguousTimeOffsets(wall)
                .Select(offset => new DateTimeOffset(wall, offset))
                .Where(instant => TimeZoneInfo.ConvertTime(instant, zone).DateTime == wall)
                .ToArray();
            Assert.NotEmpty(verified);
            Assert.All(verified, instant => Assert.Contains(instant.Offset, offsets));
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
