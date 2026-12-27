namespace QuickCheck.Tests;

public sealed class FailureStoreTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

    public void Dispose() => _directory.Delete(recursive: true);

    private CheckOptions Options => new()
    {
        Seed = 1,
        RunCount = 3,
        FailureStore = new FailureStore(_directory.FullName, "orders/total/v1")
    };

    private string[] Files() => Directory.GetFiles(_directory.FullName, "*", SearchOption.AllDirectories);

    private string V1Directory => Path.Combine(_directory.FullName, "v1",
        "b611842908663425a5bd1689e1c51df51d4393aea4e55c2584a6bec3c8909dae");

    [Fact]
    public void Constructor_ShouldRequireADirectoryAndStablePropertyId()
    {
        Assert.Throws<ArgumentException>("directory", () => new FailureStore("", "id"));
        Assert.Throws<ArgumentException>("propertyId", () => new FailureStore(".", " "));
        Assert.Equal(Path.GetFullPath("."), new FailureStore(".", "id").DirectoryPath);
    }

    [Fact]
    public async Task CheckAsync_ShouldRetryAndShrinkTheOriginalFailureAfterPins()
    {
        var generator = Generate.Between(1, 10000);
        var first = Property.ForAll(generator, static _ => false).Check(Options);
        var seen = new List<int>();
        var property = Property.ForAll(generator, async value =>
        {
            await Task.Yield();
            seen.Add(value);
            return value <= 0;
        }).Example(-1);

        var result = await property.CheckAsync(Options with { Seed = 42 });

        Assert.True(first.IsFalsified);
        Assert.True(result.IsFalsified);
        Assert.Equal(-1, seen[0]);
        Assert.Equal(first.Original.Value, seen[1]);
        Assert.Equal(first.Minimal.Value, result.Minimal.Value);
        Assert.True(result.Shrinks > 0);
        Assert.Equal(first.Replay, result.Replay);
        Assert.Equal(first.Seed, result.Seed);
        Assert.Equal(0, result.TestsRun);
        Assert.Contains("saved example", result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Check_ShouldPreserveANonzeroRunIndexEvenWhenRunCountIsReduced()
    {
        var generator = Generate.Between(1, 10000);
        var target = generator.Sample(count: 3, seed: 1)[2];
        var property = Property.ForAll(generator, value => value != target);

        var first = property.Check(Options);
        var retry = property.Check(Options with { RunCount = 1, Seed = 42 });

        Assert.Equal(new Replay(1, 2), first.Replay);
        Assert.Equal(first.Replay, retry.Replay);
        Assert.True(retry.IsFalsified);
        Assert.Equal(target, retry.Original.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Check_ShouldForgetStaleFailuresWithoutAffectingFreshExamplesOrStatistics(bool discard)
    {
        var generator = Generate.Between(1, 10000);
        var first = Property.ForAll(generator, static _ => false).Check(Options);
        var seen = new List<int>();
        var property = Property.ForAll(generator, value =>
        {
            seen.Add(value);
            Property.Assume(!discard || seen.Count > 1);
            if (seen.Count == 1)
            {
                Property.Classify(true, "saved");
            }

            return true;
        });

        var result = property.Check(Options with { Seed = 42 });

        Assert.True(first.IsFalsified);
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.Equal(first.Original.Value, seen[0]);
        Assert.Equal(generator.Sample(3, seed: 42), seen[1..]);
        Assert.Equal(3, result.TestsRun);
        Assert.Equal(0, result.Discards);
        Assert.Empty(result.Statistics.Labels);
        Assert.Empty(Files());
    }

    [Fact]
    public void Check_ShouldRetryTheNextV1TokenAfterAStaleTokenPasses()
    {
        Directory.CreateDirectory(V1Directory);
        var second = Path.Combine(V1Directory, "2-3.replay");
        File.WriteAllText(second, "");
        File.WriteAllText(Path.Combine(V1Directory, "10-0.replay"), "");
        var calls = 0;
        var property = Property.ForAll(Generate.Constant(1), _ => ++calls == 1);

        var result = property.Check(Options);

        Assert.True(result.IsFalsified);
        Assert.Equal(new Replay(2, 3), result.Replay);
        Assert.Equal(0, result.TestsRun);
        Assert.Equal(second, Assert.Single(Files()));
    }

    [Fact]
    public void Check_ShouldKeepANonemptyFileThatReplacesAMarkerDuringReplay()
    {
        Property.ForAll(Generate.Constant(1), static _ => false).Check(Options);
        var marker = Assert.Single(Files());
        var calls = 0;
        var property = Property.ForAll(Generate.Constant(1), _ =>
        {
            if (++calls == 1)
            {
                File.Delete(marker);
                File.WriteAllText(marker, "replacement");
            }

            return true;
        });

        var result = property.Check(Options with { Seed = 42 });

        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.Equal(Options.RunCount + 1, calls);
        Assert.Equal("replacement", File.ReadAllText(marker));
    }

    [Fact]
    public void Check_ShouldReportAndRetainSavedTokensWhenGenerationThrows()
    {
        var error = new InvalidOperationException();
        var broken = Generate.Constant(1).Select(int (_) => throw error);
        var property = Property.ForAll(broken, static _ => true);

        var first = property.Check(Options);
        var result = property.Check(Options with { Seed = 10 });

        Assert.True(first.IsGenerationFailed);
        Assert.True(result.IsGenerationFailed);
        Assert.Same(error, result.GenerationException);
        Assert.Equal(first.Replay, result.Replay);
        Assert.Contains("saved example", result.ToString(), StringComparison.Ordinal);
        Assert.Contains(Assert.Single(Files()), result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Check_ShouldSaveTheOriginalFailureEvenWhenShrinkingIsCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var generator = Generate.Between(1, 10000);
        var calls = 0;
        var property = Property.ForAll(generator, _ =>
        {
            if (++calls == 2)
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
            }

            return false;
        });

        Assert.ThrowsAny<OperationCanceledException>(() => property.Check(Options, cancellation.Token));
        var retry = Property.ForAll(generator, static _ => false).Check(Options with { Seed = 42 });

        Assert.Equal(new Replay(1, 0), retry.Replay);
        Assert.True(retry.IsFalsified);
        Assert.Equal(Assert.Single(generator.Sample(1, seed: 1)), retry.Original.Value);
    }

    [Fact]
    public void Check_ShouldBypassTheStoreForReplayAndStopAtFailingPins()
    {
        var property = Property.ForAll(Generate.Constant(1), static _ => false);
        property.Check(Options);
        var original = Assert.Single(Files());
        var replay = new Replay(7, 42);

        var result = property.Check(Options with { Replay = replay });
        var pinned = property.Example(2).Check(Options with { Seed = 9 });

        Assert.Equal(replay, result.Replay);
        Assert.True(pinned.IsFalsified);
        Assert.True(pinned.Minimal.IsExplicit);
        Assert.Equal(original, Assert.Single(Files()));
    }

    [Fact]
    public void Check_ShouldIsolatePropertiesAndIgnoreCorruptOrUnknownEntries()
    {
        var property = Property.ForAll(Generate.Constant(1), static _ => false);
        property.Check(Options);
        var marker = Assert.Single(Files());
        var directory = Path.GetDirectoryName(marker)!;
        Assert.Equal(Path.Combine(V1Directory, "1-0.replay"), marker);
        Assert.Equal(0, new FileInfo(marker).Length);
        File.WriteAllText(marker, "corrupt");
        File.WriteAllText(Path.Combine(directory, "2--1.replay"), "");
        File.WriteAllText(Path.Combine(directory, "03-0.replay"), "");
        File.WriteAllText(Path.Combine(directory, "4-0.tmp"), "");

        var fresh = property.Check(Options with { Seed = 5 });
        var other = property.Check(Options with
        {
            Seed = 6,
            FailureStore = new FailureStore(_directory.FullName, "orders/total/v2")
        });

        Assert.Equal(new Replay(5, 0), fresh.Replay);
        Assert.Equal(new Replay(6, 0), other.Replay);
    }

    [Fact]
    public void Check_ShouldReportWriteErrorsWithoutMaskingTheFailure()
    {
        var path = Path.Combine(_directory.FullName, "file");
        File.WriteAllText(path, "untouched");
        var options = Options with { FailureStore = new FailureStore(path, "test") };

        var result = Property.ForAll(Generate.Constant(1), static _ => false).Check(options);

        Assert.True(result.IsFalsified);
        Assert.Equal(new Replay(1, 0), result.Replay);
        Assert.Contains("Could not save", result.ToString(), StringComparison.Ordinal);
        Assert.Contains(path, result.ToString(), StringComparison.Ordinal);
        Assert.Equal("untouched", File.ReadAllText(path));
    }

    [Fact]
    public async Task CheckAsync_ShouldKeepDistinctConcurrentFailuresAndRetryInOrdinalOrder()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var property = Property.ForAll(Generate.Constant(1), async _ =>
        {
            await release.Task;
            return false;
        });
        var checks = new ulong[] { 2, 10, 2 }
            .Select(seed => property.CheckAsync(Options with { Seed = seed }))
            .ToArray();
        release.SetResult();

        var results = await Task.WhenAll(checks);
        var retry = await property.CheckAsync(Options);

        Assert.All(results, result => Assert.DoesNotContain("Could not save", result.ToString(), StringComparison.Ordinal));
        Assert.Equal(2, Files().Length);
        Assert.Equal(new Replay(10, 0), retry.Replay);
    }
}
