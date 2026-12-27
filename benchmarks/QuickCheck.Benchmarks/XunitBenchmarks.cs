using System.Reflection;
using BenchmarkDotNet.Attributes;
using QuickCheck.Xunit;

namespace QuickCheck.Benchmarks;

[MemoryDiagnoser]
public class XunitBenchmarks
{
    private const int Count = 128;
    private static readonly ParameterInfo[] Parameters =
        typeof(Example).GetMethod(nameof(Example.HasLines))!.GetParameters();

    private Generator<object?> _orders = null!;

    [GlobalSetup]
    public void Setup()
    {
        _orders = DeriveGenerator();

        if (GenerateOrders().Any(value => value is not Order { Lines: not null }))
        {
            throw new InvalidOperationException("Expected orders with a non-null list of lines.");
        }
    }

    [Benchmark]
    public Generator<object?> DeriveGenerator() =>
        GeneratorResolver.ForParameters(Parameters, registry: null, typeof(Example)).Generators[0];

    [Benchmark(OperationsPerInvoke = Count)]
    public IReadOnlyList<object?> GenerateOrders() => _orders.Sample(Count, seed: 42);

    private sealed record Line(int ProductId, int Quantity);
    private sealed record Order(Guid Id, List<Line> Lines, string? Note);

    private static class Example
    {
        public static bool HasLines(Order order) => order.Lines.Count > 0;
    }
}
