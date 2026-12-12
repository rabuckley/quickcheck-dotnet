using System.Numerics;
using QuickCheck.Choices;
using QuickCheck.Generators;

namespace QuickCheck.Tests.Generators;

public sealed class IntegerRangeTests
{
    [Theory]
    [InlineData(-3, 10)]
    [InlineData(5, 9)]
    [InlineData(-9, -5)]
    [InlineData(0, 0)]
    public void Force_WhenGenerating_ShouldReturnEveryValueInTheRange(int min, int max)
    {
        // Arrange
        var range = new IntegerRange<int>(min, max);
        var source = ChoiceSource.FromRandom(Xoshiro256StarStar.ForRun(seed: 1, run: 0));

        // Act
        var forced = Enumerable.Range(min, max - min + 1).Select(value => range.Force(source, value)).ToList();

        // Assert
        Assert.Equal(Enumerable.Range(min, max - min + 1), forced);
        Assert.All(source.Recorded, choice => Assert.Equal((ulong)(max - min), choice.Max));
    }

    [Theory]
    [InlineData(long.MinValue)]
    [InlineData(-1L)]
    [InlineData(0L)]
    [InlineData(1L)]
    [InlineData(long.MaxValue)]
    public void Force_WithTheFullLongRange_ShouldRoundTrip(long value)
    {
        // Arrange
        var range = new IntegerRange<long>(long.MinValue, long.MaxValue);
        var source = ChoiceSource.FromRandom(Xoshiro256StarStar.ForRun(seed: 1, run: 0));

        // Act
        var forced = range.Force(source, value);

        // Assert
        Assert.Equal(value, forced);
    }

    [Fact]
    public void Force_WithAValueOutsideTheRange_ShouldClampIt()
    {
        // Arrange
        var range = new IntegerRange<int>(5, 9);
        var source = ChoiceSource.FromRandom(Xoshiro256StarStar.ForRun(seed: 1, run: 0));

        // Act
        var below = range.Force(source, 1);
        var above = range.Force(source, 100);

        // Assert
        Assert.Equal(5, below);
        Assert.Equal(9, above);
    }

    [Fact]
    public void Force_WhenReplaying_ShouldReturnTheReplayedValue()
    {
        // Arrange
        var range = new IntegerRange<int>(-3, 10);
        var source = ChoiceSource.FromPrefix([new Choice(range.ToChoice(-2), 13)]);

        // Act
        var replayed = range.Force(source, 7);
        var padded = range.Force(source, 7);

        // Assert
        Assert.Equal(-2, replayed);
        Assert.Equal(0, padded);
    }
    [Fact]
    public void Choices_AcrossIntegerWidths_ShouldRoundTripInMagnitudeOrder()
    {
        // Generate the inputs independently of the range implementation under test.
        var random = new Random(417);
        var origin = BigInteger.One << 100;
        for (var i = 0; i < 256; i++)
        {
            var a = NextBits();
            var b = NextBits();
            var value = NextBits();
            var choice = NextBits();

            Check<byte>();
            Check<sbyte>();
            Check<short>();
            Check<ushort>();
            Check<int>();
            Check<uint>();
            Check<long>();
            Check<ulong>();

            void Check<T>() where T : IBinaryInteger<T>, IMinMaxValue<T>
            {
                var x = T.CreateTruncating(a);
                var y = T.CreateTruncating(b);
                var min = i % 4 == 0 ? T.MinValue : T.Min(x, y);
                var max = i % 4 == 0 ? T.MaxValue : T.Max(x, y);
                CheckRange(min, max, T.CreateTruncating(value), choice);
            }

            CheckRange(origin, origin + a, origin + b, choice);
            Assert.False(IntegerRange<BigInteger>.TryGetDistance(-origin, a, out _));
        }

        ulong NextBits()
        {
            Span<byte> bytes = stackalloc byte[8];
            random.NextBytes(bytes);
            return BitConverter.ToUInt64(bytes);
        }
    }

    private static void CheckRange<T>(T min, T max, T value, ulong bits) where T : IBinaryInteger<T>
    {
        var range = new IntegerRange<T>(min, max);
        var width = BigInteger.CreateChecked(max) - BigInteger.CreateChecked(min);
        Assert.True(IntegerRange<T>.TryGetDistance(min, max, out var distance));
        Assert.Equal(width, new BigInteger(distance));

        T Decode(ulong index) => range.Draw(ChoiceSource.FromPrefix([new Choice(index, distance)]));

        Assert.Equal(T.Clamp(value, min, max), Decode(range.ToChoice(value)));
        Assert.Equal(T.Clamp(T.Zero, min, max), Decode(0));

        var index = (ulong)(bits % (width + 1));
        foreach (var current in new[] { index, distance })
        {
            var decoded = Decode(current);
            Assert.InRange(decoded, min, max);
            Assert.Equal(current, range.ToChoice(decoded));
            if (current > 0)
            {
                var previous = Decode(current - 1);
                Assert.True(BigInteger.Abs(BigInteger.CreateChecked(previous)) <= BigInteger.Abs(BigInteger.CreateChecked(decoded)));
            }
        }
    }
}
