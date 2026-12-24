using System.Runtime.CompilerServices;
using QuickCheck.Running;

namespace QuickCheck;

/// <summary>
/// Represents a sequence of commands generated against a model by
/// <see cref="Generate.CommandSequence{TModel, TSystem}"/>, ready to run against the system under
/// test.
/// </summary>
/// <typeparam name="TModel">The type of the model that stands in for the system during generation.</typeparam>
/// <typeparam name="TSystem">The type of the system under test.</typeparam>
public sealed class CommandSequence<TModel, TSystem> : ICommandSequence
{
    private readonly Func<TModel> _initialModel;

    internal CommandSequence(Func<TModel> initialModel, IReadOnlyList<ICommand<TModel, TSystem>> commands)
    {
        _initialModel = initialModel;
        Commands = commands;
    }

    /// <summary>
    /// Gets the commands in the order they were generated. Each satisfied its precondition in the
    /// model state that the commands before it produce.
    /// </summary>
    public IReadOnlyList<ICommand<TModel, TSystem>> Commands { get; }

    IReadOnlyList<object> ICommandSequence.Commands => Commands;

    /// <summary>
    /// Runs every command against the specified system, in order, advancing a fresh model beside
    /// it.
    /// </summary>
    /// <param name="system">The system under test.</param>
    /// <param name="invariant">
    /// An assertion over the model and the system that is checked before the first command and
    /// after each one, or <see langword="null"/> to check nothing between commands.
    /// </param>
    /// <returns>The model state after the last command.</returns>
    /// <remarks>
    /// The model starts as a new initial model from the sequence's factory. For each command,
    /// <see cref="ICommand{TModel, TSystem}.Run"/> is called with the model state before the
    /// command, then <see cref="IModelCommand{TModel}.Update"/> advances the model, then
    /// <paramref name="invariant"/> sees the state after it. An exception from a command or the
    /// invariant stops the sequence and propagates.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="system"/> is <see langword="null"/>.</exception>
    // NoOptimization stops the JIT from inlining a command or the invariant into this loop. Inlining
    // would remove the frame that FailureKey uses to tell failure sites apart.
    [MethodImpl(MethodImplOptions.NoOptimization)]
    public TModel Run(TSystem system, Action<TModel, TSystem>? invariant = null)
    {
        ArgumentNullException.ThrowIfNull(system);

        var model = _initialModel();
        object? step = invariant;

        try
        {
            invariant?.Invoke(model, system);

            foreach (var command in Commands)
            {
                step = command;
                command.Run(model, system);
                model = command.Update(model);

                step = invariant;
                invariant?.Invoke(model, system);
            }
        }
        catch (Exception exception) when (FailingStep.Record(exception, step))
        {
            throw;
        }

        return model;
    }

    /// <summary>Returns the commands, one per line.</summary>
    /// <returns>
    /// The commands as <see cref="ValueFormatter.Format(object?)"/> prints them, or <c>[]</c> when
    /// the sequence is empty.
    /// </returns>
    public override string ToString() => ValueFormatter.Format(this);
}
