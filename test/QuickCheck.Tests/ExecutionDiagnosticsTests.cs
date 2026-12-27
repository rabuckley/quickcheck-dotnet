using QuickCheck.Running;

namespace QuickCheck.Tests;

public sealed class ExecutionDiagnosticsTests
{
    private static readonly CheckOptions Timed = new() { Seed = 42, RunCount = 1, Diagnostics = true, MeasureTime = true };

    private sealed class ManualClock(long frequency = 1) : TimeProvider
    {
        private long _timestamp;

        public int Reads { get; private set; }

        public override long TimestampFrequency => frequency;

        public override long GetTimestamp()
        {
            Reads++;
            return _timestamp;
        }

        public void Advance(int units) => _timestamp += units;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Check_WithoutTiming_ShouldReadTheClockOnlyForMinDuration(bool diagnostics)
    {
        var clock = new ManualClock();
        var runner = new PropertyRunner<int>(Generate.Integer<int>(), static _ => ValueTask.FromResult(true), clock);

        var result = runner.Check(new CheckOptions { Diagnostics = diagnostics }, [], CancellationToken.None);

        Assert.Equal(2, clock.Reads);
        Assert.Equal(diagnostics, result.Diagnostics is not null);
        Assert.Null(result.Diagnostics?.Timings);
    }

    [Fact]
    public void Check_WhenEachBodyTakesHalfATick_ShouldPreserveTheTotal()
    {
        var clock = new ManualClock(2 * TimeSpan.TicksPerSecond);
        var runner = new PropertyRunner<int>(Generate.Constant(0), _ =>
        {
            clock.Advance(1);
            return ValueTask.FromResult(true);
        }, clock);

        var result = runner.Check(Timed with { RunCount = 10 }, [], CancellationToken.None);

        Assert.Equal(TimeSpan.FromTicks(5), result.Diagnostics!.Timings!.Body);
    }

    [Fact]
    public void Check_WhenAPhaseTakesOneTick_ShouldNotReportZero()
    {
        var clock = new ManualClock(TimeSpan.TicksPerSecond);
        var runner = new PropertyRunner<int>(Generate.Constant(0), _ =>
        {
            clock.Advance(1);
            return ValueTask.FromResult(true);
        }, clock);

        var result = runner.Check(Timed, [-1], CancellationToken.None);

        Assert.Contains("Pinned examples 0.0001 ms", result.ToString());
    }

    [Fact]
    public async Task CheckAsync_ShouldCountWholeAttemptsAndTimeBothSuccessfulAndDiscardedWork()
    {
        var clock = new ManualClock();
        var candidates = 0;
        var generator = Generate.From(_ =>
        {
            clock.Advance(1);
            return ++candidates;
        }).Where(static value => value > 10);

        var runner = new PropertyRunner<int>(generator, async value =>
        {
            clock.Advance(2);
            await Task.Yield();
            clock.Advance(3);
            Property.Assume(value != 11);
            return true;
        }, clock);

        var result = await runner.CheckAsync(Timed with { RunCount = 3 }, [-1], TestContext.Current.CancellationToken);

        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.Equal(2, result.Discards);
        var diagnostics = result.Diagnostics!;
        Assert.Equal(3, diagnostics.FreshPasses);
        Assert.Equal(5, diagnostics.FreshAttempts);
        Assert.Equal(1, diagnostics.GenerationDiscards[DiscardReason.Filter]);
        Assert.Equal(1, diagnostics.BodyDiscards[DiscardReason.Assumption]);
        var input = Assert.Single(diagnostics.Inputs);
        Assert.Equal(1, input.DiscardedObservedCount);
        Assert.Equal(12, input.Distribution.Minimum);
        var timings = diagnostics.Timings!;
        Assert.Equal(TimeSpan.FromSeconds(14), timings.Generation);
        Assert.Equal(TimeSpan.FromSeconds(20), timings.Body);
        Assert.Equal(TimeSpan.FromSeconds(5), timings.PinnedExamples);
        Assert.Equal(TimeSpan.Zero, timings.Shrinking);
        var report = result.ToString();
        Assert.Contains("1.667 attempts per fresh pass", report);
        Assert.Contains("Per fresh pass: generation 4666.666667 ms, body 6666.666667 ms", report);
    }

    [Fact]
    public void Check_WithOnlyTiming_ShouldCountDiscardsAndTheFailedDrawWithoutInspectingInputs()
    {
        var clock = new ManualClock();
        var attempts = 0;
        var generator = Generate.From<int>(_ =>
        {
            clock.Advance(2);
            Property.Assume(++attempts > 1);
            throw new InvalidOperationException();
        });
        var runner = new PropertyRunner<int>(generator, static _ => ValueTask.FromResult(true), clock);

        var result = runner.Check(Timed with { Diagnostics = false }, [], CancellationToken.None);

        Assert.True(result.IsGenerationFailed);
        Assert.DoesNotContain("per fresh pass", result.ToString(), StringComparison.OrdinalIgnoreCase);
        var diagnostics = result.Diagnostics!;
        Assert.Empty(diagnostics.Inputs);
        Assert.Equal(1, diagnostics.GenerationDiscards[DiscardReason.Assumption]);
        Assert.Empty(diagnostics.BodyDiscards);
        Assert.Equal(TimeSpan.FromSeconds(4), diagnostics.Timings!.Generation);
        Assert.Equal(TimeSpan.Zero, diagnostics.Timings.Body);
    }

