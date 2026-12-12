namespace QuickCheck.Tests;

public sealed class ReplayPropertyTests
{
    private sealed record Example(int Bound, Dictionary<int, List<int?>> Entries, HashSet<int> Keys);

    [Theory]
    [InlineData(0, 1000)]
    [InlineData(1, 1000)]
    [InlineData(80, 0)]
    [InlineData(80, 12)]
    [InlineData(80, 1000)]
    public async Task Check_WithDependentCollections_ShouldReproduceFailures(int attempts, int work)
    {
        var generator =
            from bound in Generate.Between(0, 12)
            let keys = Generate.Between(0, bound)
            let values = keys.Where(x => x % 2 == 0).Nullable().List(1, 4)
            from entries in Generate.Dictionary(keys, values, 1, 5)
            from set in keys.HashSet(1, 5)
            select new Example(bound, entries, set);

        var shrank = false;
        var reachedWorkLimit = false;
        var random = new Random(173);
        for (var i = 0; i < 16; i++)
        {
            var seed = (ulong)random.NextInt64();
            var threshold = random.Next(2, 10);
            var options = new CheckOptions { Seed = seed, RunCount = 32, MaxShrinkAttempts = attempts, MaxShrinkWork = work };
            var samples = generator.Sample(options.RunCount, seed);
            var run = Enumerable.Range(0, samples.Count).First(j => samples[j].Bound == 0 || samples[j].Bound >= threshold);
            var observed = new List<Example>();

            bool Test(Example example)
            {
                observed.Add(example);
                Property.Classify(example.Bound % 2 == 0, "even");
                // A shrink to zero changes the kind of failure.
                if (example.Bound == 0)
                {
                    throw new InvalidOperationException();
                }

                return example.Bound < threshold;
            }

            var property = Property.ForAll(generator, Test);
            var asyncProperty = Property.ForAll(generator, x => Task.FromResult(Test(x)));
            var result = property.Check(options);
            Assert.True(result.IsFalsified);
            Assert.Equal(new Replay(seed, run), result.Replay);
            Assert.Equivalent(samples[run], result.Original!.Value, strict: true);
            Assert.Equal(run, result.TestsRun);
            Assert.InRange(result.ShrinkAttempts, 0, attempts);
            Assert.InRange(result.Shrinks, 0, result.ShrinkAttempts);
            shrank |= result.Shrinks > 0;
            reachedWorkLimit |= result.ShrinkLimit == ShrinkLimit.Work;
            if (work == 0)
            {
                Assert.Equal(0, result.ShrinkAttempts);
            }

            var asyncResult = await asyncProperty.CheckAsync(options);
            Assert.Equal(result.Statistics.Labels, asyncResult.Statistics.Labels);
            Assert.Equal(run, asyncResult.TestsRun);

            // Only the replay token should determine which example runs.
            var replay = options with { Seed = seed + 1, Replay = Replay.Parse(result.Replay!.Value.ToString()) };
            var replayed = property.Check(replay);
            var asyncReplayed = await asyncProperty.CheckAsync(replay);
            Assert.Equal(0, replayed.TestsRun);
            Assert.Equal(0, asyncReplayed.TestsRun);

            foreach (var check in new[] { result, asyncResult, replayed, asyncReplayed })
            {
                Assert.True(check.IsFalsified);
                Assert.Equal(result.Replay, check.Replay);
                Assert.Equivalent(samples[run], check.Original!.Value, strict: true);
                Assert.Equivalent(result.Minimal!.Value, check.Minimal!.Value, strict: true);
                Assert.Equal(result.ShrinkAttempts, check.ShrinkAttempts);
                Assert.Equal(result.Shrinks, check.Shrinks);
                Assert.Equal(result.ShrinkLimit, check.ShrinkLimit);
                if (samples[run].Bound == 0)
                {
                    Assert.IsType<InvalidOperationException>(check.Minimal.Exception);
                    Assert.Equal(0, check.Minimal.Value.Bound);
                }
                else
                {
                    Assert.Null(check.Minimal.Exception);
                    Assert.True(check.Minimal.Value.Bound >= threshold);
                }
            }

            // Check outside the body so a broken invariant cannot be hidden as a rejected shrink.
            Assert.All(observed, AssertValid);
        }

        if (attempts > 1 && work > 0)
        {
            Assert.True(shrank);
        }

        if (work == 12)
        {
            Assert.True(reachedWorkLimit);
        }
    }

    private static void AssertValid(Example example)
    {
        Assert.InRange(example.Bound, 0, 12);
        var maxCount = Math.Min(5, example.Bound + 1);
        Assert.InRange(example.Keys.Count, 1, maxCount);
        Assert.InRange(example.Entries.Count, 1, maxCount);
        Assert.All(example.Keys.Concat(example.Entries.Keys), key => Assert.InRange(key, 0, example.Bound));
        foreach (var list in example.Entries.Values)
        {
            Assert.InRange(list.Count, 1, 4);
            foreach (var value in list.OfType<int>())
            {
                Assert.InRange(value, 0, example.Bound);
                Assert.Equal(0, value % 2);
            }
        }
    }
}
