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

    private static int Depth(Tree tree) => tree is Branch branch
        ? 1 + branch.Children.Select(Depth).DefaultIfEmpty().Max()
        : 0;

    private static int Branches(Tree tree) => tree is Branch branch
        ? 1 + branch.Children.Sum(Branches)
        : 0;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void Recursive_WithMaxDepth_ShouldReachButNotExceedIt(int maxDepth)
    {
        // Arrange
        var trees = Generate.Recursive(Leaves, static inner => inner.List().Select(Tree (list) => new Branch(list)), maxDepth);

        // Act
        var samples = trees.Sample(count: 1000, seed: 1);

        // Assert
        Assert.Equal(maxDepth, samples.Max(Depth));
        Assert.Contains(samples, static tree => tree is Leaf);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void Recursive_WhenThePropertyFails_ShouldShrinkToTheFewestBranches(int branches)
    {
        // Arrange
        var property = Property.ForAll(Generate.Recursive(Leaves, Pair), tree => Branches(tree) < branches);

        for (var seed = 0UL; seed < 20; seed++)
        {
            // Act
            var result = property.Check(new CheckOptions { Seed = seed, RunCount = 1000 });

            // Assert
            Assert.Equal(PropertyOutcome.Falsified, result.Outcome);
            Assert.Equal(branches, Branches(result.Minimal!.Value));
        }
    }

    [Fact]
    public void Recursive_WithInvalidArguments_ShouldThrow()
    {
        Assert.Throws<ArgumentNullException>(() => Generate.Recursive(null!, static (Generator<Tree> inner) => inner));
        Assert.Throws<ArgumentNullException>(() => Generate.Recursive(Leaves, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => Generate.Recursive(Leaves, Pair, maxDepth: -1));
        Assert.Throws<InvalidOperationException>(() => Generate.Recursive(Leaves, static _ => null!));
    }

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
