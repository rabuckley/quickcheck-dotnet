using System.Text;

namespace QuickCheck.Generators;

internal static class RuneGenerator
{
    public static readonly Generator<Rune> Bmp = Generate.Frequency(
        (3, Generate.Rune(new Rune('a'), new Rune('z'))),
        (2, Generate.Rune(new Rune(' '), new Rune('~'))),
        (1, Generate.Rune(new Rune(0x0300), new Rune(0x036F))),
        (2, Generate.Rune(new Rune(0), new Rune(0xFFFF))));

    public static readonly Generator<Rune> Any = Generate.Frequency(
        (4, Bmp),
        (1, Generate.Rune(new Rune(0x10000), new Rune(0x10FFFF))));
}
