using System.Text;
using QuickCheck.Generators;

namespace QuickCheck;

public static partial class Generate
{
    /// <summary>
    /// Creates a generator for Unicode scalar values.
    /// </summary>
    /// <returns>
    /// A generator covering every scalar, biased towards printable ASCII, combining marks and
    /// supplementary characters. Shrinks towards <c>'a'</c>.
    /// </returns>
    public static Generator<Rune> Rune() => RuneGenerator.Any;

    /// <summary>
    /// Creates a generator for Unicode scalar values in an inclusive range.
    /// </summary>
    /// <param name="min">The smallest scalar to generate.</param>
    /// <param name="max">The largest scalar to generate.</param>
    /// <returns>
    /// A generator that skips the surrogate range, produces the bounds more often than chance
    /// and shrinks towards <paramref name="min"/>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="min"/> is greater than <paramref name="max"/>.
    /// </exception>
    public static Generator<Rune> Rune(Rune min, Rune max)
    {
        // Number the scalars consecutively, making U+E000 the successor of U+D7FF.
        static int Index(Rune rune) => rune.Value < 0xD800 ? rune.Value : rune.Value - 0x800;

        return Between(Index(min), Index(max))
            .Select(static index => new Rune(index < 0xD800 ? index : index + 0x800));
    }

    /// <summary>
    /// Creates a generator for well-formed UTF-16 strings of <see cref="Rune()"/> values.
    /// </summary>
    /// <param name="minRunes">The inclusive minimum number of Unicode scalar values.</param>
    /// <param name="maxRunes">The inclusive maximum number of Unicode scalar values.</param>
    /// <returns>
    /// A generator that shrinks towards <paramref name="minRunes"/> copies of <c>'a'</c>.
    /// Each supplementary scalar contributes two UTF-16 code units to <see cref="string.Length"/>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="minRunes"/> is negative or exceeds <paramref name="maxRunes"/>.
    /// </exception>
    public static Generator<string> UnicodeString(int minRunes = 0, int maxRunes = 64) =>
        UnicodeString(Rune(), minRunes, maxRunes);

    /// <summary>
    /// Creates a generator for well-formed UTF-16 strings from a specified scalar generator.
    /// </summary>
    /// <param name="runes">The generator that produces each scalar.</param>
    /// <param name="minRunes">The inclusive minimum number of Unicode scalar values.</param>
    /// <param name="maxRunes">The inclusive maximum number of Unicode scalar values.</param>
    /// <returns>
    /// A generator that shrinks by removing whole scalars and shrinking those that remain.
    /// Each supplementary scalar contributes two UTF-16 code units to <see cref="string.Length"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="runes"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="minRunes"/> is negative or exceeds <paramref name="maxRunes"/>.
    /// </exception>
    public static Generator<string> UnicodeString(Generator<Rune> runes, int minRunes = 0, int maxRunes = 64)
    {
        ArgumentNullException.ThrowIfNull(runes);
        ArgumentOutOfRangeException.ThrowIfNegative(minRunes);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRunes, minRunes);

        return runes.List(minRunes, maxRunes).Select(static values =>
            string.Create(values.Sum(static rune => rune.Utf16SequenceLength), values, static (span, scalars) =>
            {
                foreach (var rune in scalars)
                {
                    var written = rune.EncodeToUtf16(span);
                    span = span[written..];
                }
            }));
    }

    /// <summary>
    /// Creates a generator for malformed UTF-16 strings containing exactly one unpaired surrogate.
    /// </summary>
    /// <param name="minLength">The inclusive minimum number of UTF-16 code units, at least one.</param>
    /// <param name="maxLength">The inclusive maximum number of UTF-16 code units.</param>
    /// <returns>
    /// A generator that inserts a high or low surrogate at any position in text from the Basic
    /// Multilingual Plane. Shrinking preserves the unpaired surrogate and aims for a total
    /// length of <paramref name="minLength"/> code units.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="minLength"/> is less than one or exceeds <paramref name="maxLength"/>.
    /// </exception>
    public static Generator<string> MalformedUtf16String(int minLength = 1, int maxLength = 64)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(minLength, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, minLength);

        // A BMP scalar occupies exactly one code unit and can never pair with the inserted surrogate.
        var context = UnicodeString(RuneGenerator.Bmp, minLength - 1, maxLength - 1);
        var surrogate = Between('\uD800', '\uDFFF');

        return From(source =>
        {
            var text = source.Draw(context);
            var position = (int)source.NextUniformChoice((ulong)text.Length);
            return text.Insert(position, source.Draw(surrogate).ToString());
        });
    }
}
