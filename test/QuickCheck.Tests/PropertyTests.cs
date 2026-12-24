namespace QuickCheck.Tests;

public sealed class PropertyTests
{
    private sealed class Unprintable
    {
        public override string ToString() => throw new InvalidOperationException("unprintable");
    }

    [Fact]
    public void Check_WithPassingProperty_ShouldRunTheRequestedNumberOfExamples()
    {
        // Arrange
        var property = Property.ForAll(
            Generate.Integer<int>().List(),
            static items => items.AsEnumerable().Reverse().Reverse().SequenceEqual(items));

        // Act
        var result = property.Check(new CheckOptions { RunCount = 250 });

        // Assert
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.Equal(250, result.TestsRun);
        Assert.False(result.IsFalsified);
    }

    [Fact]
    public void Check_WithBodyThatMutatesItsInput_ShouldReportTheInputAsGenerated()
    {
        // Arrange
        // The body empties every list it is given, so a retained reference would report [] for a
        // failure that only a nonempty list can produce.
        var property = Property.ForAll(
            Generate.Between(1, 9).List(),
            static items =>
            {
                var wasEmpty = items.Count == 0;
                items.Clear();
                return wasEmpty;
            });

        // Act
        var result = property.Check(new CheckOptions { Seed = 3 });

        // Assert
        Assert.True(result.IsFalsified);
        Assert.NotEmpty(result.Original.Value);
        Assert.Equal([1], result.Minimal.Value);
    }

    [Fact]
    public void Check_WithFreshMutableInput_ShouldRebuildTheInputForReportingAndReplay()
    {
        // Arrange
        var property = Property.ForAll(Generate.Fresh(static () => new List<int> { 42 }), static items =>
        {
            var wasEmpty = items.Count == 0;
            items.Clear();
            return wasEmpty;
        });

        // Act
        var result = property.Check(new CheckOptions { Seed = 1 });
        var replay = property.Check(new CheckOptions { Replay = result.Replay });

        // Assert
        Assert.True(result.IsFalsified);
        Assert.Equal([42], result.Original.Value);
        Assert.Equal([42], result.Minimal.Value);
        Assert.True(replay.IsFalsified);
        Assert.Equal([42], replay.Minimal.Value);
    }

    [Fact]
    public void Assert_WithCounterexampleWhoseToStringThrows_ShouldStillThrowTheReport()
    {
        // Arrange
        var property = Property.ForAll(Generate.Constant(new Unprintable()), static _ => false);

        // Act
        var exception = Assert.Throws<PropertyFailedException>(() => property.Assert(new CheckOptions { Seed = 1 }));

        // Assert
        Assert.Contains("Minimal counterexample: <Unprintable threw InvalidOperationException: unprintable>", exception.Message);
        Assert.Contains("Replay = Replay.Parse(\"1:", exception.Message);
    }

    [Fact]
    public void Assert_WithFalsifiedProperty_ShouldThrowNamingTheMinimalCounterexampleAndReplay()
    {
        // Arrange
        var property = Property.ForAll(Generate.Integer<int>(), Generate.Integer<int>(), static (a, b) => _ = a / b);

        // Act
        var exception = Assert.Throws<PropertyFailedException>(() => property.Assert(new CheckOptions { Seed = 1, RunCount = 1000 }));

        // Assert
        Assert.IsType<DivideByZeroException>(exception.InnerException);
        Assert.Contains("Minimal counterexample: (0, 0)", exception.Message);
        Assert.Contains("DivideByZeroException", exception.Message);
        Assert.Contains("Replay = Replay.Parse(\"1:", exception.Message);
    }

    [Fact]
    public void Report_WithMemoryCounterexample_ShouldShowItsElements()
    {
        // Arrange
        var property = Property.ForAll(Generate.Between(0, 9).Memory(minLength: 2), static m => m.Length < 2);
        var readOnly = Property.ForAll(
            Generate.Between(0, 9).Memory(minLength: 2).Select(static m => (ReadOnlyMemory<int>)m),
            static m => m.Length < 2);

        // Act
        var exception = Assert.Throws<PropertyFailedException>(() => property.Assert(new CheckOptions { Seed = 2 }));
        var readOnlyResult = readOnly.Check(new CheckOptions { Seed = 2 });

        // Assert
        Assert.Contains("Minimal counterexample: [0, 0]", exception.Message);
        Assert.Equal("[0, 0]", readOnlyResult.Minimal!.ToString());
    }

