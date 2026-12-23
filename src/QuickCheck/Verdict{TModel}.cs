using System.Text;

namespace QuickCheck;

/// <summary>
/// Represents what <see cref="StateSpace.Explore"/> established about an invariant:
/// <see cref="Proved"/>, <see cref="Bounded"/> or <see cref="Violated"/>.
/// </summary>
/// <typeparam name="TModel">The type of the model that was explored.</typeparam>
public abstract class Verdict<TModel>
    where TModel : notnull
{
    private Verdict(int statesExplored) => StatesExplored = statesExplored;

    /// <summary>
    /// Gets the number of distinct states the invariant was checked in, including the initial one.
    /// </summary>
    /// <remarks>
    /// A smaller number than expected can mean that a command is missing or a precondition is too
    /// strict, which makes a proof cover less than intended.
    /// </remarks>
    public int StatesExplored { get; }

    /// <summary>
    /// Throws a <see cref="PropertyFailedException"/> unless this verdict is <see cref="Proved"/>.
    /// </summary>
    /// <exception cref="PropertyFailedException">
    /// This verdict is <see cref="Bounded"/> or <see cref="Violated"/>.
    /// </exception>
    public void ThrowIfNotProved()
    {
        if (this is not Proved)
        {
            throw new PropertyFailedException(ToString(), (this as Violated)?.Exception);
        }
    }

    /// <summary>Returns a report of the exploration.</summary>
    /// <returns>A human-readable report, including the path to any violation.</returns>
    public abstract override string ToString();

    /// <summary>
    /// The invariant holds in every state the model can reach through the commands listed for it.
    /// </summary>
    public sealed class Proved : Verdict<TModel>
    {
        internal Proved(int statesExplored)
            : base(statesExplored)
        {
        }

        /// <inheritdoc/>
        public override string ToString() =>
            $"Proved: the invariant holds in every reachable state (states explored: {StatesExplored}).";
    }

    /// <summary>
    /// The invariant held in every state explored, but the limit was reached with more states left.
    /// This is not a proof.
    /// </summary>
    public sealed class Bounded : Verdict<TModel>
    {
        internal Bounded(int statesExplored)
            : base(statesExplored)
        {
        }

        /// <inheritdoc/>
        public override string ToString() =>
            $"Not proved: the limit was reached with more states left (states explored: {StatesExplored}). "
                + "Raise maxStates, reduce the model, or check that equal states compare equal.";
    }

    /// <summary>The invariant does not hold in a reachable state.</summary>
    public sealed class Violated : Verdict<TModel>
    {
        private readonly IReadOnlyList<TModel> _models;

        internal Violated(
            int statesExplored,
            IReadOnlyList<IModelCommand<TModel>> commands,
            IReadOnlyList<TModel> models,
            Exception? exception)
            : base(statesExplored)
        {
            Commands = commands;
            _models = models;
            Exception = exception;
        }

        /// <summary>
        /// Gets the commands that lead from the initial model to <see cref="Model"/>, which is empty
        /// if the initial model violates the invariant. No shorter sequence reaches a violation.
        /// </summary>
        public IReadOnlyList<IModelCommand<TModel>> Commands { get; }

        /// <summary>Gets the state in which the invariant does not hold.</summary>
        public TModel Model => _models[^1];

        /// <summary>
        /// Gets the exception the invariant threw, or <see langword="null"/> if it returned
        /// <see langword="false"/>.
        /// </summary>
        public Exception? Exception { get; }

        /// <inheritdoc/>
        public override string ToString()
        {
            var report = new StringBuilder();
            report.Append($"Violated after {Commands.Count} commands (states explored: {StatesExplored}).");
            report.AppendLine();
            report.Append("  Initial model: ").Append(ValueFormatter.Format(_models[0]));

            for (var i = 0; i < Commands.Count; i++)
            {
                report.AppendLine();
                report.Append($"  {i + 1}. ").Append(ValueFormatter.Format(Commands[i]));
                report.AppendLine();
                report.Append("     -> ").Append(ValueFormatter.Format(_models[i + 1]));
            }

            if (Exception is not null)
            {
                report.AppendLine();
                report.Append($"  threw {Exception.GetType()}: ");
                report.AppendJoin(
                    Environment.NewLine + "  ", ValueFormatter.SafeMessage(Exception).ReplaceLineEndings("\n").Split('\n'));
            }

            return report.ToString();
        }
    }
}
