using System.Text;

namespace QuickCheck.Tests.Generators;

public sealed class BoundedGeneratorTests
{
    [Fact]
    public void FloatingPoint_AcrossBitPatterns_ShouldRespectSignedBoundsWhileShrinking()
    {
        var random = new Random(312);
        Check(-0.0, -0.0);
        Check(0.0, double.Epsilon);
        Check(-double.Epsilon, 0.0);
        Check(-0.0, 0.0);
        for (var i = 0; i < 64; i++)
        {
            var a = NextFinite();
            var b = NextFinite();
            Check(double.Min(a, b), double.Max(a, b));
            Check(a, double.BitIncrement(a));
        }

        double NextFinite()
        {
            Span<byte> bytes = stackalloc byte[8];
            do
            {
                random.NextBytes(bytes);
            }
            while (!double.IsFinite(BitConverter.ToDouble(bytes)));

            return BitConverter.ToDouble(bytes);
        }

        void Check(double min, double max)
        {
            CheckCandidates(Generate.FloatingPoint(min, max), (ulong)random.NextInt64(), value =>
            {
                Assert.False(double.IsNaN(value));
                Assert.InRange(value, min, max);
                if (value == 0)
                {
                    Assert.False(double.IsNegative(value) && !double.IsNegative(min));
                    Assert.False(!double.IsNegative(value) && double.IsNegative(max));
                }
            });
        }
    }

    [Fact]
    public void DateTimeOffset_WithFixedOffsets_ShouldRespectInstantAndLocalBoundsWhileShrinking()
    {
        var random = new Random(234);
        var last = DateTime.MaxValue.Ticks;
        for (var i = 0; i < 96; i++)
        {
            var offset = TimeSpan.FromMinutes(i switch
            {
                0 => -840,
                1 => 840,
                _ => random.Next(-840, 841)
            });
            var a = random.NextInt64(last);
            var b = random.NextInt64(last);
            // Include windows where only a few ticks survive clipping at the offset.
            var (lower, upper) = (i % 3) switch
            {
                0 => (0L, Math.Max(0, -offset.Ticks) + random.Next(10)),
                1 => (last - Math.Max(0, offset.Ticks) - random.Next(10), last),
                _ => (Math.Min(a, b), Math.Max(a, b))
            };
            var min = new DateTimeOffset(lower, TimeSpan.Zero);
            var max = new DateTimeOffset(upper, TimeSpan.Zero);

            CheckCandidates(Generate.DateTimeOffset(min, max, offset), (ulong)random.NextInt64(), value =>
            {
                Assert.Equal(offset, value.Offset);
                Assert.InRange(value.UtcTicks, min.UtcTicks, max.UtcTicks);
                Assert.InRange(value.UtcTicks + offset.Ticks, 0L, last);
            });
        }
    }

    [Fact]
    public void UnicodeStrings_WithVaryingBounds_ShouldPreserveEncodingAndLengthWhileShrinking()
    {
        var random = new Random(617);
        var strict = new UTF8Encoding(false, true);
        for (var i = 0; i < 32; i++)
        {
            var a = NextScalar();
            var b = NextScalar();
            var min = Math.Min(a, b);
            var max = Math.Max(a, b);
            var alphabet = Generate.Rune(new Rune(min), new Rune(max));
            var length = random.Next(1, 12);
            var seed = (ulong)random.NextInt64();

            CheckCandidates(Generate.UnicodeString(alphabet, length, length + 4), seed, text =>
            {
                Assert.Equal(text, strict.GetString(strict.GetBytes(text)));
                var scalars = text.EnumerateRunes().ToArray();
                Assert.InRange(scalars.Length, length, length + 4);
                Assert.All(scalars, rune => Assert.InRange(rune.Value, min, max));
            });

            CheckCandidates(Generate.MalformedUtf16String(length, length + 4), seed, text =>
            {
                Assert.InRange(text.Length, length, length + 4);
                Assert.Throws<EncoderFallbackException>(() => strict.GetByteCount(text));
            });
        }

        int NextScalar()
        {
            int value;
            do
            {
                value = random.Next(0x110000);
            }
            while (!Rune.IsValid(value));

            return value;
        }
    }

    private static void CheckCandidates<T>(Generator<T> generator, ulong seed, Action<T> validate)
    {
        var candidates = new List<T>();
        var result = Property.ForAll(generator, value =>
        {
            candidates.Add(value);
            return false;
        }).Check(new CheckOptions { Seed = seed, MaxShrinkAttempts = 32 });

        Assert.True(result.IsFalsified);
        Assert.NotEmpty(candidates);
        Assert.All(candidates, validate);
    }
}
