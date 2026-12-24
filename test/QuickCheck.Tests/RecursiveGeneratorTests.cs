using System.Runtime.ExceptionServices;

namespace QuickCheck.Tests;

public sealed class RecursiveGeneratorTests
{
    private abstract record Tree;

    private sealed record Leaf(int Value) : Tree;

    private sealed record Branch(IReadOnlyList<Tree> Children) : Tree;

    private static readonly Generator<Tree> Leaves = Generate.Int32().Select(Tree (value) => new Leaf(value));

    private static Generator<Tree> Pair(Generator<Tree> inner) =>
        Generate.Build(inner, inner, Tree (left, right) => new Branch([left, right]));

    private static Generator<Tree> UnboundedTrees() => Generate.Frequency(
        (3, Leaves),
        (1, Generate.Deferred(() => UnboundedTrees().List()).Select(Tree (children) => new Branch(children))));

    private static Generator<Tree> BranchFirstTrees() => Generate.Frequency(
        (1, Generate.Deferred(() => Pair(BranchFirstTrees()))),
        (3, Leaves));

    [Fact]
    public void Deferred_WhenSomeExamplesNeverTerminate_ShouldDiscardThem() => OnADefaultSizedStack(() =>
    {
        // Act
        var result = Property.ForAll(UnboundedTrees(), static _ => true).Check(new CheckOptions { Seed = 1 });
        var samples = UnboundedTrees().Sample(count: 200, seed: 1);

        // Assert
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.True(result.Discards > 0);
        Assert.Equal(200, samples.Count);
    });

    [Fact]
    public void Deferred_WithTheRecursiveBranchFirst_ShouldReportAFailure() => OnADefaultSizedStack(() =>
    {
        // Act
        var result = Property.ForAll(BranchFirstTrees(), static tree => tree is Leaf)
            .Check(new CheckOptions { Seed = 1 });

        // Assert
        Assert.Equal(PropertyOutcome.Falsified, result.Outcome);
        Assert.IsType<Branch>(result.Minimal!.Value);
        Assert.NotNull(result.Replay);
    });

    // The size is explicit because a larger stack, such as a main thread's, could hide an overflow.
    private static void OnADefaultSizedStack(Action test)
    {
        ExceptionDispatchInfo? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                test();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
        }, maxStackSize: 1536 * 1024);

        thread.Start();
        thread.Join();
        failure?.Throw();
    }
}
