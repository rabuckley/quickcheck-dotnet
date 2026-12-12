using QuickCheck.Generators;

namespace QuickCheck;

public static partial class Generate
{
    /// <summary>
    /// Chooses uniformly from a snapshot of the supplied zones and shrinks towards the first.
    /// </summary>
    /// <exception cref="ArgumentException">The sequence is empty or contains a null zone.</exception>
    public static Generator<TimeZoneInfo> TimeZone(params IEnumerable<TimeZoneInfo> zones)
    {
        ArgumentNullException.ThrowIfNull(zones);
        var items = zones.ToArray();
        if (items.Length == 0 || items.Contains(null))
        {
            throw new ArgumentException("Supply at least one zone and no null entries.", nameof(zones));
        }

        return new ElementsGenerator<TimeZoneInfo>(items);
    }

    /// <summary>
    /// Generates ambiguous wall times of kind <see cref="DateTimeKind.Unspecified"/> in
    /// <paramref name="zone"/> from local date <paramref name="min"/> through <paramref name="max"/>.
    /// </summary>
    /// <remarks>
    /// Values satisfy <see cref="TimeZoneInfo.IsAmbiguousTime(System.DateTime)"/>. For historical
    /// rules, verify that each offset from <see cref="TimeZoneInfo.GetAmbiguousTimeOffsets(System.DateTime)"/>
    /// maps back to the same wall time before relying on both interpretations.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The dates are reversed.</exception>
    /// <exception cref="ArgumentException">No matching overlap exists in the range.</exception>
    public static Generator<System.DateTime> AmbiguousTime(TimeZoneInfo zone, System.DateOnly min, System.DateOnly max) =>
        TimeZoneTransitions.WallTime(zone, min, max, ambiguous: true);

    /// <summary>
    /// Generates invalid wall times of kind <see cref="DateTimeKind.Unspecified"/> in
    /// <paramref name="zone"/> from local date <paramref name="min"/> through <paramref name="max"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The dates are reversed.</exception>
    /// <exception cref="ArgumentException">No matching gap exists in the range.</exception>
    public static Generator<System.DateTime> InvalidTime(TimeZoneInfo zone, System.DateOnly min, System.DateOnly max) =>
        TimeZoneTransitions.WallTime(zone, min, max, ambiguous: false);

    /// <summary>
    /// Generates UTC instants at, one tick before or one tick after an offset change in
    /// <paramref name="zone"/>. Both the change and the instant must fall on UTC dates
    /// <paramref name="min"/> through <paramref name="max"/> inclusive.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The dates are reversed.</exception>
    /// <exception cref="ArgumentException">No offset change exists in the range.</exception>
    public static Generator<System.DateTimeOffset> TransitionInstant(TimeZoneInfo zone, System.DateOnly min, System.DateOnly max) =>
        TimeZoneTransitions.Instant(zone, min, max);
}