    [Fact]
    public void Check_ShouldSeparateRetriesReplayShrinkingAndRebuildingFromFreshAttempts()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var clock = new ManualClock();
            var runner = new PropertyRunner<int>(Generate.From(source =>
            {
                clock.Advance(2);
                return (int)source.NextChoice(1000);
            }), value =>
            {
                clock.Advance(3);
                Property.Assume(value != 0);
                return ValueTask.FromResult(false);
            }, clock);
            var options = Timed with { FailureStore = new FailureStore(directory.FullName, "timings") };

            var fresh = runner.Check(options, [], CancellationToken.None);
            var saved = runner.Check(options, [], CancellationToken.None);
            var replay = runner.Check(options with { Replay = fresh.Replay }, [], CancellationToken.None);

            Assert.True(fresh.IsFalsified);
            Assert.True(fresh.ShrinkAttempts > 0);
            foreach (var result in new[] { fresh, saved, replay })
            {
                Assert.Equal(fresh.ShrinkAttempts, result.ShrinkAttempts);
                Assert.Equal(fresh.ShrinkAttempts, result.ShrinkWork);
                var diagnostics = result.Diagnostics!;
                Assert.Empty(diagnostics.Inputs);
                Assert.Empty(diagnostics.BodyDiscards);
                var timings = diagnostics.Timings!;
                Assert.Equal(TimeSpan.FromSeconds(result.ShrinkAttempts * 5), timings.Shrinking);
                Assert.Equal(TimeSpan.FromSeconds(4), timings.Counterexamples);
                Assert.Equal(TimeSpan.FromSeconds(result == fresh ? 2 : 0), timings.Generation);
                Assert.Equal(TimeSpan.FromSeconds(result == fresh ? 3 : 0), timings.Body);
                Assert.Equal(TimeSpan.FromSeconds(result == saved ? 5 : 0), timings.SavedFailures);
                Assert.Equal(TimeSpan.FromSeconds(result == replay ? 5 : 0), timings.Replay);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Check_WithWorkLimit_ShouldReportAllChoicesConsumedIncludingPaddingAndOvershootByDefault()
    {
        var property = Property.ForAll(Generate.Boolean().List(8, 8), static _ => false);

        var result = property.Check(new CheckOptions { Seed = 42, MaxShrinkWork = 1 });

        Assert.Equal(ShrinkLimit.Work, result.ShrinkLimit);
        Assert.Equal(1, result.ShrinkAttempts);
        Assert.Equal(8, result.ShrinkWork);
    }

    [Fact]
    public void Check_WithDiagnostics_ShouldPreserveTheSeededSequenceCoverageAndShrinking()
    {
        var draws = new List<int>();
        var checks = new List<int>();
        var generator = Generate.Between(0, 1000).Select(value =>
        {
            draws.Add(value);
            return value;
        });
        var property = Property.ForAll(generator, value =>
        {
            checks.Add(value);
            Property.Assume(value >= 50);
            Property.Cover(value % 2 == 0, 20, "even");
            return value < 900;
        });
        var options = new CheckOptions { Seed = 21 };

        var baseline = property.Check(options);
        var expectedDraws = draws.ToArray();
        var expectedChecks = checks.ToArray();
        draws.Clear();
        checks.Clear();
        var result = property.Check(options with { Diagnostics = true, MeasureTime = true });

        Assert.True(result.IsFalsified);
        Assert.Equal(expectedDraws, draws);
        Assert.Equal(expectedChecks, checks);
        Assert.Equal(baseline.TestsRun, result.TestsRun);
        Assert.Equal(baseline.Discards, result.Discards);
        Assert.Equal(baseline.Statistics.Coverage, result.Statistics.Coverage);
        Assert.Equal(baseline.Replay, result.Replay);
        Assert.Equal(baseline.Minimal!.Value, result.Minimal.Value);
        Assert.Equal(baseline.ShrinkAttempts, result.ShrinkAttempts);
        Assert.Equal(baseline.Shrinks, result.Shrinks);
        Assert.Equal(baseline.ShrinkWork, result.ShrinkWork);
        Assert.Equal(result.TestsRun, Assert.Single(result.Diagnostics!.Inputs).Distribution.Count);
    }

    [Fact]
    public async Task CheckAsync_WithOverlappingChecksOfOneProperty_ShouldKeepObservationsLocal()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var property = Property.ForAll(Generate.Integer<int>(), async _ =>
        {
            await release.Task;
            Property.ForAll(Generate.Constant(0), static _ => true).Check(Timed);
        });

        var first = property.CheckAsync(Timed);
        var second = property.CheckAsync(Timed with { RunCount = 3 });
        release.SetResult();
        var results = await Task.WhenAll(first, second);

        foreach (var result in results)
        {
            result.ThrowIfFailed();
            Assert.Equal(result.TestsRun, Assert.Single(result.Diagnostics!.Inputs).Distribution.Count);
        }
    }

    [Fact]
    public async Task CheckAsync_WithCancellationInAnAwaitedBody_ShouldAbortTheCheck()
    {
        using var source = new CancellationTokenSource();
        var property = Property.ForAll(Generate.Integer<int>(), async _ =>
        {
            await Task.Yield();
            source.Cancel();
            source.Token.ThrowIfCancellationRequested();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => property.CheckAsync(Timed, source.Token));
    }
}
