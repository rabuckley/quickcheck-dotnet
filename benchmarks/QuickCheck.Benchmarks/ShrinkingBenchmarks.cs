using BenchmarkDotNet.Attributes;

namespace QuickCheck.Benchmarks;

[MemoryDiagnoser]
public class ShrinkingBenchmarks
{
    // Seed 2 draws the upper length bound immediately. The length remains a choice
    // so the shrinker can reduce both the number of items and their values.
    private static readonly CheckOptions Options = new()
    {
        Seed = 2,
        RunCount = 1,
        MaxShrinkAttempts = 10_000,
        MaxShrinkWork = 5_000_000
    };

    private static readonly CheckOptions Disabled = Options with { MaxShrinkAttempts = 0 };

    private readonly Property<List<int>> _failing = Property.ForAll(
        from length in Generate.Between(0, 256)
        from items in Generate.Between(0, 1000).List(length, length)
        select items,
        static items => items.All(static x => x < 100));

    [GlobalSetup]
    public void Validate()
    {
        var baseline = WithoutShrinking();
        var result = ShrinkLargeList();
        if (!baseline.IsFalsified || baseline.ShrinkAttempts != 0 ||
            !result.IsFalsified || result.Original.Value.Count != 256 ||
            !result.Original.Value.SequenceEqual(baseline.Original.Value) ||
            result.Shrinks == 0 || result.ShrinkLimit != ShrinkLimit.None || result.Minimal.Value is not [100])
        {
            throw new InvalidOperationException($"Expected the same 256-element list to shrink to [100]. {result}");
        }
    }

    [Benchmark(Baseline = true)]
    public PropertyResult<List<int>> WithoutShrinking() => _failing.Check(Disabled);

    [Benchmark]
    public PropertyResult<List<int>> ShrinkLargeList() => _failing.Check(Options);
}
