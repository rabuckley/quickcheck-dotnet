using Xunit;
using Xunit.Sdk;
using Xunit.v3;

namespace QuickCheck.Xunit;

internal sealed class PropertyTestRunner : XunitTestRunnerBase<PropertyTestRunner.Context, IXunitTest>
{
    public static PropertyTestRunner Instance { get; } = new();

    public async ValueTask<RunSummary> Run(
        IXunitTest test,
        IMessageBus messageBus,
        object?[] constructorArguments,
        ExplicitOption explicitOption,
        ExceptionAggregator aggregator,
        CancellationTokenSource cancellationTokenSource,
        ParallelMode parallelMode,
        ExecutionScheduler scheduler,
        IReadOnlyCollection<IBeforeAfterTestAttribute> beforeAfterAttributes,
        FixtureMappingManager caseFixtureMappings)
    {
        await using var context = new Context(
            test, explicitOption, messageBus, aggregator, cancellationTokenSource, parallelMode, scheduler,
            beforeAfterAttributes, constructorArguments, caseFixtureMappings);
        await context.InitializeAsync().ConfigureAwait(false);

        return await Run(context).ConfigureAwait(false);
    }

    internal sealed class Context(
        IXunitTest test,
        ExplicitOption explicitOption,
        IMessageBus messageBus,
        ExceptionAggregator aggregator,
        CancellationTokenSource cancellationTokenSource,
        ParallelMode parallelMode,
        ExecutionScheduler scheduler,
        IReadOnlyCollection<IBeforeAfterTestAttribute> beforeAfterTestAttributes,
        object?[] constructorArguments,
        FixtureMappingManager caseFixtureMappings)
        : XunitTestRunnerContext(
            test, explicitOption, messageBus, aggregator, cancellationTokenSource, parallelMode, scheduler,
            beforeAfterTestAttributes, constructorArguments, caseFixtureMappings)
    {
        // xUnit checks the argument count before InvokeTestMethod, but QuickCheck supplies the arguments.
        public override ValueTask<TimeSpan> InvokeTest(object? testClassInstance) =>
            ExecutionTimer.MeasureAsync(() => Aggregator.RunAsync(async () =>
            {
                var testCase = Test.TestCase as PropertyTestCase
                    ?? throw new InvalidOperationException(
                        $"{nameof(PropertyTestRunner)} can only run {nameof(PropertyTestCase)}s.");

                if (testCase.Error is { } error)
                {
                    throw new TestPipelineException(error);
                }

                var propertyMethod = PropertyMethod.Create(Method, testCase.Definition);
                var output = TestContext.Current.TestOutputHelper;

                if (output is not null)
                {
                    foreach (var note in propertyMethod.DerivationNotes)
                    {
                        output.WriteLine(note);
                    }
                }

                var result = await propertyMethod
                    .CheckAsync(testClassInstance, TestContext.Current.CancellationToken)
                    .ConfigureAwait(false);
                var replayHint = result.Replay is { } replay ? $"[Property(Replay = \"{replay}\")]" : null;

                if (replayHint is not null && ExplicitExamples.AreDefined(Method))
                {
                    replayHint += " (temporarily remove any [Example] and [MemberExample] attributes)";
                }

                if (result.Outcome is PropertyOutcome.Passed)
                {
                    output?.WriteLine(result.ToString(replayHint));
                }

                result.ThrowIfFailed(replayHint);
            }));
    }
}
