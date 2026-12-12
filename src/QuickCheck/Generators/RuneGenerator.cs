using System.Text;

namespace QuickCheck.Generators;

internal static class RuneGenerator
{
    // Use fixed ranges so generation doesn't depend on the platform's Unicode tables.
    private static readonly Generator<Rune> Scripts = Generate.OneOf(
        Range(0x03B1, 0x03C9), // Greek
        Range(0x0430, 0x044F), // Cyrillic
        Range(0x0621, 0x063A), // Arabic
        Range(0x0915, 0x0939), // Devanagari
        Range(0x3041, 0x3096), // Hiragana
        Range(0x4E00, 0x9FFF)); // Han

    private static readonly Generator<Rune> Edges = Generate.Elements(
        0x00, 0x09, 0x0A, 0x0D, 0x7F, 0x80, 0x7FF, 0x800, 0xD7FF, 0xE000, 0xFFFF, 0x10000, 0x10FFFF,
        0xA0, 0x200B, 0x200C, 0x200D, 0x2028, 0x2029, 0x202E, 0x2066, 0x2069, 0xFE0F, 0xFEFF, 0xFFFD, 0xFFFE)
        .Select(static value => new Rune(value));

    public static readonly Generator<Rune> Any = Generate.Frequency(
        (15, Range('a', 'z')),
        (20, Range(' ', '~')),
        (20, Scripts),
        (10, Range(0x0300, 0x036F)), // Combining Diacritical Marks
        (10, Generate.OneOf(Range(0x1F300, 0x1F5FF), Range(0x1F600, 0x1F64F))),
        (10, Edges),
        (15, Range(0, 0x10FFFF)));

    private static Generator<Rune> Range(int min, int max) => Generate.Rune(new Rune(min), new Rune(max));
}
