using BenchmarkDotNet.Attributes;

namespace QuickCheck.Benchmarks;

[MemoryDiagnoser]
public class DiagnosticBenchmarks
{
    private readonly Property<Basket> _property = Property.ForAll(
        Generate.Integer<int>().List().Select(items => new Basket(items, items.Sum(x => (long)x))),
        basket => basket.Items.Count >= 0);

    private readonly CheckOptions _baseline = new() { Seed = 42 };
    private readonly CheckOptions _diagnostics = new() { Seed = 42, Diagnostics = true };
    private readonly CheckOptions _timing = new() { Seed = 42, MeasureTime = true };

    [GlobalSetup]
    public void Verify()
    {
        if (Baseline().Diagnostics is not null || Observe().Diagnostics?.Inputs.Count != 2
            || Time().Diagnostics?.Timings is null)
        {
            throw new InvalidOperationException("Expected two observable members and timing only when requested.");
        }
    }

    [Benchmark(Baseline = true)]
    public PropertyResult<Basket> Baseline() => _property.Check(_baseline);

    [Benchmark]
    public PropertyResult<Basket> Observe() => _property.Check(_diagnostics);

    [Benchmark]
    public PropertyResult<Basket> Time() => _property.Check(_timing);

    public sealed record Basket(List<int> Items, long SubtotalCents);
}