    [Fact]
    public void Check_WithTheSameSeed_ShouldReproduceTheSameResult()
    {
        // Arrange
        var property = Property.ForAll(Generate.String(), static s => s.Length < 20);
        var options = new CheckOptions { Seed = 99 };

        // Act
        var first = property.Check(options);
        var second = property.Check(options);

        // Assert
        Assert.True(first.IsFalsified);
        Assert.Equal(first.Original.Value, second.Original!.Value);
        Assert.Equal(first.Minimal.Value, second.Minimal!.Value);
        Assert.Equal(first.Replay, second.Replay);
    }

    [Fact]
    public void Check_WithReplayToken_ShouldReproduceTheOriginalFailureDirectly()
    {
        // Arrange
        var property = Property.ForAll(Generate.Integer<long>().List(), static items => items.Count < 5);
        var first = property.Check(new CheckOptions { Seed = 5 });

        // Act
        var replayed = property.Check(new CheckOptions { Replay = Replay.Parse(first.Replay!.Value.ToString()) });

        // Assert
        Assert.True(first.IsFalsified);
        Assert.True(replayed.IsFalsified);
        Assert.Equal(first.Original.Value, replayed.Original.Value);
        Assert.Equal(first.Minimal.Value, replayed.Minimal.Value);
    }

    [Fact]
    public void Check_WithNoSeed_ShouldReportTheSeedItUsed()
    {
        // Arrange
        var property = Property.ForAll(Generate.Integer<int>(), static x => x != int.MinValue);

        // Act
        var result = property.Check();
        var again = property.Check(new CheckOptions { Seed = result.Seed });

        // Assert
        Assert.Equal(result.Outcome, again.Outcome);
    }

    [Fact]
    public void Assume_WithFailingCondition_ShouldDiscardTheExampleAndExhaustWhenNothingSatisfiesIt()
    {
        // Arrange
        var discarding = Property.ForAll(Generate.Integer<int>(), static x =>
        {
            Property.Assume(x % 2 == 0);
            return x % 2 == 0;
        });
        var impossible = Property.ForAll(Generate.Integer<int>(), static x =>
        {
            Property.Assume(false);
            return true;
        });

        // Act
        var discardingResult = discarding.Check(new CheckOptions { Seed = 3, RunCount = 50 });
        var impossibleResult = impossible.Check(new CheckOptions { RunCount = 10, MaxDiscardRatio = 2 });

        // Assert
        Assert.Equal(PropertyOutcome.Passed, discardingResult.Outcome);
        Assert.Equal(50, discardingResult.TestsRun);
        Assert.True(discardingResult.Discards > 0);
        Assert.Equal(PropertyOutcome.Exhausted, impossibleResult.Outcome);
        Assert.Throws<PropertyFailedException>(impossibleResult.ThrowIfFailed);
    }

