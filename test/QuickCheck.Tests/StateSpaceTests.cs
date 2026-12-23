namespace QuickCheck.Tests;

public sealed class StateSpaceTests
{
    private sealed record Counter(int Value);

    private sealed record Add(int Amount, int Limit = int.MaxValue) : IModelCommand<Counter>
    {
        public bool Precondition(Counter model) => model.Value + Amount <= Limit;

        public Counter Update(Counter model) => new(model.Value + Amount);
    }

    private sealed record Apply<TModel>(Func<TModel, TModel> Change) : IModelCommand<TModel>
    {
        public TModel Update(TModel model) => Change(model);
    }

    private sealed record MutableCounter
    {
        public int Value { get; set; }
    }

    private sealed record Log(List<int> Entries);

    private sealed class LogComparer : IEqualityComparer<Log>
    {
        public bool Equals(Log? x, Log? y) => x!.Entries.SequenceEqual(y!.Entries);

        public int GetHashCode(Log log) => log.Entries.Count;
    }

    private enum Light { Red, Green, Amber }

    private static IModelCommand<TModel>[] Commands<TModel>(params Func<TModel, TModel>[] changes) =>
        [.. changes.Select(change => new Apply<TModel>(change))];

    [Fact]
    public void Explore_WhenTheInvariantHoldsEverywhere_ShouldProveItOverEveryReachableState()
    {
        var verdict = StateSpace.Explore(
            new Counter(0), _ => [new Add(1, Limit: 10), new Add(3, Limit: 10)], model => model.Value <= 10);

        var proved = Assert.IsType<Verdict<Counter>.Proved>(verdict);
        Assert.Equal(11, proved.StatesExplored);
        Assert.Equal("Proved: the invariant holds in every reachable state (states explored: 11).", proved.ToString());
        proved.ThrowIfNotProved();
    }

    [Fact]
    public void Explore_WhenPathsOfDifferentLengthsViolate_ShouldReportAShortestOne()
    {
        // Listing the small step first would lead a depth-first search down the long path.
        var verdict = StateSpace.Explore(
            new Counter(0), _ => [new Add(1), new Add(5)], model => model.Value < 10);

        var violated = Assert.IsType<Verdict<Counter>.Violated>(verdict);
        Assert.Equal([new Add(5), new Add(5)], violated.Commands);
        Assert.Equal(new Counter(10), violated.Model);
        Assert.Null(violated.Exception);
    }

    [Fact]
    public void Explore_WhenTheInitialModelViolates_ShouldReportNoCommands()
    {
        var verdict = StateSpace.Explore(new Counter(-1), _ => [new Add(1)], model => model.Value >= 0);

        var violated = Assert.IsType<Verdict<Counter>.Violated>(verdict);
        Assert.Empty(violated.Commands);
        Assert.Equal(new Counter(-1), violated.Model);
        Assert.Equal(1, violated.StatesExplored);
    }

    [Fact]
    public void Explore_WhenTheInvariantThrows_ShouldReportTheExceptionAsAViolation()
    {
        var thrown = new FormatException("first" + Environment.NewLine + "second");

        var verdict = StateSpace.Explore(
            new Counter(0), _ => [new Add(1)], model => model.Value < 1 ? true : throw thrown);

        var violated = Assert.IsType<Verdict<Counter>.Violated>(verdict);
        Assert.Same(thrown, violated.Exception);
        var failure = Assert.Throws<PropertyFailedException>(violated.ThrowIfNotProved);
        Assert.Same(thrown, failure.InnerException);
        Assert.Equal(
            string.Join(
                Environment.NewLine,
                "Violated after 1 commands (states explored: 2).",
                "  Initial model: Counter { Value = 0 }",
                "  1. Add { Amount = 1, Limit = 2147483647 }",
                "     -> Counter { Value = 1 }",
                "  threw System.FormatException: first",
                "  second"),
            failure.Message);
    }

