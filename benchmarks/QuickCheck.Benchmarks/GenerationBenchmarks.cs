using BenchmarkDotNet.Attributes;

namespace QuickCheck.Benchmarks;

[MemoryDiagnoser]
public class GenerationBenchmarks
{
    private const int Count = 128;
    private readonly Generator<int> _integers = Generate.Integer<int>();
    private readonly Generator<List<List<int>>> _nested = Generate.Integer<int>().List(4, 16).List(2, 8);

    [Benchmark(OperationsPerInvoke = Count)]
    public IReadOnlyList<int> Integer() => _integers.Sample(Count, seed: 42);

    [Benchmark(OperationsPerInvoke = Count)]
    public IReadOnlyList<List<List<int>>> NestedLists() => _nested.Sample(Count, seed: 42);
}
