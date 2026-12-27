namespace QuickCheck.Xunit.Tests;

public sealed class GenericRecursionTests
{
    public sealed record Node<T>(Node<T[]>? Next);

    public sealed record Endless<T>(Endless<T[]> Next);

    public sealed record Box<T>(T Value) where T : notnull;

    private sealed class Samples
    {
        public void Nullable(Node<int> node) => _ = node;
        public void Required(Endless<int> node) => _ = node;
        public void Nested(Box<Box<Box<Box<Box<int>>>>> box) => _ = box;
    }

    // Stop discovery safely even if the recursion guard regresses.
    private static class Registry
    {
        public static Generator<Node<int[][][][][]>> TooDeep => throw new InvalidOperationException("depth exceeded");
        public static Generator<Endless<int[][][][][]>> TooDeepRequired => throw new InvalidOperationException("depth exceeded");
    }

    private static Generator<PropertyArguments> Arguments(string method) =>
        PropertyMethod.Create(typeof(Samples).GetMethod(method)!, new PropertyDefinition(CheckOptions.Default, typeof(Registry))).Arguments;

    [Fact]
    public void GeneratorResolver_WithExpandingGenericArguments_ShouldEndAtNull()
    {
        var samples = Arguments(nameof(Samples.Nullable)).Sample(count: 20);
        var nodes = samples.Select(static sample => (Node<int>)sample.Values[0]!).ToArray();

        Assert.Contains(nodes, static node => node.Next?.Next?.Next is not null);
        Assert.All(nodes, static node => Assert.Null(node.Next?.Next?.Next?.Next));
    }

    [Fact]
    public void GeneratorResolver_WithNoBaseCaseForExpandingArguments_ShouldReportRecursion()
    {
        var error = Assert.Throws<PropertyDefinitionException>(() => Arguments(nameof(Samples.Required)));

        Assert.Contains("is recursive without a nullable or collection member", error.Message);
    }

    [Fact]
    public void GeneratorResolver_WithFiniteNesting_ShouldAllowMoreThanFourBoxes()
    {
        var sample = Arguments(nameof(Samples.Nested)).Sample(count: 1)[0];

        Assert.IsType<Box<Box<Box<Box<Box<int>>>>>>(sample.Values[0]);
    }
}
