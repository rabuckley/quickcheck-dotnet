using BenchmarkDotNet.Attributes;

namespace QuickCheck.Benchmarks;

[MemoryDiagnoser]
public class PropertyBenchmarks
{
    private readonly Property<int> _passing = Property.ForAll(Generate.Integer<int>(), SquareIsNonNegative);
    private readonly Property<int> _constant = Property.ForAll(Generate.Constant(42), SquareIsNonNegative);
    private CheckOptions _options = null!;

    [Params(1, 100, 1000)]
    public int RunCount { get; set; }

    private static bool SquareIsNonNegative(int value) => (long)value * value >= 0;

    [GlobalSetup]
    public void Validate()
    {
        _options = new CheckOptions { Seed = 42, RunCount = RunCount };
        ValidateResult(ConstantCheck());
        ValidateResult(PassingCheck());
    }

    private void ValidateResult(PropertyResult<int> result)
    {
        result.ThrowIfFailed();
        if (result.TestsRun != RunCount || result.Discards != 0)
        {
            throw new InvalidOperationException($"Expected {RunCount} successful examples without discards.");
        }
    }

    [Benchmark(Baseline = true)]
    public PropertyResult<int> ConstantCheck() => _constant.Check(_options);

    [Benchmark]
    public PropertyResult<int> PassingCheck() => _passing.Check(_options);
}
