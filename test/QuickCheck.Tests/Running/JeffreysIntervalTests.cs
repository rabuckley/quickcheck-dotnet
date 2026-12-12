using QuickCheck.Running;

namespace QuickCheck.Tests.Running;

public sealed class JeffreysIntervalTests
{
    [Fact]
    public void Bounds_WithEighteenOfAHundred_ShouldMatchTheTextbookInterval()
    {
        // Act
        var (lower, upper) = JeffreysInterval.Bounds(count: 18, total: 100);

        // Assert
        Assert.Equal(0.1144, lower, tolerance: 1e-3);
        Assert.Equal(0.2638, upper, tolerance: 1e-3);
    }

    [Fact]
    public void Bounds_WithNoHitsOrEveryHit_ShouldReachExactlyZeroAndOne()
    {
        // Act
        var (lowerOfNone, upperOfNone) = JeffreysInterval.Bounds(count: 0, total: 100);
        var (_, upperOfAll) = JeffreysInterval.Bounds(count: 100, total: 100);

        // Assert
        Assert.Equal(0.0, lowerOfNone);
        Assert.Equal(0.0247, upperOfNone, tolerance: 1e-3);
        Assert.Equal(1.0, upperOfAll);
    }
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(50)]
    [InlineData(251)]
    public void Bounds_AsHitsIncrease_ShouldBeOrderedMonotoneAndSymmetric(int total)
    {
        var previous = (Lower: 0.0, Upper: 0.0);
        for (var hits = 0; hits <= total; hits++)
        {
            var bounds = JeffreysInterval.Bounds(hits, total);
            var complement = JeffreysInterval.Bounds(total - hits, total);

            Assert.InRange(bounds.Lower, previous.Lower, bounds.Upper);
            Assert.InRange(bounds.Upper, previous.Upper, 1.0);
            Assert.Equal(1 - complement.Upper, bounds.Lower, tolerance: 1e-10);
            Assert.Equal(1 - complement.Lower, bounds.Upper, tolerance: 1e-10);
            previous = bounds;
        }
    }
}