    [Fact]
    public void Check_WithExhaustion_ShouldReportTheEstimatedDiscardRate()
    {
        // Arrange
        var property = Property.ForAll(Generate.Integer<int>(), static _ =>
        {
            Property.Assume(false);
            return true;
        });

        // Act
        var result = property.Check(new CheckOptions { Seed = 1 });

        // Assert
        Assert.Equal(
            "Gave up after 0 tests with 80 discards (seed 1). "
            + "About 99% of examples were discarded (the true rate is 97% to 100%); "
            + "prefer generators that only produce valid inputs over Assume/Where.",
            result.ToString().ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Assume_WithImpossibleCondition_ShouldGiveUpBeforeTheDiscardBudget()
    {
        // Arrange
        var property = Property.ForAll(Generate.Integer<int>(), static _ =>
        {
            Property.Assume(false);
            return true;
        });

        // Act
        var result = property.Check(new CheckOptions { Seed = 1 });

        // Assert: the health check fires at 80 discards, long before the budget's 1,001.
        Assert.Equal(PropertyOutcome.Exhausted, result.Outcome);
        Assert.Equal(0, result.TestsRun);
        Assert.Equal(80, result.Discards);
    }

    [Fact]
    public void Assume_WithARateTheBudgetTolerates_ShouldNotGiveUpEarly()
    {
        // Arrange
        var n = 0;

        var property = Property.ForAll(Generate.Integer<int>(), _ =>
        {
            Property.Assume(n++ % 2 == 0);
            return true;
        });

        // Act
        var result = property.Check(new CheckOptions { Seed = 1 });

        // Assert
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.Equal(100, result.TestsRun);
    }

    [Fact]
    public void Where_WithPredicateThatNeverMatches_ShouldExhaustRatherThanHang()
    {
        // Arrange
        var property = Property.ForAll(Generate.Integer<int>().Where(static _ => false), static _ => true);

        // Act
        var result = property.Check(new CheckOptions { RunCount = 10, MaxDiscardRatio = 1 });

        // Assert
        Assert.Equal(PropertyOutcome.Exhausted, result.Outcome);
    }

    // A generator that refuses some of the values it can draw: the check reaches one of them
    // eventually, so the failure lands on a generated example rather than on the first draw.
    private static Generator<int> Brittle { get; } = Generate.Between(0, 9).Select(
        static int (n) => n > 4 ? throw new InvalidOperationException($"cannot build {n}") : n);

    [Fact]
    public void Check_WithThrowingGenerator_ShouldFailTheCheckWithTheExceptionAndAReplay()
    {
        // Arrange
        var property = Property.ForAll(Brittle, static _ => true);

        // Act
        var result = property.Check(new CheckOptions { Seed = 4 });

        // Assert
        Assert.Equal(PropertyOutcome.GenerationFailed, result.Outcome);
        Assert.True(result.IsGenerationFailed);
        Assert.StartsWith("cannot build ", result.GenerationException.Message, StringComparison.Ordinal);
        Assert.Equal(4ul, result.Seed);
        Assert.NotNull(result.Replay);
        Assert.Equal(4ul, result.Replay.Value.Seed);
    }

    [Fact]
    public void Check_WithTheReplayOfAGenerationFailure_ShouldReproduceIt()
    {
        // Arrange
        var property = Property.ForAll(Brittle, static _ => true);
        var result = property.Check(new CheckOptions { Seed = 5 });

        // Act
        var replayed = property.Check(new CheckOptions { Replay = result.Replay!.Value });

        // Assert
        Assert.Equal(PropertyOutcome.GenerationFailed, replayed.Outcome);
        Assert.Equal(result.GenerationException!.Message, replayed.GenerationException!.Message);
    }

    [Fact]
    public void Assert_WithThrowingGenerator_ShouldThrowNamingTheSeedTheExceptionAndTheReplay()
    {
        // Arrange
        var property = Property.ForAll(Brittle, static _ => true);

        // Act
        var exception = Assert.Throws<PropertyFailedException>(() => property.Assert(new CheckOptions { Seed = 6 }));

        // Assert
        Assert.IsType<InvalidOperationException>(exception.InnerException);
        Assert.Contains("A generator failed after", exception.Message);
        Assert.Contains("(seed 6)", exception.Message);
        Assert.Contains("threw System.InvalidOperationException: cannot build", exception.Message);
        Assert.Contains("Replay = Replay.Parse(\"6:", exception.Message);
    }

    [Fact]
    public void Check_WithGeneratorThatAssumes_ShouldDiscardRatherThanFailGeneration()
    {
        // Arrange
        var discarding = Generate.Between(0, 9).Select(static n =>
        {
            Property.Assume(n <= 4);
            return n;
        });
        var property = Property.ForAll(discarding, static n => n <= 4);

        // Act
        var result = property.Check(new CheckOptions { Seed = 7, RunCount = 50 });

        // Assert
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.True(result.Discards > 0);
    }

    [Fact]
    public void Check_WithGeneratorCancelledMidDraw_ShouldPropagateTheCancellation()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();

        var property = Property.ForAll(
            Generate.From<int>(_ =>
            {
                cancellation.Cancel();
                throw new OperationCanceledException(cancellation.Token);
            }),
            static _ => true);

        // Act
        void Act() => property.Check(cancellationToken: cancellation.Token);

        // Assert
        Assert.Throws<OperationCanceledException>(Act);
    }

    // Both generators accept the shared list until the body empties it, so the draw that rebuilds the
    // counterexample for the report is the first to fail.
    public static TheoryData<string> UnrebuildableGenerators => ["throws", "discards"];

    private static Generator<List<int>> Unrebuildable(string kind, List<int> shared) => kind switch
    {
        "throws" => Generate.From(_ => shared.Count > 0 ? shared : throw new InvalidOperationException("list is empty")),
        "discards" => Generate.Constant(shared).Where(static items => items.Count > 0),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    [Theory]
    [MemberData(nameof(UnrebuildableGenerators))]
    public void Check_WhenTheCounterexampleCannotBeRebuilt_ShouldStillReportTheFailure(string kind)
    {
        // Arrange
        var shared = new List<int> { 42 };
        var failure = new FormatException("the real failure");

        var property = Property.ForAll(Unrebuildable(kind, shared), void (items) =>
        {
            items.Clear();
            throw failure;
        });

        // Act
        var result = property.Check(new CheckOptions { Seed = 8 });

        // Assert
        Assert.Equal(PropertyOutcome.Falsified, result.Outcome);
        Assert.Equal(new Replay(8, 0), result.Replay);
        Assert.Same(failure, result.Original!.Exception);
        Assert.Same(failure, result.Minimal!.Exception);
        Assert.Same(shared, result.Minimal.Value);
    }

    [Fact]
    public void Assert_WhenTheCounterexampleCannotBeRebuilt_ShouldReportTheFailureAndWarnAboutTheValue()
    {
        // Arrange
        var property = Property.ForAll(Unrebuildable("throws", [42]), static void (items) =>
        {
            items.Clear();
            throw new FormatException("the real failure");
        });

        // Act
        var exception = Assert.Throws<PropertyFailedException>(() => property.Assert(new CheckOptions { Seed = 8 }));

        // Assert
        Assert.IsType<FormatException>(exception.InnerException);
        Assert.Contains("threw System.FormatException: the real failure", exception.Message);
        Assert.Contains("could not be rebuilt", exception.Message);
        Assert.Contains("System.InvalidOperationException: list is empty", exception.Message);
        Assert.Contains("Replay = Replay.Parse(\"8:0\")", exception.Message);
    }

    [Fact]
    public void Check_WhenCancelledWhileRebuildingTheCounterexample_ShouldPropagateTheCancellation()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var checkedOnce = false;

        var property = Property.ForAll(
            Generate.From(_ =>
            {
                if (checkedOnce)
                {
                    cancellation.Cancel();
                    cancellation.Token.ThrowIfCancellationRequested();
                }

                return 0;
            }),
            _ =>
            {
                checkedOnce = true;
                return false;
            });

        // Act
        void Act() => property.Check(cancellationToken: cancellation.Token);

        // Assert
        Assert.Throws<OperationCanceledException>(Act);
    }

    private sealed class MultiLineValue
    {
        public override string ToString() => "first line" + Environment.NewLine + "second line";
    }

    [Fact]
    public void Report_WithMultiLineCounterexample_ShouldIndentItsContinuationLines()
    {
        // Arrange
        var property = Property.ForAll(Generate.Constant(new MultiLineValue()), static void (_) =>
            throw new InvalidOperationException("expected one" + Environment.NewLine + "actual two"));

        // Act
        var report = property.Check(new CheckOptions { Seed = 3 }).ToString();

        // Assert
        Assert.Contains("  Minimal counterexample: first line" + Environment.NewLine + "    second line", report);
        Assert.Contains("    threw System.InvalidOperationException: expected one" + Environment.NewLine + "    actual two", report);
    }
}
