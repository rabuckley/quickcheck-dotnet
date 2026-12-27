using System.Numerics;

namespace QuickCheck.Choices;

/// <summary>
/// Represents the stream of choices that a <see cref="Generator{T}"/> draws from while generating a
/// value.
/// </summary>
/// <remarks>
/// <para>
/// A source either invents choices from a seeded pseudo-random number generator, when generating, or
/// replays a recorded prefix, when shrinking or reproducing. Property checks record the choices
/// consumed. Sampling only counts them to enforce the same limit on example size.
/// When a replayed prefix runs out, the source supplies the simplest choice, 0, rather
/// than failing, which lets a shrunk choice sequence that is too short still describe a valid,
/// smaller value.
/// </para>
/// <para>
/// A custom generator should prefer <see cref="Draw{T}"/> over the primitive <c>Next</c> methods, so
/// that the structure of its value is visible to the shrinker.
/// </para>
/// </remarks>
public sealed class ChoiceSource
{
    /// <summary>
    /// The upper bound on choices in one example. Generation past this point
    /// discards the example rather than running unbounded.
    /// </summary>
    internal const int MaxChoices = 100_000;

    // A check of the remaining stack would vary by thread and build, so a replay could discard an
    // example that the original run did not. In a debug build, 1,000 nested draws from the built-in
    // generators fit in 512 KB. The rest of a 1.5 MB stack is for a body that recurses over the
    // value.
    internal const int MaxDepth = 1_000;

    // 1 in 16 draws with declared boundaries snap to one, so edge cases show
    // up early.
    private const double BoundaryProbability = 1.0 / 16;

    // Ranges wider than this are sampled with a size bias (7 in 8 draws pick a
    // narrower bit-width first) so small values are common; narrower ranges
    // are uniform. Categorical draws use NextUniformChoice, which never
    // applies the bias, whatever the width.
    private const int UniformBitLength = 24;
    private const double SizeBiasProbability = 7.0 / 8;

    private readonly IReadOnlyList<Choice>? _prefix;
    private readonly Xoshiro256StarStar? _random;
    private readonly List<Choice>? _recorded;
    private readonly List<ChoiceSpan>? _spans;
    private int _count;
    private int _depth;

    private ChoiceSource(IReadOnlyList<Choice>? prefix, Xoshiro256StarStar? random, bool record)
    {
        _prefix = prefix;
        _random = random;

        if (record)
        {
            _recorded = [];
            _spans = [];
        }
    }

    internal static ChoiceSource FromRandom(Xoshiro256StarStar random) =>
        new(prefix: null, random, record: true);

    internal static ChoiceSource ForSampling(Xoshiro256StarStar random) =>
        new(prefix: null, random, record: false);

    /// <summary>
    /// Creates a source that replays <paramref name="prefix"/> and then pads
    /// with minimal choices.
    /// </summary>
    internal static ChoiceSource FromPrefix(IReadOnlyList<Choice> prefix) =>
        new(prefix, random: null, record: true);

    internal IReadOnlyList<Choice> Recorded => _recorded ?? [];

    internal IReadOnlyList<ChoiceSpan> Spans => _spans ?? [];

    /// <summary>
    /// Draws a value from the specified generator. During a property check the choices it consumes
    /// form one structural span.
    /// </summary>
    /// <typeparam name="T">The type of value to draw.</typeparam>
    /// <param name="generator">The generator to draw from.</param>
    /// <returns>The value that <paramref name="generator"/> produced.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="generator"/> is <see langword="null"/>.</exception>
    /// <exception cref="DiscardException">
    /// The example exceeded the maximum number of choices or of nested draws.
    /// </exception>
    public T Draw<T>(Generator<T> generator)
    {
        ArgumentNullException.ThrowIfNull(generator);

        if (_depth >= MaxDepth)
        {
            throw new DiscardException(DiscardReason.DepthLimit, "Example exceeded the maximum number of nested draws.");
        }

        var start = _count;
        _depth++;

        try
        {
            return generator.Generate(this);
        }
        finally
        {
            _depth--;

            // Empty spans carry no structure worth deleting, and a wrapper whose body is one draw
            // of an inner generator (Select, Deferred, a filter whose first candidate passes)
            // closes on the bounds the inner span just closed on; one span carries the structure
            // of both, and a second only costs the shrinker repeated attempts.
            var span = new ChoiceSpan(start, _count);

            if (_spans is not null && _count > start && (_spans.Count == 0 || _spans[^1] != span))
            {
                _spans.Add(span);
            }
        }
    }

    /// <summary>
    /// Draws an integer from 0 to <paramref name="maxInclusive"/>. Zero is treated as the simplest
    /// value: shrinking moves towards it, and for wide ranges generation favours small values.
    /// </summary>
    /// <param name="maxInclusive">The inclusive upper bound of the choice.</param>
    /// <param name="boundaries">
    /// The choices that map to edge cases of the generated value, such as the choices for a type's
    /// minimum and maximum. Generation picks one of these, or 0, or <paramref name="maxInclusive"/>,
    /// more often than chance.
    /// </param>
    /// <returns>The choice that was drawn or replayed.</returns>
    /// <exception cref="DiscardException">The example exceeded the maximum number of choices.</exception>
    public ulong NextChoice(ulong maxInclusive, params ReadOnlySpan<ulong> boundaries)
    {
        ThrowIfFull();

        var value = _random is not null ? Sample(_random, maxInclusive, boundaries) : 0;

        return ReplayOrRecord(value, maxInclusive);
    }

