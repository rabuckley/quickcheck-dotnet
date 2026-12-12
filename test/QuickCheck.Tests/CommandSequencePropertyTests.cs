namespace QuickCheck.Tests;

public sealed class CommandSequencePropertyTests
{
    private sealed record Step(bool Push, int Capacity) : ICommand<int, List<int>>, IAsyncCommand<int, List<int>>
    {
        public bool Precondition(int model) => Push ? model < Capacity : model > 0;

        public int Update(int model) => Push ? model + 1 : model - 1;

        public void Run(int model, List<int> system) => system.Add(model);

        public async Task RunAsync(int model, List<int> system)
        {
            await Task.Yield();
            system.Add(model);
        }
    }

    [Fact]
    public async Task Shrinking_BoundedStack_ShouldPreserveLegalTransitionsAndExecutionOrder()
    {
        var shortened = false;
        var random = new Random(813);
        for (var i = 0; i < 24; i++)
        {
            var capacity = random.Next(1, 6);
            var length = random.Next(6, 20);
            var threshold = random.Next(2, length);
            var options = new CheckOptions { Seed = (ulong)random.NextInt64(), MaxShrinkAttempts = 100 };
            var steps = Generate.Boolean().Select(push => new Step(push, capacity));
            var sync = Generate.CommandSequence<int, List<int>>(
                () => 0, _ => steps.Select(step => (ICommand<int, List<int>>)step), length);
            var asyncSequences = Generate.AsyncCommandSequence<int, List<int>>(
                () => 0, _ => steps.Select(step => (IAsyncCommand<int, List<int>>)step), length);

            // The shrinker can reject a throwing candidate as a different failure.
            var executionErrors = new List<Exception>();
            var observed = new List<(Step[] Steps, List<int> Trace, int Final)>();
            var result = Property.ForAll(sync, sequence =>
            {
                var trace = new List<int>();
                try
                {
                    observed.Add((sequence.Commands.Cast<Step>().ToArray(), trace, sequence.Run(trace)));
                }
                catch (Exception error)
                {
                    executionErrors.Add(error);
                    throw;
                }

                return sequence.Commands.Count < threshold;
            }).Check(options);

            var asyncResult = await Property.ForAll(asyncSequences, async sequence =>
            {
                var trace = new List<int>();
                try
                {
                    observed.Add((sequence.Commands.Cast<Step>().ToArray(), trace, await sequence.RunAsync(trace)));
                }
                catch (Exception error)
                {
                    executionErrors.Add(error);
                    throw;
                }

                return sequence.Commands.Count < threshold;
            }).CheckAsync(options);

            Assert.Empty(executionErrors);
            Assert.True(result.IsFalsified);
            Assert.True(asyncResult.IsFalsified);
            Assert.Null(result.Minimal!.Exception);
            Assert.Null(asyncResult.Minimal!.Exception);
            Assert.Equal(result.Replay, asyncResult.Replay);
            Assert.Equal(result.Original!.Value.Commands.Cast<Step>(), asyncResult.Original!.Value.Commands.Cast<Step>());
            Assert.Equal(result.Minimal.Value.Commands.Cast<Step>(), asyncResult.Minimal.Value.Commands.Cast<Step>());
            shortened |= result.Minimal.Value.Commands.Count < result.Original.Value.Commands.Count;
            Assert.InRange(result.Minimal.Value.Commands.Count, threshold, length);

            foreach (var (commands, trace, final) in observed)
            {
                var stack = new Stack<int>();
                Assert.Equal(commands.Length, trace.Count);
                for (var j = 0; j < commands.Length; j++)
                {
                    Assert.Equal(stack.Count, trace[j]);
                    if (commands[j].Push)
                    {
                        Assert.True(stack.Count < capacity);
                        stack.Push(j);
                    }
                    else
                    {
                        Assert.True(stack.TryPop(out _));
                    }
                }

                Assert.Equal(stack.Count, final);
            }
        }

        Assert.True(shortened);
    }
}
