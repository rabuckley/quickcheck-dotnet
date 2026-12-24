namespace QuickCheck;

/// <summary>
/// Represents an example that falsified a property.
/// </summary>
/// <typeparam name="T">The type of the falsifying value.</typeparam>
public sealed class Counterexample<T>
{
    private readonly ReportOptions _report;

    internal Counterexample(T value, Exception? exception, bool isExplicit, ReportOptions report)
    {
        _report = report;
        Value = value;
        Exception = exception;
        IsExplicit = isExplicit;
    }

    /// <summary>Gets the value that falsified the property.</summary>
    /// <remarks>
    /// QuickCheck rebuilds a generated value by replaying the generator's choices. To recover the
    /// original input, the generator must create fresh copies of anything the body modifies. For
    /// fixed contents, use <see cref="Generate.Fresh{T}"/>. Shared objects such as those returned
    /// by <see cref="Generate.Constant{T}"/> and values pinned with <see cref="Property{T}.Example"/>
    /// retain the body's changes. If the generator throws or discards during the rebuild, this is
    /// the object the body ran on, including any changes the body made.
    /// </remarks>
    public T Value { get; }

    /// <summary>
    /// Gets the exception the property threw for <see cref="Value"/>, or <see langword="null"/> if the
    /// property returned <see langword="false"/> instead of throwing.
    /// </summary>
    public Exception? Exception { get; }

    /// <summary>
    /// Gets a value indicating whether <see cref="Value"/> was pinned with
    /// <see cref="Property{T}.Example"/> rather than generated. A pinned value is checked as it was
    /// given, so it was not shrunk and no <see cref="PropertyResult{T}.Replay"/> token reproduces it.
    /// </summary>
    public bool IsExplicit { get; }

    /// <summary>
    /// The exception that stopped the generator rebuilding <see cref="Value"/>, or
    /// <see langword="null"/> if the value was rebuilt or is explicit.
    /// </summary>
    internal Exception? RebuildException { get; init; }

    /// <summary>
    /// Returns <see cref="Value"/> as the report prints it, with the <see cref="CheckOptions.Report"/>
    /// options of the check.
    /// </summary>
    public override string ToString() => ValueFormatter.Format(Value, _report);
}
