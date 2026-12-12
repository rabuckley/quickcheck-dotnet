using System.Globalization;
using System.Text;
#if NET11_0_OR_GREATER
using System.Text.Unicode;
#endif

namespace QuickCheck.Tests;

public sealed class GenerateUnicodeTests
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    [Fact]
    public void Rune_WithFullRange_ShouldIncludeBmpAndSupplementaryScalars()
    {
        var samples = Generate.Rune().Sample(count: 2000, seed: 1);

        Assert.All(samples, static rune => Assert.True(Rune.IsValid(rune.Value)));
        Assert.Contains(samples, static rune => rune.IsAscii);
        Assert.Contains(samples, static rune => rune.Value is >= 0x300 and <= 0x36F);
        Assert.Contains(samples, static rune => !rune.IsAscii && rune.IsBmp);
        Assert.Contains(samples, static rune => !rune.IsBmp);
        Assert.Contains(new Rune(0), samples);
        Assert.Contains(new Rune(0x10FFFF), samples);
        Assert.Equal(new Rune('a'), ShrinkAndReplay(Generate.Rune(), static rune => Assert.True(Rune.IsValid(rune.Value))));
    }

    [Fact]
    public void Rune_WithDefaultWeights_ShouldExerciseScriptsEmojiAndEncodingEdges()
    {
        var scalars = Generate.Rune().Sample(count: 10_000, seed: 42).Select(rune => rune.Value).ToArray();

        Assert.Contains(scalars, static x => x is >= 0x03B1 and <= 0x03C9);
        Assert.Contains(scalars, static x => x is >= 0x0430 and <= 0x044F);
        Assert.Contains(scalars, static x => x is >= 0x0621 and <= 0x063A);
        Assert.Contains(scalars, static x => x is >= 0x0915 and <= 0x0939);
        Assert.Contains(scalars, static x => x is >= 0x3041 and <= 0x3096);
        Assert.Contains(scalars, static x => x is >= 0x4E00 and <= 0x9FFF);
        Assert.Contains(scalars, static x => x is >= 0x1F600 and <= 0x1F64F);
        foreach (var edge in new[] { 0x7F, 0x80, 0x7FF, 0x800, 0xD7FF, 0xE000, 0x200D, 0x202E, 0xFE0F, 0xFFFD, 0xFFFF, 0x10000 })
        {
            Assert.Contains(edge, scalars);
        }
    }

    [Fact]
    public void UnicodeString_WithWeightedAlphabet_ShouldRespectItWhenShrinking()
    {
        var letters = Generate.Rune(new Rune('a'), new Rune('z'));
        var accents = Generate.Elements(new Rune('é'), new Rune('ñ'));
        var alphabet = Generate.Frequency((9, letters), (1, accents));
        var generator = Generate.UnicodeString(alphabet, minRunes: 1, maxRunes: 12);

        var samples = generator.Sample(count: 100, seed: 4);
        Assert.Contains(samples, text => text.Contains('é'));
        Assert.Contains(samples, text => text.Contains('ñ'));
        Assert.All(samples, CheckAlphabet);
        Assert.Equal("a", ShrinkAndReplay(generator, CheckAlphabet));

        static void CheckAlphabet(string text) =>
            Assert.All(text, static c => Assert.True(c is >= 'a' and <= 'z' or 'é' or 'ñ'));
    }

    [Fact]
    public void Rune_AcrossSurrogates_ShouldDrawOnlyScalarsAndShrinkToTheLowerBound()
    {
        var min = new Rune(0xD7FF);
        var max = new Rune(0xE000);
        var range = Generate.Rune(min, max);

        Assert.Equal([min, max], range.Sample(count: 100).Distinct().Order());
        Assert.Equal(min, ShrinkAndReplay(range, rune => Assert.InRange(rune, min, max)));
        Assert.All(Generate.Rune(max, max).Sample(), rune => Assert.Equal(max, rune));
        Assert.Throws<ArgumentOutOfRangeException>("min", () => Generate.Rune(max, min));
    }

    [Theory]
    [InlineData(0x80)]
    [InlineData(0x10000)]
    public void Rune_WithRestrictedAlphabet_ShouldShrinkToItsFirstScalar(int lowerBound)
    {
        var min = new Rune(lowerBound);
        var generator = Generate.Rune(min, new Rune(0x10FFFF));
        Assert.Equal(min, ShrinkAndReplay(generator, rune => Assert.True(rune.Value >= lowerBound)));
    }

    [Fact]
    public void UnicodeString_WithScalarBounds_ShouldRoundTripThroughStrictUtf8()
    {
        var generator = Generate.UnicodeString(minRunes: 2, maxRunes: 5);
        var samples = generator.Sample(count: 500, seed: 2);

        Assert.All(samples, CheckText);
        Assert.Contains(samples, static text => text.Length > text.EnumerateRunes().Count());
        Assert.Equal("aa", ShrinkAndReplay(generator, CheckText));
        Assert.All(Generate.UnicodeString(maxRunes: 0).Sample(), Assert.Empty);

        static void CheckText(string text)
        {
            Assert.InRange(text.EnumerateRunes().Count(), 2, 5);
            Assert.Equal(text, StrictUtf8.GetString(StrictUtf8.GetBytes(text)));
        }
    }

    [Fact]
    public void UnicodeString_WithSupplementaryAlphabet_ShouldShrinkWholePairs()
    {
        var supplementary = Generate.Rune(new Rune(0x10000), new Rune(0x10FFFF));
        var generator = Generate.UnicodeString(supplementary, minRunes: 2, maxRunes: 2);

        Assert.All(generator.Sample(count: 100), CheckText);
        Assert.Equal("\U00010000\U00010000", ShrinkAndReplay(generator, CheckText));

        static void CheckText(string text)
        {
            Assert.Equal(4, text.Length);
            Assert.True(char.IsSurrogatePair(text, 0));
            Assert.True(char.IsSurrogatePair(text, 2));
        }
    }

    [Fact]
    public void MalformedUtf16String_ShouldStayInvalidWithMixedSurrogates()
    {
        var generator = Generate.MalformedUtf16String(minLength: 3, maxLength: 8);
        var samples = generator.Sample(count: 2000, seed: 3);

        Assert.All(samples, CheckText);
        Assert.Contains(samples, static text => char.IsHighSurrogate(text[0]));
        Assert.Contains(samples, static text => char.IsLowSurrogate(text[^1]));
        Assert.Contains(samples, static text => text[1..^1].Any(char.IsSurrogate));
        // H and L denote high and low surrogates. Include valid pairs on both sides of errors.
        var shapes = samples.Select(static text => string.Concat(text.Select(static c =>
            char.IsHighSurrogate(c) ? 'H' : char.IsLowSurrogate(c) ? 'L' : '.'))).ToArray();
        foreach (var shape in new[] { "HH", "LL", "LH", "HHL", "HLL" })
        {
            Assert.Contains(shapes, text => text.Contains(shape, StringComparison.Ordinal));
        }

        Assert.Equal("\uD800aa", ShrinkAndReplay(generator, CheckText));
        Assert.Equal("\uD800", ShrinkAndReplay(Generate.MalformedUtf16String(), CheckMalformed));

        static void CheckText(string text)
        {
            Assert.InRange(text.Length, 3, 8);
            CheckMalformed(text);
        }

        static void CheckMalformed(string text)
        {
            Assert.Throws<EncoderFallbackException>(() => StrictUtf8.GetBytes(text));
        }
    }

    [Fact]
    public void MalformedUtf16String_WithCustomAlphabet_ShouldInsertOneErrorIntoAscii()
    {
        var generator = Generate.MalformedUtf16String(Generate.Between('a', 'z'), minLength: 4, maxLength: 4);

        Assert.All(generator.Sample(count: 100), CheckText);
        Assert.Equal("\uD800aaa", ShrinkAndReplay(generator, CheckText));

        static void CheckText(string text)
        {
            Assert.Equal(4, text.Length);
            Assert.Single(text, char.IsSurrogate);
            Assert.All(text.Where(static c => !char.IsSurrogate(c)), static c => Assert.InRange(c, 'a', 'z'));
        }
    }

    [Fact]
    public void MalformedUtf16String_WithSurrogateContext_ShouldNeverAccidentallyFormAValidPair()
    {
        foreach (var unit in new[] { '\uD800', '\uDC00' })
        {
            var generator = Generate.MalformedUtf16String(Generate.Constant(unit), 2, 2);
            Assert.All(generator.Sample(count: 200), CheckPair);
            ShrinkAndReplay(generator, CheckPair);

            void CheckPair(string text)
            {
                Assert.Equal(2, text.Length);
                Assert.Contains(unit, text);
                Assert.False(char.IsSurrogatePair(text, 0));
            }
        }
    }

    [Fact]
    public void MalformedUtf16String_WithOneCodeUnit_ShouldIncludeLoneHighAndLowSurrogates()
    {
        var samples = Generate.MalformedUtf16String(maxLength: 1).Sample(count: 100);

        Assert.Contains(samples, static text => char.IsHighSurrogate(text.Single()));
        Assert.Contains(samples, static text => char.IsLowSurrogate(text.Single()));
    }

    [Fact]
    public void UnicodeStrings_WithInvalidArguments_ShouldThrowAtConstruction()
    {
        Assert.Throws<ArgumentNullException>("runes", () => Generate.UnicodeString(null!));
        Assert.Throws<ArgumentOutOfRangeException>("minRunes", () => Generate.UnicodeString(-1));
        Assert.Throws<ArgumentOutOfRangeException>("maxRunes", () => Generate.UnicodeString(2, 1));
        Assert.Throws<ArgumentNullException>("chars", () => Generate.MalformedUtf16String(null!));
        Assert.Throws<ArgumentOutOfRangeException>("minLength", () => Generate.MalformedUtf16String(0));
        Assert.Throws<ArgumentOutOfRangeException>("maxLength", () => Generate.MalformedUtf16String(2, 1));
    }

    [Fact]
    public void Readme_WithStructuredUnicode_ShouldPreserveTheStructureWhileShrinking()
    {
        var marks = Generate.String(Generate.Elements("\u0301\u0308\u0327"), minLength: 1, maxLength: 3);
        var combining = Generate.Build(Generate.Elements("ae"), marks, (letter, accents) => letter + accents);
        var cluster = Generate.OneOf(combining, Generate.Elements("🇬🇧", "👩\u200D💻", "👍🏽"));
        var mixed = Generate.Build(Generate.Elements("ab"), Generate.Elements("ΩЖش漢"), (x, y) => $"{x}{y}");

        CheckSamplesAndShrinks(combining, static text =>
        {
            Assert.Contains(text[0], "ae");
            Assert.InRange(text.Length, 2, 4);
            Assert.All(text.Skip(1), static mark => Assert.Equal(UnicodeCategory.NonSpacingMark, char.GetUnicodeCategory(mark)));
        });
        CheckSamplesAndShrinks(cluster, static text => Assert.Single(StringInfo.ParseCombiningCharacters(text)));
        CheckSamplesAndShrinks(mixed, static text =>
        {
            Assert.Equal(2, text.Length);
            Assert.Contains(text[0], "ab");
            Assert.Contains(text[1], "ΩЖش漢");
        });
    }

    [Theory]
    [InlineData(NormalizationForm.FormC)]
    [InlineData(NormalizationForm.FormD)]
    [InlineData(NormalizationForm.FormKC)]
    [InlineData(NormalizationForm.FormKD)]
    public void Readme_WithNormalizedText_ShouldPreserveTheFormWhileShrinking(NormalizationForm form)
    {
        var inputs = Generate.Elements("e\u0301", "é", "각", "ﬁ", "①");
        var normalized = inputs.Select(text => text.Normalize(form));

        CheckSamplesAndShrinks(normalized, text => Assert.True(text.IsNormalized(form)));
    }

