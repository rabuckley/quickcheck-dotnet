using System.Globalization;

namespace QuickCheck.Tests;

public sealed class ReportFormattersTests
{
    private sealed class Matrix(double a, double b, double c, double d)
    {
        public override string ToString() => $"[{a:G6}, {b:G6}; {c:G6}, {d:G6}]";
    }

    [Fact]
    public void Format_UnderACultureWithADecimalComma_ShouldPrintInvariantText()
    {
        // Arrange
        var matrix = new Matrix(1, 0.5, 3, 1);
        var original = CultureInfo.CurrentCulture;
        var german = CultureInfo.GetCultureInfo("de-DE");

        try
        {
            CultureInfo.CurrentCulture = german;

            // Act
            var formatted = ValueFormatter.Format(new object[] { 0.5, 0.5m, matrix });

            // Assert
            Assert.Equal("[0.5, 0.5, [1, 0.5; 3, 1]]", formatted);
            Assert.Same(german, CultureInfo.CurrentCulture);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