    [Fact]
    public void Explore_WithMoreStatesThanTheLimit_ShouldBeBoundedAndNotCountAsProved()
    {
        var verdict = StateSpace.Explore(new Counter(0), _ => [new Add(1)], _ => true, maxStates: 5);

        var bounded = Assert.IsType<Verdict<Counter>.Bounded>(verdict);
        Assert.Equal(5, bounded.StatesExplored);
        var failure = Assert.Throws<PropertyFailedException>(bounded.ThrowIfNotProved);
        Assert.StartsWith("Not proved: ", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Explore_WithExactlyAsManyStatesAsTheLimit_ShouldProve()
    {
        var verdict = StateSpace.Explore(new Counter(0), _ => [new Add(1, Limit: 4)], _ => true, maxStates: 5);

        Assert.IsType<Verdict<Counter>.Proved>(verdict);
    }

    [Fact]
    public void Explore_WhenTheLastStateWithinTheLimitViolates_ShouldReportTheViolation()
    {
        var verdict = StateSpace.Explore(new Counter(0), _ => [new Add(1)], model => model.Value < 4, maxStates: 5);

        Assert.IsType<Verdict<Counter>.Violated>(verdict);
    }

    [Fact]
    public void Explore_WithCyclesAndCommandsThatDependOnTheState_ShouldTerminate()
    {
        var verdict = StateSpace.Explore(
            Light.Red,
            light => light switch
            {
                Light.Red => Commands<Light>(_ => Light.Green),
                Light.Green => Commands<Light>(_ => Light.Amber),
                _ => Commands<Light>(_ => Light.Red),
            },
            _ => true);

        Assert.Equal(3, Assert.IsType<Verdict<Light>.Proved>(verdict).StatesExplored);
    }

    [Fact]
    public void Explore_WithNoCommands_ShouldProveTheInitialStateAlone()
    {
        var verdict = StateSpace.Explore(new Counter(0), _ => [], _ => true);

        Assert.Equal(1, Assert.IsType<Verdict<Counter>.Proved>(verdict).StatesExplored);
    }

    [Fact]
    public void Explore_WithAModelLackingValueEquality_ShouldThrowRatherThanProve()
    {
        // Changed in place, a dictionary equals itself, so this would otherwise be a false proof.
        var commands = Commands<Dictionary<int, int>>(model => { model[0] = 1; return model; });

        Assert.Throws<ArgumentException>(
            "initialModel", () => StateSpace.Explore<Dictionary<int, int>>([], _ => commands, model => model.Count == 0));
    }

    [Fact]
    public void Explore_WhenACommandChangesTheModelInPlace_ShouldThrowRatherThanProve()
    {
        var commands = Commands<MutableCounter>(model => { model.Value++; return model; });

        var exception = Assert.Throws<InvalidOperationException>(
            () => StateSpace.Explore(new MutableCounter(), _ => commands, model => model.Value == 0));

        Assert.Contains("changed the model in place", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Explore_WithAComparer_ShouldUseItToRecogniseVisitedStates()
    {
        var commands = Commands<Log>(
            log => log.Entries.Count < 3 ? new Log([.. log.Entries, 0]) : log,
            _ => new Log([]));

        var byReference = StateSpace.Explore(new Log([]), _ => commands, _ => true, maxStates: 50);
        var byContent = StateSpace.Explore(new Log([]), _ => commands, _ => true, maxStates: 50, new LogComparer());

        Assert.IsType<Verdict<Log>.Bounded>(byReference);
        Assert.Equal(4, Assert.IsType<Verdict<Log>.Proved>(byContent).StatesExplored);
    }

    [Fact]
    public void Explore_WithNullsFromTheSpecification_ShouldThrow()
    {
        Assert.Throws<InvalidOperationException>(() => StateSpace.Explore(new Counter(0), _ => null!, _ => true));
        Assert.Throws<InvalidOperationException>(() => StateSpace.Explore(new Counter(0), _ => [null!], _ => true));
        Assert.Throws<InvalidOperationException>(
            () => StateSpace.Explore(new Counter(0), _ => Commands<Counter>(_ => null!), _ => true));
    }

    [Fact]
    public void Explore_WithInvalidArguments_ShouldThrow()
    {
        Assert.Throws<ArgumentNullException>("initialModel", () => StateSpace.Explore<Counter>(null!, _ => [], _ => true));
        Assert.Throws<ArgumentNullException>("commands", () => StateSpace.Explore(new Counter(0), null!, _ => true));
        Assert.Throws<ArgumentNullException>("invariant", () => StateSpace.Explore(new Counter(0), _ => [], null!));
        Assert.Throws<ArgumentOutOfRangeException>(
            "maxStates", () => StateSpace.Explore(new Counter(0), _ => [], _ => true, maxStates: 0));
    }

    [Fact]
    public void Explore_WhenCancelled_ShouldThrowRatherThanReportAVerdict()
    {
        using var source = new CancellationTokenSource();

        Assert.Throws<OperationCanceledException>(() => StateSpace.Explore(
            new Counter(0),
            _ => [new Add(1)],
            model =>
            {
                if (model.Value == 3)
                {
                    source.Cancel();
                    source.Token.ThrowIfCancellationRequested();
                }

                return true;
            },
            cancellationToken: source.Token));
    }

    [Fact]
    public void Explore_OverRandomGraphs_ShouldAgreeWithShortestDistances()
    {
        const int Size = 8;
        var graphs = Generate.Between(0, Size - 1).List(maxLength: 3).List(minLength: Size, maxLength: Size);

        Property.ForAll(graphs, Generate.Between(0, Size - 1), (edges, target) =>
        {
            // Bellman-Ford relaxation, so that the oracle shares nothing with the search.
            var distances = Enumerable.Repeat(int.MaxValue, Size).ToArray();
            distances[0] = 0;
            for (var round = 0; round < Size; round++)
            {
                for (var from = 0; from < Size; from++)
                {
                    foreach (var to in edges[from].Where(_ => distances[from] != int.MaxValue))
                    {
                        distances[to] = Math.Min(distances[to], distances[from] + 1);
                    }
                }
            }

            var verdict = StateSpace.Explore(
                0, from => edges[from].Select(to => new Apply<int>(_ => to)), node => node != target);

            if (distances[target] == int.MaxValue)
            {
                Assert.IsType<Verdict<int>.Proved>(verdict);
                Assert.Equal(distances.Count(distance => distance != int.MaxValue), verdict.StatesExplored);
                return;
            }

            var violated = Assert.IsType<Verdict<int>.Violated>(verdict);
            Assert.Equal(distances[target], violated.Commands.Count);
            Assert.Equal(target, violated.Commands.Aggregate(0, (model, command) => command.Update(model)));
        }).Assert(new CheckOptions { RunCount = 500 });
    }
}
