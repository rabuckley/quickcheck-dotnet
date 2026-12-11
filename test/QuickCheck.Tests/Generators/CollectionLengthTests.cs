using QuickCheck.Generators;

namespace QuickCheck.Tests.Generators;

public sealed class CollectionLengthTests
{
    [Theory]
    [InlineData(1, 5.0)]
    [InlineData(12, 12.0)]
    [InlineData(int.MaxValue - 1, 0.5)]
    [InlineData(int.MaxValue, 0.0)]
    public void ContinueProbability_WithLargestMaximum_ShouldPreserveAverageExtraLength(int minLength, double averageExtra)
    {
        // Act
        var probability = CollectionLength.ContinueProbability(minLength, int.MaxValue);

        // Assert
        Assert.Equal(1 - 1 / (1 + averageExtra), probability);
    }
}
