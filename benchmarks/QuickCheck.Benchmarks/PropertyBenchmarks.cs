using BenchmarkDotNet.Attributes;

namespace QuickCheck.Benchmarks;

[MemoryDiagnoser]
public class PropertyBenchmarks
{
    private static readonly CheckOptions Options = new() { Seed = 42, RunCount = 100 };
    private readonly Property<int> _passing = Property.ForAll(
        Generate.Integer<int>(), static value => (long)value * value >= 0);

    [GlobalSetup]
    public void Validate()
    {
        var result = PassingCheck();
        result.ThrowIfFailed();
        if (result.TestsRun != Options.RunCount || result.Discards != 0)
        {
            throw new InvalidOperationException("Expected 100 successful examples without discards.");
        }
    }

    [Benchmark]
    public PropertyResult<int> PassingCheck() => _passing.Check(Options);
}
