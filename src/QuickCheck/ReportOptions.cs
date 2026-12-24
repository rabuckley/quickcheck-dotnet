namespace QuickCheck;

/// <summary>
/// Represents the options that control how values print in the report of a check. They change only
/// its text, not which examples are checked or how a failure shrinks.
/// </summary>
public sealed record ReportOptions
{
    /// <summary>
    /// Gets the default options.
    /// </summary>
    public static ReportOptions Default { get; } = new();

    /// <summary>
    /// Gets the formatters that choose how values of a type print. The default is
    /// <see cref="ReportFormatters.Empty"/>.
    /// </summary>
    public ReportFormatters Formatters
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = ReportFormatters.Empty;
}
