using QuickCheck.Choices;
using QuickCheck.Running;

namespace QuickCheck;

/// <summary>
/// Represents a source of values of type <typeparamref name="T"/>, produced from a sequence of
/// recorded choices.
/// </summary>
/// <typeparam name="T">The type of value generated.</typeparam>
public abstract class Generator<T>
{
    /// <summary>
    /// When overridden in a derived class, produces one value by drawing choices from
    /// <paramref name="source"/>.
    /// </summary>
    /// <param name="source">The source of choices the value is produced from.</param>
    /// <returns>The generated value.</returns>
    /// <remarks>
    /// An implementation must be deterministic in the choices it draws: the same sequence of choices
    /// must yield an equal value, and all randomness must come from <paramref name="source"/>. Draw
    /// from a nested generator with <see cref="ChoiceSource.Draw{T}"/> rather than calling its
    /// <see cref="Generate"/> method directly, so that the shrinker can see the structure of the
    /// value. A generator instance is shared between runs and may be drawn from concurrently, for
    /// example by test classes running in parallel, so keep per-draw state in locals or on
    /// <paramref name="source"/> rather than in fields.
    /// </remarks>
    protected internal abstract T Generate(ChoiceSource source);

    /// <summary>
    /// Generates a number of sample values, for inspecting a generator's distribution during
    /// development.
    /// </summary>
    /// <param name="count">The number of values to generate. The default is 10.</param>
    /// <param name="seed">The seed to generate from; the same seed yields the same samples.</param>
    /// <returns>A list of <paramref name="count"/> generated values.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    /// <exception cref="InvalidOperationException">
    /// The generator discarded too many values to produce <paramref name="count"/> samples.
    /// </exception>
    public IReadOnlyList<T> Sample(int count = 10, ulong seed = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        var samples = new List<T>(count);
        DrawSamples(count, seed, samples.Add);

        if (samples.Count < count)
        {
            throw new InvalidOperationException(
                $"Only {samples.Count} of {count} samples could be generated; the generator discards too many values.");
        }

        return samples;
    }

    /// <summary>
    /// Calls <paramref name="projection"/> once per successful draw in <see cref="Sample"/> order
    /// for the same count and seed. Returns partial results after <c>100 * count + 100</c> draws
    /// if too few succeed. Projection exceptions propagate, including <see cref="DiscardException"/>.
    /// </summary>
    /// <typeparam name="TValue">
    /// Use a native or fixed-width integer up to 128 bits, <see cref="Half"/>,
    /// <see cref="float"/>, <see cref="double"/>, <see cref="decimal"/>, <see cref="bool"/>,
    /// an enum, a nullable form of these types or <see cref="string"/>.
    /// </typeparam>
    /// <returns>
    /// The distribution and discard counts. The keys preserve projected strings verbatim.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    /// <exception cref="OverflowException">The draw limit exceeds <see cref="int.MaxValue"/>.</exception>
    /// <exception cref="NotSupportedException"><typeparamref name="TValue"/> is unsupported.</exception>
    public GeneratorInspection Inspect<TValue>(Func<T, TValue> projection, int count = 100, ulong seed = 0)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        var distribution = new DistributionBuilder(typeof(TValue), exact: true);
        var discards = new Dictionary<DiscardReason, int>();
        DrawSamples(count, seed, value => distribution.Add(projection(value)), discards);

        return new GeneratorInspection(
            seed, count, distribution.Snapshot(), distribution.EffectiveCategoryCount, discards.AsReadOnly());
    }

    private void DrawSamples(
        int count, ulong seed, Action<T> accept, Dictionary<DiscardReason, int>? discards = null)
    {
        var maxRuns = checked(count * 100 + 100);
        var accepted = 0;

        for (var run = 0; run < maxRuns && accepted < count; run++)
        {
            var source = ChoiceSource.ForSampling(Xoshiro256StarStar.ForRun(seed, run));
            T value;

            try
            {
                value = source.Draw(this);
            }
            catch (DiscardException discard)
            {
                if (discards is not null)
                {
                    discards[discard.Reason] = discards.GetValueOrDefault(discard.Reason) + 1;
                }

                continue;
            }

            accept(value);
            accepted++;
        }
    }
}