    /// <summary>
    /// Draws an integer from 0 to <paramref name="maxInclusive"/> uniformly, however wide the range.
    /// For a selection among alternatives (an index or a position in a cumulative weight range),
    /// where the size bias of <see cref="NextChoice"/> would skew the selection towards the first
    /// alternatives. Zero is still the simplest value, so shrinking moves towards it.
    /// </summary>
    /// <exception cref="DiscardException">The example exceeded the maximum number of choices.</exception>
    internal ulong NextUniformChoice(ulong maxInclusive)
    {
        ThrowIfFull();

        var value = _random is not null ? _random.NextUInt64Inclusive(maxInclusive) : 0;

        return ReplayOrRecord(value, maxInclusive);
    }

    /// <summary>
    /// One call in sixteen while generating (the same rate as integer boundaries) returns one of
    /// <paramref name="edges"/> uniformly; otherwise, and always during replay, returns
    /// <see langword="null"/>. Consumes no choice, so a generator that forces the edge through
    /// <see cref="ForceChoice"/> leaves an ordinary choice sequence behind. Edges are the range's
    /// bounds and the type's own special values, never a value chosen because code is known to get
    /// it wrong.
    /// </summary>
    internal T? SampleEdge<T>(ReadOnlySpan<T> edges) where T : struct =>
        _random is not null && _random.NextDouble() < BoundaryProbability
            ? edges[(int)_random.NextUInt64Inclusive((ulong)(edges.Length - 1))]
            : null;

    /// <summary>
    /// While generating, records <paramref name="value"/> (which must not exceed
    /// <paramref name="maxInclusive"/>) in place of a sampled choice; while replaying, replays the
    /// prefix or pads with 0 exactly as <see cref="NextChoice"/> does. Lets a generator emit a chosen
    /// value through its normal choice layout, so the value shrinks like any other.
    /// </summary>
    internal ulong ForceChoice(ulong value, ulong maxInclusive)
    {
        ThrowIfFull();

        return ReplayOrRecord(_random is not null ? value : 0, maxInclusive);
    }

    /// <summary>
    /// Draws a boolean that is <see langword="true"/> with a given probability during generation.
    /// </summary>
    /// <param name="probabilityOfTrue">
    /// The probability of drawing <see langword="true"/>, from 0 to 1. The default is 0.5.
    /// </param>
    /// <returns>The boolean that was drawn or replayed.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="probabilityOfTrue"/> is less than 0 or greater than 1.
    /// </exception>
    /// <exception cref="DiscardException">The example exceeded the maximum number of choices.</exception>
    /// <remarks>
    /// <see langword="false"/> is the simpler value, so shrinking moves towards it. A probability of
    /// 0 or 1 is a fixed outcome rather than a choice: it consumes nothing from the choice sequence,
    /// so replay and shrinking cannot flip it.
    /// </remarks>
    public bool NextBoolean(double probabilityOfTrue = 0.5)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(probabilityOfTrue, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(probabilityOfTrue, 1);

        if (probabilityOfTrue is 0 or 1)
        {
            return probabilityOfTrue == 1;
        }

        ThrowIfFull();

        var value = _random is not null && _random.NextDouble() < probabilityOfTrue ? 1UL : 0UL;

        return ReplayOrRecord(value, 1) == 1;
    }

    private void ThrowIfFull()
    {
        if (_count >= MaxChoices)
        {
            throw new DiscardException(DiscardReason.ChoiceLimit, "Example exceeded the maximum number of choices.");
        }
    }

    // Count each choice even when sampling skips the recording. Once a replay prefix runs out,
    // the caller supplies the padding value 0 in place of a random draw.
    private ulong ReplayOrRecord(ulong generated, ulong maxInclusive)
    {
        var index = _count++;
        var value = _prefix is not null && index < _prefix.Count
            ? Math.Min(_prefix[index].Value, maxInclusive)
            : generated;

        _recorded?.Add(new Choice(value, maxInclusive));
        return value;
    }

    private static ulong Sample(Xoshiro256StarStar random, ulong max, ReadOnlySpan<ulong> boundaries)
    {
        if (max == 0)
        {
            return 0;
        }

        if (!boundaries.IsEmpty && random.NextDouble() < BoundaryProbability)
        {
            var pick = random.NextUInt64Inclusive((ulong)boundaries.Length + 1);

            return pick switch
            {
                0 => 0,
                1 => max,
                _ => Math.Min(boundaries[(int)pick - 2], max)
            };
        }

        var bitLength = 64 - BitOperations.LeadingZeroCount(max);

        if (bitLength <= UniformBitLength || random.NextDouble() >= SizeBiasProbability)
        {
            return random.NextUInt64Inclusive(max);
        }

        // Pick a bit-width uniformly, then a value within it: a log-uniform
        // distribution so small values are common but the full range is
        // reachable.
        var width = 1 + (int)random.NextUInt64Inclusive((ulong)bitLength - 1);
        var widthMax = width == 64 ? ulong.MaxValue : (1UL << width) - 1;

        return random.NextUInt64Inclusive(Math.Min(max, widthMax));
    }
}
