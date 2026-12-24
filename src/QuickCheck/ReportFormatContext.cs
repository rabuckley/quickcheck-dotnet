namespace QuickCheck;

/// <summary>
/// Formats values for a formatter added with
/// <see cref="ReportFormatters.Add{T}(Func{T, ReportFormatContext, string})"/>. Use it only until that
/// formatter returns.
/// </summary>
public sealed class ReportFormatContext
{
    private readonly Func<object?, string> _format;
    private readonly Func<object?, string> _formatDefault;

    internal ReportFormatContext(Func<object?, string> format, Func<object?, string> formatDefault)
    {
        _format = format;
        _formatDefault = formatDefault;
    }

    /// <summary>
    /// Formats a part of the value, such as a member or an item, as the report would. Every formatter
    /// applies, including the one being called.
    /// </summary>
    public string Format(object? part) => _format(part);

    /// <summary>
    /// Formats the value, or a changed copy to print in its place, without this formatter or those
    /// added after it. A matching formatter added before it still applies, and every formatter applies
    /// to the values inside.
    /// </summary>
    public string FormatDefault(object? value) => _formatDefault(value);
}
