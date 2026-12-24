using System.Runtime.CompilerServices;

namespace QuickCheck.Running;

/// <summary>
/// Holds what one example reports while its body runs. A body can report from several threads at
/// once.
/// </summary>
internal sealed class ExampleScope
{
    private ExampleStatistics? _statistics;

    // A Dictionary would use the exception's own Equals, and users can see Exception.Data.
    private ConditionalWeakTable<Exception, Type>? _failingSteps;

    public ExampleStatistics? Statistics => _statistics;

    public ExampleStatistics GetOrCreateStatistics() => LazyInitializer.EnsureInitialized(ref _statistics);

    public void RecordFailingStep(Exception exception, Type step) =>
        LazyInitializer.EnsureInitialized(ref _failingSteps).TryAdd(exception, step);

    public Type? FailingStepOf(Exception exception) =>
        _failingSteps is { } steps && steps.TryGetValue(exception, out var step) ? step : null;
}
