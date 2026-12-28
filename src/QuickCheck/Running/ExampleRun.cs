using System.Diagnostics;
using QuickCheck.Choices;

namespace QuickCheck.Running;

internal static class ExampleRun
{
    /// <summary>
    /// Generates one example and runs <paramref name="body"/> on it.
    /// </summary>
    /// <remarks>
    /// The generator and the body do not receive <paramref name="cancellationToken"/>. An
    /// <see cref="OperationCanceledException"/> from either propagates if the token is cancelled.
    /// Otherwise the run records it like any other exception.
    /// </remarks>
    public static async ValueTask<ExampleRun<T>> ExecuteAsync<T>(
        ChoiceSource source,
        Generator<T> generator,
        Func<T, ValueTask<bool>> body,
        CancellationToken cancellationToken,
        RunDiagnostics? diagnostics = null)
    {
        T value;

        using (diagnostics?.BeginGeneration())
        {
            try
            {
                value = source.Draw(generator);
            }
            catch (DiscardException discard)
            {
                diagnostics?.DiscardGeneration(discard.Reason);
                return new ExampleRun<T>.Discarded { Choices = source.Recorded };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                return new ExampleRun<T>.GenerationFailed { Choices = source.Recorded, Exception = exception };
            }
        }

        BodyOutcome outcome;
        using (diagnostics?.BeginBody(value))
        {
            outcome = await ExecuteAsync(value, body, cancellationToken).ConfigureAwait(false);
        }

        diagnostics?.RecordBody(outcome);

        return outcome switch
        {
            BodyOutcome.Passed passed => new ExampleRun<T>.Passed
            {
                Choices = source.Recorded,
                Statistics = passed.Statistics
            },
            BodyOutcome.Discarded => new ExampleRun<T>.Discarded { Choices = source.Recorded },
            BodyOutcome.Failed failed => new ExampleRun<T>.Failed
            {
                Choices = source.Recorded,
                Value = value,
                Spans = source.Spans,
                Exception = failed.Exception,
                Step = failed.Step
            },
            _ => throw new UnreachableException()
        };
    }

    public static async ValueTask<BodyOutcome> ExecuteAsync<T>(
        T value,
        Func<T, ValueTask<bool>> body,
        CancellationToken cancellationToken)
    {
        var scope = new ExampleScope();

        try
        {
            bool holds;
            Property.CurrentExample.Value = scope;

            try
            {
                holds = await body(value).ConfigureAwait(false);
            }
            finally
            {
                Property.CurrentExample.Value = null;
            }

            if (!holds)
            {
                return new BodyOutcome.Failed { Exception = null, Step = null };
            }

            return scope.Statistics is { } statistics
                ? new BodyOutcome.Passed { Statistics = statistics }
                : BodyOutcome.Passed.Empty;
        }
        catch (DiscardException discard)
        {
            return new BodyOutcome.Discarded(discard.Reason);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return new BodyOutcome.Failed { Exception = exception, Step = scope.FailingStepOf(exception) };
        }
    }
}
