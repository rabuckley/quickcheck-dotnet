using System.Diagnostics;
using QuickCheck.Running;

namespace QuickCheck.Tests;

public sealed class MinDurationTests
{
    private static readonly CheckOptions TwentySeconds = new()
    {
        Seed = 1,
        RunCount = 5,
        MinDuration = TimeSpan.FromSeconds(20)
    };

    /// <summary>A clock that moves only when a body says how long it took.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private long _seconds;

        public override long TimestampFrequency => 1;

        public override long GetTimestamp() => _seconds;

        public void Advance(int seconds) => _seconds += seconds;
    }

    private static PropertyResult<int> Check(
        Func<int, ManualClock, bool> body, CheckOptions options, params int[] examples)
    {
        var clock = new ManualClock();

        var runner = new PropertyRunner<int>(
            Generate.Between(0, 1000), value => ValueTask.FromResult(body(value, clock)), clock);

        return runner.Check(options, examples, CancellationToken.None);
    }

    [Theory]
    [InlineData(1, 20)]
    [InlineData(3, 7)]
    [InlineData(4, 5)]
    [InlineData(60, 5)]
    public void Check_WithMinDuration_ShouldPassOnceBothTheTimeIsUpAndRunCountIsReached(
        int secondsPerExample, int expectedTests)
    {
        // Act
        var result = Check(
            (_, clock) =>
            {
                clock.Advance(secondsPerExample);
                return true;
            },
            TwentySeconds);

        // Assert
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.Equal(expectedTests, result.TestsRun);
        Assert.Equal($"Passed {expectedTests} tests (seed 1).", result.ToString());
    }

    [Fact]
    public void Check_WithMinDuration_ShouldCheckMoreOfTheSequenceTheSeedFixes()
    {
        // Arrange
        var observed = new List<int>();

        // Act
        Check(
            (value, clock) =>
            {
                observed.Add(value);
                clock.Advance(1);
                return true;
            },
            TwentySeconds);

        // Assert
        Assert.Equal(Generate.Between(0, 1000).Sample(count: 20, seed: 1), observed);
    }

    [Fact]
    public void Check_WithFailureBeforeTheTimeIsUp_ShouldFinishShrinkingAndReplay()
    {
        // Arrange
        // Shrink candidates take a second each too, so they overrun the time.
        static bool Body(int value, ManualClock clock)
        {
            clock.Advance(1);
            return value < 900;
        }

        var options = TwentySeconds with { Seed = 21 };

        // Act
        var result = Check(Body, options);
        var replay = Check(Body, options with { Replay = result.Replay });

        // Assert
        Assert.Equal(12, result.TestsRun);
        Assert.Equal(new Replay(21, 12), result.Replay);
        Assert.True(result.TestsRun + result.ShrinkAttempts > 20);
        Assert.Equal(900, result.Minimal!.Value);
        Assert.Equal(900, replay.Minimal!.Value);
    }

    [Fact]
    public void Check_WithMinDurationAndASlowExplicitExample_ShouldStartTheTimeAfterIt()
    {
        // Act
        var result = Check(
            (value, clock) =>
            {
                clock.Advance(value == -1 ? 60 : 1);
                return true;
            },
            TwentySeconds,
            examples: -1);

        // Assert
        Assert.Equal(20, result.TestsRun);
        Assert.Equal(1, result.ExplicitExamplesRun);
    }

    [Fact]
    public void Check_WithASavedFailure_ShouldStartTheClockAfterRetryingIt()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var options = TwentySeconds with { FailureStore = new FailureStore(directory.FullName, "slow") };
            Check(static (_, _) => false, options);
            var calls = 0;

            var result = Check((_, clock) =>
            {
                clock.Advance(++calls == 1 ? 60 : 1);
                return true;
            }, options);

            Assert.Equal(21, calls);
            Assert.Equal(20, result.TestsRun);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Check_WithMinDurationAndDiscards_ShouldScaleTheDiscardBudgetWithPasses()
    {
        // Arrange
        var n = 0;

        // Act
        var result = Check(
            (_, clock) =>
            {
                Property.Assume(n++ % 2 == 0);
                clock.Advance(1);
                return true;
            },
            TwentySeconds with { MaxDiscardRatio = 2 });

        // Assert
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.Equal(20, result.TestsRun);
        Assert.Equal(19, result.Discards);
    }

    [Theory]
    [InlineData(true, PropertyOutcome.Passed, 150)]
    [InlineData(false, PropertyOutcome.InsufficientCoverage, 100)]
    public void Check_WithMinDurationAndConfidence_ShouldPassWhenTheTimeIsUpButFailWithoutWaiting(
        bool hit, PropertyOutcome expectedOutcome, int expectedTests)
    {
        // Act
        var result = Check(
            (_, clock) =>
            {
                Property.Cover(hit, 50, "hit");
                clock.Advance(1);
                return true;
            },
            new CheckOptions
            {
                Seed = 1,
                MinDuration = TimeSpan.FromSeconds(150),
                CoverageConfidence = Confidence.Default
            });

        // Assert
        Assert.Equal(expectedOutcome, result.Outcome);
        Assert.Equal(expectedTests, result.TestsRun);
    }

    [Theory]
    [InlineData(80, 200)]
    [InlineData(120, 200)]
    [InlineData(160, 150)]
    public void Check_WithARequirementStatedLate_ShouldPassOnlyOnceALookHasFoundItMet(
        int firstStated, int expectedTests)
    {
        // Arrange
        var n = 0;

        // Act
        var result = Check(
            (_, clock) =>
            {
                n++;
                Property.Cover(true, 50, "always");

                if (n >= firstStated)
                {
                    Property.Cover(true, 20, "late");
                }

                clock.Advance(1);
                return true;
            },
            new CheckOptions
            {
                Seed = 1,
                MinDuration = TimeSpan.FromSeconds(150),
                CoverageConfidence = Confidence.Default
            });

        // Assert
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.Equal(expectedTests, result.TestsRun);
        Assert.All(result.Statistics.Coverage, static requirement => Assert.True(requirement.IsMet));
    }

    [Fact]
    public async Task CheckAsync_WithMinDurationOnTheSystemClock_ShouldTakeAtLeastThatLong()
    {
        // Arrange
        var options = new CheckOptions { RunCount = 1, MinDuration = TimeSpan.FromMilliseconds(5) };

        var property = Property.ForAll(Generate.Integer<int>(), static async _ =>
        {
            await Task.Yield();
            return true;
        });

        // Act
        var started = Stopwatch.GetTimestamp();
        var result = await property.CheckAsync(options, TestContext.Current.CancellationToken);
        var elapsed = Stopwatch.GetElapsedTime(started);

        // Assert
        Assert.Equal(PropertyOutcome.Passed, result.Outcome);
        Assert.True(elapsed >= options.MinDuration);
    }

    [Fact]
    public void MinDuration_WithNegativeValue_ShouldThrowArgumentOutOfRangeException()
    {
        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(
            static () => new CheckOptions { MinDuration = TimeSpan.FromTicks(-1) });
    }
}
