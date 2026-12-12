using BenchmarkDotNet.Attributes;

namespace QuickCheck.Benchmarks;

[MemoryDiagnoser]
public class CompositionBenchmarks
{
    private const int Count = 128;
    private static readonly Generator<int> Lower = Generate.Between(0, 1000);

    private readonly Generator<(int, int)> _direct = Generate.From(static source =>
    {
        var min = source.Draw(Lower);
        return (min, source.Draw(Generate.Between(min, 1000)));
    });

    private readonly Generator<(int, int)> _query =
        from min in Lower
        from max in Generate.Between(min, 1000)
        select (min, max);

    [GlobalSetup]
    public void Validate()
    {
        if (!Direct().SequenceEqual(Linq()))
        {
            throw new InvalidOperationException("The generators must draw the same intervals.");
        }
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = Count)]
    public IReadOnlyList<(int, int)> Direct() => _direct.Sample(Count, seed: 42);

    [Benchmark(OperationsPerInvoke = Count)]
    public IReadOnlyList<(int, int)> Linq() => _query.Sample(Count, seed: 42);
}