#if NET11_0_OR_GREATER
    [Fact]
    public void UnicodeString_ShouldValidateWithoutDecoderReplacements()
    {
        CheckSamplesAndShrinks(Generate.UnicodeString(), static text => CheckUtf16(text, valid: true));
    }

    [Fact]
    public void MalformedUtf16String_ShouldReportEachUnpairedSurrogate()
    {
        CheckSamplesAndShrinks(Generate.MalformedUtf16String(), CheckMalformed);
        CheckSamplesAndShrinks(Generate.MalformedUtf16String(Generate.Between('\uD800', '\uDFFF'), 3, 8), CheckMalformed);

        static void CheckMalformed(string text)
        {
            CheckUtf16(text, valid: false);
            // Shift the first error by three code units. A literal U+FFFD is data,
            // even when a decoder replacement immediately follows it.
            CheckUtf16("\U0001F600\uFFFD" + text, valid: false);
        }
    }

    private static void CheckUtf16(string text, bool valid)
    {
        Assert.Equal(valid, Utf16.IsValid(text));
        var firstError = -1;
        var offset = 0;
        foreach (var position in RunePosition.EnumerateUtf16(text))
        {
            Assert.Equal(offset, position.StartIndex);
            var unpaired = char.IsSurrogate(text[offset]) && !char.IsSurrogatePair(text, offset);
            Assert.Equal(unpaired, position.WasReplaced);
            if (unpaired)
            {
                if (firstError < 0)
                {
                    firstError = offset;
                }

                Assert.Equal(Rune.ReplacementChar, position.Rune);
                Assert.Equal(1, position.Length);
            }
            else
            {
                var expected = Rune.GetRuneAt(text, offset);
                Assert.Equal(expected, position.Rune);
                Assert.Equal(expected.Utf16SequenceLength, position.Length);
            }

            offset += position.Length;
        }

        Assert.Equal(text.Length, offset);
        Assert.Equal(valid, firstError == -1);
        Assert.Equal(firstError, Utf16.IndexOfInvalidSubsequence(text));
    }
#endif

    private static void CheckSamplesAndShrinks(Generator<string> generator, Action<string> invariant)
    {
        Assert.All(generator.Sample(count: 100), invariant);
        ShrinkAndReplay(generator, invariant);
    }

    // Inspect every candidate outside the property so a failed assertion cannot be treated
    // as a different failure and silently rejected by the shrinker.
    private static T ShrinkAndReplay<T>(Generator<T> generator, Action<T> invariant)
    {
        var candidates = new List<T>();
        var property = Property.ForAll(generator, item =>
        {
            candidates.Add(item);
            return false;
        });

        var result = property.Check(new CheckOptions { Seed = 19 });
        var replay = property.Check(new CheckOptions { Replay = result.Replay });

        Assert.True(result.IsFalsified);
        Assert.True(result.Shrinks > 0);
        Assert.True(replay.IsFalsified);
        Assert.Equal(result.Original.Value, replay.Original.Value);
        Assert.Equal(result.Minimal.Value, replay.Minimal.Value);
        Assert.All(candidates, invariant);
        return result.Minimal.Value;
    }
}
