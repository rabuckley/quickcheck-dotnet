namespace QuickCheck;

/// <summary>
/// Provides exhaustive exploration of the states a model can reach.
/// </summary>
public static class StateSpace
{
    /// <summary>
    /// Checks an invariant in every state that commands can reach from an initial model.
    /// </summary>
    /// <typeparam name="TModel">The type of the model. Its values must be immutable.</typeparam>
    /// <param name="initialModel">The model state to explore from.</param>
    /// <param name="commands">
    /// The function that returns every command to try in a model state. A command whose
    /// <see cref="IModelCommand{TModel}.Precondition"/> is <see langword="false"/> is skipped, and
    /// a state with no commands ends that path.
    /// </param>
    /// <param name="invariant">
    /// The condition that must hold in every state, including <paramref name="initialModel"/>.
    /// Returning <see langword="false"/> or throwing an exception is a violation.
    /// </param>
    /// <param name="maxStates">
    /// The inclusive upper bound of the number of distinct states to check. The default is 100,000.
    /// </param>
    /// <param name="comparer">
    /// The comparer that decides whether two states are the same, or <see langword="null"/> to use
    /// the default comparer. It must be supplied when <typeparamref name="TModel"/> is a reference
    /// type that does not implement <see cref="IEquatable{T}"/>.
    /// </param>
    /// <param name="cancellationToken">The token that aborts the exploration.</param>
    /// <returns>
    /// <see cref="Verdict{TModel}.Proved"/> if the invariant holds in every reachable state,
    /// <see cref="Verdict{TModel}.Violated"/> with a shortest sequence of commands that breaks it, or
    /// <see cref="Verdict{TModel}.Bounded"/> if <paramref name="maxStates"/> was reached first.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The verdict is about the model and the commands listed for it, not about the system they
    /// describe. A command that <paramref name="commands"/> leaves out is not considered.
    /// </para>
    /// <para>
    /// States are compared to recognise those already visited, so
    /// <see cref="IModelCommand{TModel}.Update"/> must return a new model and leave its argument
    /// unchanged, and must return equal models for equal arguments. A change in place that alters
    /// the model's hash code is reported as an error. A change inside a collection the model holds
    /// usually does not alter it, cannot be detected, and can hide reachable states from a
    /// <see cref="Verdict{TModel}.Proved"/> verdict.
    /// </para>
    /// <para>
    /// A record compares a member such as <see cref="List{T}"/> by reference, so equal contents
    /// count as different states and exploration may only end at <paramref name="maxStates"/>.
    /// Supply a <paramref name="comparer"/> that compares the contents.
    /// </para>
    /// <para>
    /// An exception from <paramref name="commands"/>, a precondition or an update propagates.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="initialModel"/>, <paramref name="commands"/> or <paramref name="invariant"/>
    /// is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxStates"/> is less than 1.</exception>
    /// <exception cref="ArgumentException">
    /// <typeparamref name="TModel"/> is a reference type that does not implement
    /// <see cref="IEquatable{T}"/>, and <paramref name="comparer"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A command changed the model in place, or <paramref name="commands"/>, one of its commands or
    /// an updated model was <see langword="null"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> was cancelled.
    /// </exception>
    public static Verdict<TModel> Explore<TModel>(
        TModel initialModel,
        Func<TModel, IEnumerable<IModelCommand<TModel>>> commands,
        Func<TModel, bool> invariant,
        int maxStates = 100_000,
        IEqualityComparer<TModel>? comparer = null,
        CancellationToken cancellationToken = default)
        where TModel : notnull
    {
        ArgumentNullException.ThrowIfNull(initialModel);
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(invariant);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxStates, 1);

        // Under reference equality a model changed in place is always "already visited", which
        // would end the search at once and report a proof.
        if (comparer is null && !typeof(TModel).IsValueType && initialModel is not IEquatable<TModel>)
        {
            throw new ArgumentException(
                $"{typeof(TModel)} does not implement IEquatable<T>, so equal states cannot be recognised. "
                    + "Use a record, or supply a comparer.",
                nameof(initialModel));
        }

        comparer ??= EqualityComparer<TModel>.Default;
        cancellationToken.ThrowIfCancellationRequested();

        var initial = new Node<TModel>(initialModel, Previous: null, Command: null);

        if (!Holds(invariant, initialModel, cancellationToken, out var exception))
        {
            return Violation(initial, statesExplored: 1, exception);
        }

        var visited = new HashSet<TModel>(comparer) { initialModel };
        var pending = new Queue<Node<TModel>>([initial]);

        while (pending.TryDequeue(out var node))
        {
            var model = node.Model;
            var hashCode = comparer.GetHashCode(model);
            var candidates = commands(model)
                ?? throw new InvalidOperationException("The commands function returned null.");

            foreach (var command in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (command is null)
                {
                    throw new InvalidOperationException("The commands function returned a null command.");
                }

                if (!command.Precondition(model))
                {
                    continue;
                }

                var next = command.Update(model);

                if (next is null)
                {
                    throw new InvalidOperationException(
                        $"{ValueFormatter.Format(command)} updated the model to null.");
                }

                if (comparer.GetHashCode(model) != hashCode)
                {
                    throw new InvalidOperationException(
                        $"{ValueFormatter.Format(command)} changed the model in place. "
                            + "Exploration needs Update to return a new model.");
                }

                if (visited.Contains(next))
                {
                    continue;
                }

                if (visited.Count == maxStates)
                {
                    return new Verdict<TModel>.Bounded(maxStates);
                }

                visited.Add(next);
                var reached = new Node<TModel>(next, node, command);

                // States are discovered in order of distance from the initial model, so checking
                // them here finds a shortest violation and leaves no counted state unchecked.
                if (!Holds(invariant, next, cancellationToken, out exception))
                {
                    return Violation(reached, visited.Count, exception);
                }

                pending.Enqueue(reached);
            }
        }

        return new Verdict<TModel>.Proved(visited.Count);
    }

    private static bool Holds<TModel>(
        Func<TModel, bool> invariant, TModel model, CancellationToken cancellationToken, out Exception? exception)
    {
        exception = null;

        try
        {
            return invariant(model);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception thrown)
        {
            exception = thrown;
            return false;
        }
    }

    private static Verdict<TModel>.Violated Violation<TModel>(
        Node<TModel> violating, int statesExplored, Exception? exception)
        where TModel : notnull
    {
        var commands = new List<IModelCommand<TModel>>();
        var models = new List<TModel>();

        for (var node = violating; node is not null; node = node.Previous)
        {
            models.Add(node.Model);

            if (node.Command is not null)
            {
                commands.Add(node.Command);
            }
        }

        commands.Reverse();
        models.Reverse();

        return new Verdict<TModel>.Violated(statesExplored, commands.AsReadOnly(), models.AsReadOnly(), exception);
    }

    private sealed record Node<TModel>(TModel Model, Node<TModel>? Previous, IModelCommand<TModel>? Command);
}
