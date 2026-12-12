namespace QuickCheck.Generators;

internal static class TimeZoneTransitions
{
    public static Generator<DateTimeOffset> Instant(TimeZoneInfo zone, DateOnly min, DateOnly max)
    {
        var instants = new List<DateTimeOffset>();
        var first = min.ToDateTime(TimeOnly.MinValue).Ticks;
        var last = max.ToDateTime(TimeOnly.MaxValue).Ticks;
        foreach (var (utc, _, _) in Changes(zone, min, max))
        {
            if (utc < first || utc > last)
            {
                continue;
            }

            var instant = new DateTimeOffset(utc, TimeSpan.Zero);
            instants.Add(instant);
            if (utc > first)
            {
                instants.Add(instant.AddTicks(-1));
            }

            if (utc < last)
            {
                instants.Add(instant.AddTicks(1));
            }
        }

        return instants.Count == 0
            ? throw new ArgumentException("No offset change in the requested UTC dates.", nameof(zone))
            : Generate.Elements(instants);
    }

    public static Generator<DateTime> WallTime(TimeZoneInfo zone, DateOnly min, DateOnly max, bool ambiguous)
    {
        bool Matches(DateTime time) => ambiguous ? zone.IsAmbiguousTime(time) : zone.IsInvalidTime(time);

        var windows = new List<Generator<DateTime>>();
        foreach (var (utc, before, after) in Changes(zone, min, max))
        {
            if ((before > after) != ambiguous)
            {
                continue;
            }

            // The two offsets map the transition to the exclusive end and inclusive start
            // of the skipped or repeated interval, possibly on different local dates.
            var start = Math.Max(utc + Math.Min(before, after), min.ToDateTime(TimeOnly.MinValue).Ticks);
            var end = Math.Min(utc + Math.Max(before, after) - 1, max.ToDateTime(TimeOnly.MaxValue).Ticks);
            if (start > end)
            {
                continue;
            }

            // TimeZoneInfo need not classify a historical base-offset change as a gap or
            // overlap. Keep a verified example for draws that cross a rule boundary.
            var anchor = new DateTime(start);
            if (!Matches(anchor))
            {
                anchor = new DateTime(end);
                if (!Matches(anchor))
                {
                    continue;
                }
            }

            windows.Add(Generate.DateTime(new DateTime(start), new DateTime(end))
                .Select(time => Matches(time) ? time : anchor));
        }

        return windows.Count == 0
            ? throw new ArgumentException($"No {(ambiguous ? "ambiguous" : "invalid")} time in the requested local dates.", nameof(zone))
            : Generate.OneOf(windows);
    }

    private static IEnumerable<(long Utc, long Before, long After)> Changes(TimeZoneInfo zone, DateOnly min, DateOnly max)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (min > max)
        {
            throw new ArgumentOutOfRangeException(nameof(min), "min must not exceed max.");
        }

        // An offset can move a transition across New Year. Rule boundaries can also
        // change the base offset independently of daylight saving.
        var candidates = new SortedSet<long>();
        foreach (var rule in zone.GetAdjustmentRules())
        {
            var first = Math.Max(min.Year - 1, rule.DateStart.Year);
            var last = Math.Min(max.Year + 1, rule.DateEnd.Year);
            if (first > last)
            {
                continue;
            }

            candidates.Add(rule.DateStart.Ticks - zone.BaseUtcOffset.Ticks);
            candidates.Add(rule.DateEnd.Ticks + TimeSpan.TicksPerDay - zone.BaseUtcOffset.Ticks);
            var standard = zone.BaseUtcOffset + rule.BaseUtcOffsetDelta;
            for (var year = first; year <= last; year++)
            {
                var start = LocalTicks(year, rule.DaylightTransitionStart) - standard.Ticks;
                var end = LocalTicks(year, rule.DaylightTransitionEnd) - standard.Ticks - rule.DaylightDelta.Ticks;
                candidates.Add(start);
                candidates.Add(end);
                // Unix adjustment rules can report the last millisecond of daylight time.
                candidates.Add(end + TimeSpan.TicksPerMillisecond);
                // Historical Unix rules can express the boundary relative to today's base offset.
                if (rule.BaseUtcOffsetDelta != TimeSpan.Zero)
                {
                    candidates.Add(start + rule.BaseUtcOffsetDelta.Ticks);
                    candidates.Add(end + rule.BaseUtcOffsetDelta.Ticks + TimeSpan.TicksPerMillisecond);
                }
            }
        }

        foreach (var utc in candidates)
        {
            if (utc <= 0 || utc > DateTime.MaxValue.Ticks)
            {
                continue;
            }

            var instant = new DateTimeOffset(utc, TimeSpan.Zero);
            var before = zone.GetUtcOffset(instant.AddTicks(-1));
            var after = zone.GetUtcOffset(instant);
            if (before != after)
            {
                yield return (utc, before.Ticks, after.Ticks);
            }
        }
    }

    private static long LocalTicks(int year, TimeZoneInfo.TransitionTime transition)
    {
        var month = transition.Month;
        var days = DateTime.DaysInMonth(year, month);
        var day = Math.Min(transition.Day, days);
        if (!transition.IsFixedDateRule)
        {
            var first = new DateTime(year, month, 1).DayOfWeek;
            day = 1 + (transition.DayOfWeek - first + 7) % 7 + 7 * (transition.Week - 1);
            if (day > days)
            {
                day -= 7; // Week five means the last occurrence.
            }
        }

        return new DateTime(year, month, day).Ticks + transition.TimeOfDay.TimeOfDay.Ticks;
    }
}
