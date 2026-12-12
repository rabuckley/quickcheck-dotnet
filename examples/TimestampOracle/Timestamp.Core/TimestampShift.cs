namespace QuickCheck.Examples.Timestamps;

public static class TimestampShift
{
    // Limit shifts to the range this example supports. The result is an instant,
    // so the caller may display that same instant in any offset.
    public const int Limit = 3653;

    public static DateTimeOffset Shift(DateTimeOffset original, int days)
    {
        if (days < -Limit || days > Limit)
        {
            throw new ArgumentOutOfRangeException(nameof(days));
        }

        long seconds = days * 24L * 60L * 60L;
        return original.AddSeconds(seconds).ToUniversalTime();
    }
}
