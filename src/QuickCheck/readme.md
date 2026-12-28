# QuickCheck

Property-based testing for .NET.

This package is the core library containing generators, properties, shrinking and reporting. It has no test framework dependency, so can be used anywhere. If you use xUnit v3, the [QuickCheck.Xunit.v3](https://www.nuget.org/packages/QuickCheck.Xunit.v3) package adds a `[Property]` attribute that generates a test method's parameters for you.

- [Install](#install)
- [First property](#first-property)
- [Generators](#generators)
  - [Unicode text](#unicode-text)
- [Properties](#properties)
- [Stateful testing](#stateful-testing)
- [Reproducing failures](#reproducing-failures)
  - [Remembering failures](#remembering-failures)
- [Input diagnostics](#input-diagnostics)
- [Statistics](#statistics)
- [How shrinking works](#how-shrinking-works)

## Install

```shell
dotnet add package QuickCheck
```

## First property

```csharp
using QuickCheck;

[Fact]
public void Reversing_twice_is_the_identity()
{
    Property
        .ForAll(Generate.Int32().List(), list =>
            list.AsEnumerable().Reverse().Reverse().SequenceEqual(list))
        .Assert();
}
```

The test encodes the property that _for all lists of integers, reversing twice gives back the original._ Each run tries 100 generated lists, including empty, long and full of extreme values.

To see which inputs reached a passing property, use [input diagnostics](#input-diagnostics).

When a property test fails the input that broke it is often large and contains irrelevant detail so QuickCheck shrinks it and reports the smallest input it can find that still fails:

```
Falsified after 12 tests and 34 shrinks (seed 3468194371).
  Minimal counterexample: [100]
  Original counterexample: [-3, 77, 100, 5, -19]
  Replay with: new CheckOptions { Replay = Replay.Parse("3468194371:11") }
```

## Generators

A `Generator<T>` describes how to produce values of `T`. Factories live on the static `Generate` class:

```csharp
Generate.Int32()                    // any int, biased towards small values and the extremes
Generate.Int64()                    // any long
Generate.Int32(1, 10)               // inclusive range, also available as Int64(min, max)
Generate.Integer<uint>()            // any IBinaryInteger with a full range spanning at most 64 bits
Generate.Between(1, 10)             // inclusive range; any IBinaryInteger, spanning at most 64 bits
Generate.FloatingPoint<double>()    // any double: NaN, the infinities, -0 and subnormals included, short values most often
Generate.FloatingPoint(0.0, 1.0)    // inclusive range, never NaN; any IFloatingPointIeee754 (float, Half, NFloat)
Generate.Decimal()                  // any decimal at any scale; Decimal(min, max) for a range
Generate.Boolean()
Generate.Char()                     // any UTF-16 code unit, biased towards printable ASCII
Generate.String(maxLength: 20)      // from Char(); or String(Generate.Between('a', 'z')) for an alphabet
Generate.Rune()                     // any System.Text.Rune, also Rune(min, max)
Generate.UnicodeString(maxRunes: 8) // well-formed UTF-16, up to 8 Unicode scalar values
Generate.MalformedUtf16String()     // at least one unpaired surrogate
Generate.Constant(42)
Generate.Elements("red", "green")   // pick one
Generate.Enum<DayOfWeek>()
Generate.OneOf(genA, genB)          // pick a generator uniformly
Generate.Frequency((9, common), (1, rare))
Generate.Tuple(genA, genB)
Generate.Build(genA, genB, (a, b) => new Foo(a, b))   // one value from each, combined; two to eight generators
Generate.Sequence(genA, genB)       // one value from each, as an array; any number of generators of one type
Generate.Dictionary(keys, values)   // distinct keys; see Collection sizes
Generate.CommandSequence(() => model, model => commands)   // operations against a model; see Stateful testing
Generate.AsyncCommandSequence(() => model, model => commands)   // the same, for a system whose operations are awaited
Generate.DateTime()                 // mostly 1900-2100, often round times, sometimes the bounds; DateTime(min, max) for a range
Generate.DateOnly()                 // mostly 1900-2100, sometimes the bounds
Generate.TimeOnly()                 // often round, sometimes the bounds
Generate.DateTimeOffset()           // any whole-minute offset, mostly whole hours; sometimes the bounds verbatim
Generate.DateTimeOffset(offset)     // every instant that one offset can represent
Generate.TimeZone(zones)            // one of the supplied TimeZoneInfo values
Generate.AmbiguousTime(zone, min, max) // repeated wall times, inclusive local dates
Generate.InvalidTime(zone, min, max)   // skipped wall times, inclusive local dates
Generate.TransitionInstant(zone, min, max) // offset changes and adjacent ticks, inclusive UTC dates
Generate.TimeSpan()                 // either sign; whole ticks, ms, seconds, minutes, hours or days
Generate.Guid()
```

With `using static QuickCheck.Generate;`, the names `Int32`, `Int64`, `DateTime`, `TimeSpan`, `Guid`, `Decimal`, `String`, `Rune` and `Enum` resolve to factories in expression position. As a result, expressions like `Int32.MaxValue` and `DateTime.UtcNow` fail to compile. Call the factories through `Generate.` instead, or write `int.MaxValue` and `System.DateTime.UtcNow` where you need both.

Generators compose. Combinators are extension members on `Generator<T>` which means LINQ query syntax works:

```csharp
var evens = Generate.Integer<int>().Select(x => x * 2);
var nonEmpty = Generate.String().Where(s => s.Length > 0);
var lists = Generate.Between(0, 100).List(minLength: 1, maxLength: 10);
var arrays = Generate.Boolean().Array();
var memory = Generate.Integer<byte>().Memory();
var sets = Generate.Between(0, 100).HashSet(minLength: 1, maxLength: 8);
var maybe = Generate.String().OrNull();          // reference types; null 10% of the time
var maybeInt = Generate.Integer<int>().Nullable(); // value types

// Dependent generation: a slice whose bounds lie inside its array.
var slices =
    from array in Generate.Integer<int>().Array(minLength: 1)
    from start in Generate.Between(0, array.Length - 1)
    from length in Generate.Between(0, array.Length - start)
    select (array, start, length);
```

### Mutable inputs

QuickCheck rebuilds a counterexample by running its generator again with the same choices. If the property modifies a fixed input, use a factory that creates a fresh copy on every draw, including any nested objects the property modifies.

```csharp
var items = Generate.Fresh(() => new List<int> { 42 });
var result = Property.ForAll(items, xs =>
{
    xs.Clear();
    return false;
}).Check();

// result.Minimal.Value contains 42.
```

`Generate.Constant(new List<int> { 42 })` would share one list across draws. Clearing it would leave later examples and the reported counterexample empty. The same applies to shared references picked by `Generate.Elements`.

### Custom types

Build a generator for your own types out of generators for their members. `Generate.Build` draws one value from each member generator, in order, and passes them to a function:

```csharp
Generator<Money> money = Generate.Build(
    Generate.Between(0L, 1_000_000L),
    Generate.Elements("GBP", "USD"),
    (amount, currency) => new Money(amount, currency));
```

Overloads take two to eight generators. For more, nest a `Build`, or use `Generate.Sequence`, which draws one value from each of any number of generators of one type into an array.

The members are drawn independently. When a relation ties two of them together, such as a lower bound that must not exceed an upper bound, filter the pair before building it rather than guarding in the constructor, so that the shrinker never proposes a pair the type refuses:

```csharp
Generator<Interval> intervals = Generate.Tuple(Generate.Between(0, 100), Generate.Between(0, 100))
    .Where(pair => pair.Item1 <= pair.Item2)
    .Select(pair => new Interval(pair.Item1, pair.Item2));
```

When a later draw depends on an earlier value, `Generate.From` hands you a `ChoiceSource` to draw from in whatever order the type needs:

```csharp
Generator<Money> roundMoney = Generate.From(source =>
{
    var currency = source.Draw(Generate.Elements("GBP", "JPY"));
    var unit = currency == "JPY" ? 1L : 100L;
    return new Money(unit * source.Draw(Generate.Between(0L, 10_000L)), currency);
});
```

You get shrinking here for free. Shrinking works on the choices drawn from the `ChoiceSource`, not on the resulting value, so it needs no knowledge of `Money` (see [How shrinking works](#how-shrinking-works)).

A type can declare its own default generator by implementing `IArbitrary<T>`, a single static `Arbitrary` property. That gives the generator a conventional home (`Property.ForAll(Money.Arbitrary, ...)`), and the xUnit adapter picks it up for parameters of that type:

```csharp
public readonly record struct Money(decimal Amount) : IArbitrary<Money>
{
    public static Generator<Money> Arbitrary { get; } =
        Generate.Between(0, 1_000_000).Select(cents => new Money(cents / 100m));
}
```

### Recursive types

`Generate.Recursive` builds a generator for a type that contains itself. Give it a generator for the base case and a function that wraps one more level around an inner generator:

```csharp
abstract record Expression;
sealed record Literal(int Value) : Expression;
sealed record Add(Expression Left, Expression Right) : Expression;

var expressions = Generate.Recursive(
    Generate.Integer<int>().Select(Expression (value) => new Literal(value)),
    inner => Generate.Build(inner, inner, Expression (left, right) => new Add(left, right)));
```

Values nest at most five levels deep unless you pass `maxDepth`, and they shrink towards the base case.

For types that refer to each other, use `Generate.Deferred`. It takes a factory and only calls it on the first draw, so generator methods can call each other without recursing forever at construction:

```csharp
sealed record Print(Expression Value);
sealed record Block(Print[] Body, Expression Result) : Expression;

static Generator<Expression> Blocks() => Generate.Frequency(
    (3, Generate.Integer<int>().Select(Expression (value) => new Literal(value))),
    (1, Generate.Deferred(() => Generate.Build(
        Prints().Array(maxLength: 3), Blocks(), Expression (body, result) => new Block(body, result)))));

static Generator<Print> Prints() => Blocks().Select(value => new Print(value));
```

`Deferred` does not limit the depth itself, so weight the base case to make generation terminate, and list it first because shrinking moves towards the first generator. An example that nests more than 1,000 draws is discarded. One level of a recursive type usually takes several draws.

### Unicode text

`Generate.Char()` draws any UTF-16 code unit. `Generate.String()` draws those units independently, so it can produce unpaired surrogates. For text that must round-trip through a strict encoder, use `Generate.UnicodeString()`.

| Generator | Default bounds (inclusive) | What shrinking preserves |
| --- | --- | --- |
| `String()` | 0–64 UTF-16 code units | The bounds on `string.Length` |
| `UnicodeString()` | 0–64 Unicode scalar values | Well-formed UTF-16 and the bounds on `text.EnumerateRunes().Count()` |
| `MalformedUtf16String()` | 1–64 UTF-16 code units | At least one unpaired high or low surrogate and the bounds on `string.Length` |

`Generate.Rune()` can draw any Unicode scalar, including unassigned code points and noncharacters. It chooses a source on each draw. These weights describe the branches, which overlap because the last one covers the entire scalar range.

| Weight | Source |
| ---: | --- |
| 35% | Printable ASCII, favouring lowercase letters |
| 20% | Selected Greek, Cyrillic, Arabic, Devanagari, Hiragana and Han ranges |
| 10% | Combining Diacritical Marks (U+0300–U+036F) |
| 10% | Pictographs and emoticons (U+1F300–U+1F64F) |
| 10% | Encoding boundaries, whitespace, joiners, directional controls and other edge values |
| 15% | All Unicode scalars |

Shrinking aims for `a`. A bounded `Generate.Rune(min, max)` skips U+D800–U+DFFF and shrinks towards `min`. Reports show a rune as a code point such as `U+1F600`.

```csharp
using System.Text;

var supplementary = Generate.Rune(new Rune(0x10000), new Rune(0x10FFFF));
var pairs = Generate.UnicodeString(supplementary, minRunes: 2, maxRunes: 2);
var utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);
Property.ForAll(pairs, text =>
    text.Length == 4 && text == utf8.GetString(utf8.GetBytes(text))).Assert();
```

Use `minRunes` and `maxRunes` for `UnicodeString`. Each supplementary scalar takes two UTF-16 code units. Shrinking removes or replaces whole scalars, so it cannot split a pair.

**Choose your own alphabet.** Pass a rune generator to replace the default distribution. For example, give lowercase ASCII letters nine times the weight of the two accented letters together. Each position draws independently. To mix whole categories of strings, apply `Frequency` to string generators instead.

```csharp
var letters = Generate.Rune(new Rune('a'), new Rune('z'));
var accents = Generate.Elements(new Rune('é'), new Rune('ñ'));
var alphabet = Generate.Frequency((9, letters), (1, accents));
var names = Generate.UnicodeString(alphabet, minRunes: 1, maxRunes: 12);
```

**Test malformed input.** `MalformedUtf16String` reserves one code unit for an unpaired surrogate. It draws each surrounding unit from `Char()` two times in three and from the surrogate range one time in three. This exercises repeated and reversed surrogates as well as valid pairs next to errors. If the chosen insertion would form a pair, the generator moves the surrogate to a safe end. Bounds apply to the final `string.Length`, with a minimum of one.

```csharp
var lone = Generate.MalformedUtf16String(maxLength: 1);
var oneError = Generate.MalformedUtf16String(Generate.Between('a', 'z'), 4, 4);
var runs = Generate.MalformedUtf16String(Generate.Between('\uD800', '\uDFFF'), 2, 8);
var mixedInputs = Generate.Frequency((9, Generate.UnicodeString()), (1, oneError));
```

Use a surrogate-free alphabet for exactly one error. To force a particular sequence or error position, compose known pieces, for example `names.Select(name => name + "\uD800")` for a trailing high surrogate. Put the simplest failing case first when weighting generators because shrinking favours earlier branches.

On .NET 11, `System.Text.Unicode.Utf16.IsValid(text)` checks well-formedness directly. `Utf16.IndexOfInvalidSubsequence(text)` gives the first invalid UTF-16 code unit's index, or `-1` for valid input. When iterating `RunePosition.EnumerateUtf16(text)`, use `WasReplaced` to distinguish an invalid sequence from a literal U+FFFD. Both decode to the same rune.

A grapheme cluster can contain several scalars. Generate the pieces together to keep the structure you need during shrinking. Here `combining` always has a base letter and one to three combining marks, `cluster` is one text element, and `mixed` pairs a Latin letter with a Greek, Cyrillic, Arabic or Han character.

```csharp
var marks = Generate.String(Generate.Elements("\u0301\u0308\u0327"), minLength: 1, maxLength: 3);
var combining = Generate.Build(Generate.Elements("ae"), marks, (letter, accents) => letter + accents);
var cluster = Generate.OneOf(combining, Generate.Elements("🇬🇧", "👩\u200D💻", "👍🏽"));
var mixed = Generate.Build(Generate.Elements("ab"), Generate.Elements("ΩЖش漢"), (x, y) => $"{x}{y}");

Property.ForAll(cluster, text =>
    System.Globalization.StringInfo.ParseCombiningCharacters(text).Length == 1).Assert();
```

For normalization, choose inputs with known compositions and compatibility mappings. Use `FormC`, `FormD`, `FormKC` or `FormKD`. Applying `Normalize` to the whole string in `Select` reapplies the form after every shrink. Normalization can change the scalar count.

```csharp
var inputs = Generate.Elements("e\u0301", "é", "각", "ﬁ", "①");
var form = NormalizationForm.FormKC;
var normalized = inputs.Select(text => text.Normalize(form));
Property.ForAll(normalized, text => text.IsNormalized(form)).Assert();
```

The built-in generators use fixed scalar ranges. The recipes that call `StringInfo` or `Normalize` rely on the runtime's Unicode data and globalization settings. Their results can vary across environments, including on replay. Some platforms reject noncharacters such as U+FFFE during normalization even though they are valid scalars.

### Floating point

`Generate.FloatingPoint<T>()` and `Generate.FloatingPoint(min, max)` support IEEE 754 types that implement `IFloatingPointIeee754<T>` and `IMinMaxValue<T>`. These include `double`, `float`, `Half` and `NFloat`. On .NET 11 you can also use `BFloat16`, `Decimal32`, `Decimal64` and `Decimal128` from `System.Numerics`. For C# `decimal`, use `Generate.Decimal()`.

A value is drawn as an integer significand times a power of the radix (2 for binary types, 10 for decimal types), small exponents and short significands most often, so values print short: about 60% of doubles are integers and about a third have an exponent within ±7 (values like 0.375, 1.5 and 96). The rest spread over the whole exponent range, so about 8% are above 1e100, 2% are subnormal and 2.5% are non-finite.

The full-range generator forces NaN, both infinities, `MinValue`, `MaxValue`, `Epsilon` of either sign and -0.0 one draw in sixteen between them. A bounded range forces its bounds and whichever of those lie within it, never produces NaN, and produces an infinity only when that bound is infinite. Bounds are sign-aware for zero: `FloatingPoint(0.0, 10.0)` never yields -0.0. The sign is drawn uniformly when the range spans zero, however narrow a side is, so `FloatingPoint(-0.0, 10.0)`, whose negative side holds nothing but -0.0, yields -0.0 half the time.

```csharp
var probabilities = Generate.FloatingPoint(0.0, 1.0);
var finite = Generate.FloatingPoint(double.MinValue, double.MaxValue);
var prices = Generate.Decimal(0.01m, 1000m);
```

Shrinking lowers the exponent before the significand, so a shrunk value is an integer or a short fraction: the minimal counterexample of `Generate.FloatingPoint<double>()` is `0`, of `FloatingPoint(0.3, 0.9)` is `0.5`, and a failure that depends on a threshold can end on a round value just past it (`x <= 100` ends on 101 for most seeds and 128 for some). `Generate.Decimal()` draws the scale as well, so cohort members such as `1.0m` and `1.00m` both appear, and it shrinks towards `0m`.

Reports print floating-point values in their shortest round-trip form (`0.1`, `5E-324`, `-0`, `NaN`, `Infinity`) and decimals with their scale (`1.00`).

### Dates and times

`DateTime`, `DateTimeOffset`, `DateOnly` and `TimeOnly` are drawn component by component rather than as a uniform tick count, so shrinking reads naturally: the year shrinks towards 2000, the other components towards their minimum, and a time drops its detail (ticks, then milliseconds, seconds, minutes) before it shrinks what is left. The year is in 1900 to 2100 three draws in four and anywhere in 1 to 9999 otherwise, and a time is midnight or a whole hour, minute, second or millisecond five draws in six (four in five for `TimeOnly`). The minimal counterexample of `Generate.DateTime()` is `2000-01-01T00:00:00`. Dates are uniform over the range: a year or month gets its share of the range's days rather than an equal share of draws, so an unforced draw of `Generate.DateTime(2024-01-01, 2025-01-01)` lands on 2025 about one time in 370, not one in two. Forcing then lifts a bound above its share: 2025-01-01 comes up about one draw in 16, because the year draw snaps to the ends of its own range as often as the whole date is forced to a bound. A `DateTime` bound gets a whole day's weight even where only part of that day is in range, so a bound date is at most a day's share too common.

Drawing each component on its own means a particular value such as the upper bound almost never appears by chance, so one draw in sixteen is forced to the range's lower or upper bound instead (`DateTimeOffset` forces its bounds verbatim, so a bound written at `+05:30` appears at `+05:30`). A forced bound goes through the same components as any other value, so it shrinks the same way, and an off-by-one at `max` fails within a few dozen examples rather than never.

`Generate.DateTime(kind)` gives every value the one `DateTimeKind` (`Unspecified` by default), and `Generate.DateTime(min, max)` takes it from the bounds, which have to agree. So `Generate.DateTime(utcMin, utcMax)` produces UTC values, and a system under test that calls `ToUniversalTime` on them stays inside the window you asked for. For a mix of kinds, draw the kind first:

```csharp
var anyKind = Generate.Enum<DateTimeKind>().SelectMany(kind => Generate.DateTime(kind));
```

`Generate.DateTimeOffset(min, max)` compares its bounds as instants and draws the offset independently of them: any whole minute from -14:00 to +14:00 that keeps the local clock time inside `DateTime`'s range, whole hours three draws in four. Pass an offset to fix it instead:

```csharp
var inIndia = Generate.DateTimeOffset(TimeSpan.FromHours(5.5));
```

A fixed offset trims whichever end of the range would push the local clock time past `DateTime`'s: `inIndia` stops 5:30 before `DateTimeOffset.MaxValue`, where the local time reaches `DateTime.MaxValue`, and a negative offset trims the early end instead. An offset that leaves nothing of `min`..`max` throws at the call site rather than part way into a run.

`Generate.TimeSpan()` picks a unit (ticks, milliseconds, seconds, minutes, hours or days) and then a whole number of it of either sign, small counts most often, so spans of every scale appear and a shrunk span is a round one.

Reports print dates and times in ISO form down to the tick (`2000-01-01T00:00:00.0000001`), since the default `DateTime` and `TimeOnly` formats would hide the fraction.

### Time zone transitions

A clock that moves back can show the same wall time twice. To test both interpretations, pair the local time with each reported offset and check that the resulting instant maps back to the same local time.

```csharp
var min = new DateOnly(2024, 1, 1);
var max = new DateOnly(2024, 12, 31);
var zones = Generate.TimeZone(
    TimeZoneInfo.FindSystemTimeZoneById("America/New_York"),
    TimeZoneInfo.FindSystemTimeZoneById("Australia/Lord_Howe"));

var overlaps =
    from zone in zones
    from local in Generate.AmbiguousTime(zone, min, max)
    select (zone, local);

var (chosen, wall) = overlaps.Sample(count: 1, seed: 42).Single();
var instants = chosen.GetAmbiguousTimeOffsets(wall)
    .Select(offset => new DateTimeOffset(wall, offset).ToUniversalTime())
    .Where(instant => TimeZoneInfo.ConvertTime(instant, chosen).DateTime == wall)
    .Order().ToArray();
// Check instants.Length == 2 before comparing the two interpretations.
```

`AmbiguousTime` and `InvalidTime` return `DateTimeKind.Unspecified` values on the requested local dates. They preserve `IsAmbiguousTime` or `IsInvalidTime` during shrinking. A gap or overlap can be shorter than an hour, as on Lord Howe Island. To test the switch itself, `TransitionInstant` draws a UTC `DateTimeOffset` at the change or one tick on either side. Both the change and the drawn instant must fall within the inclusive UTC dates.

For historical overlaps, `IsAmbiguousTime` can return `true` even when one of the offsets from `GetAmbiguousTimeOffsets` fails the round-trip check above. For example, this occurs on Linux with .NET 10 in `America/Scoresbysund` on 29 October 2023. `AmbiguousTime` preserves the runtime's classification, so the filtered array can contain fewer than two instants.

Each factory checks the zone's rules at construction and throws `ArgumentException` if no matching transition exists. In a query like the one above, the inner generator is constructed when the zone is drawn, so supply zones that all have a match. Some historical offset changes have no corresponding gap or overlap according to .NET.

`TimeZone` snapshots the supplied sequence, chooses uniformly and shrinks towards the first entry. Keep its order stable for replay. System zone IDs and rules depend on the platform and installed time zone data. Runtime versions can also disagree about historical transitions, as described in the [.NET 11 time zone notes](https://github.com/dotnet/core/blob/main/release-notes/11.0/preview/preview1/libraries.md#timezone-improvements). An update can change the result for the same seed. For reproducible tests, use `TimeZoneInfo.CreateCustomTimeZone` with fixed adjustment rules.

### Edge values

A generator forces only the values it can derive from its bounds and its type: the ends of the range, the type's `MinValue` and `MaxValue`, zero or the shrink target, and the ends of each component's natural range. It never forces a value because code is known to get it wrong, such as a date that breaks hand-rolled leap-year code or an epoch some code treats as unset, so each generator's doc comment can name everything it forces. Values that matter to your domain are yours to add, and `Generate.Frequency` is the way:

```csharp
var timestamps = Generate.Frequency(
    (15, Generate.DateTime()),
    (1, Generate.Constant(DateTime.UnixEpoch)));
```

A failure found through the constant branch minimises to that constant rather than to a component-shrunk value, which for a probe is usually the answer you wanted.

### Collection sizes

`List`, `Array`, `Memory`, `String`, `UnicodeString`, `HashSet`, and `Dictionary` default to lengths between 0 and 64, but they do not draw uniformly from that range. They aim for an average length of about `minLength + 5` (or `2 * minLength`, if that is larger), never more than the middle of the range, and longer collections get rarer geometrically. This keeps examples small enough to run and shrink quickly. When length matters to your property, raise `minLength` rather than `maxLength` and use [`Classify`](#statistics) to check the distribution you are actually getting.

For `HashSet` and `Dictionary` the length counts distinct elements or keys, under the type's default equality. Each new element or entry draws up to ten candidates, skipping duplicates (and null keys). Once the collection holds `minLength` entries, ten skips end it, so a small domain caps the size rather than failing: `Generate.Boolean().HashSet()` stops at two elements and never discards. Before that, ten skips discard the example, so a `minLength` above the number of distinct values the generator can produce discards every example.

### Sampling

`generator.Sample(count, seed)` returns what a generator produces so you can view the output of your generators.

```csharp
foreach (var example in slices.Sample(count: 5, seed: 1))
{
    Console.WriteLine(ValueFormatter.Format(example));
}
```

To print them as a check with your own `ReportOptions` would, pass those too: `ValueFormatter.Format(example, reportOptions)`.

### Inspecting a generator

Use `Inspect` with a projection to answer a question about a generator before writing a property. For example, how long are the lists?

```csharp
var lists = Generate.Integer<int>().List();
var lengths = lists.Inspect(xs => xs.Count, count: 100, seed: 42);
Console.WriteLine(lengths);
// Accepted 100 of 100 samples, discarded 0 (seed 42). 0–17, p25 1, median 3, p75 8, p95 13, 17% zero, non-zero 1–17, median 5, p95 13
```

The draws match `Sample` with the same count and seed. If the generator runs out of attempts, `Inspect` returns the partial distribution with `IsComplete == false`. Check `AcceptedCount` and `DiscardsByReason`. Projection errors propagate.

Project a fixed-width integer, `decimal`, `Half`, `float`, `double`, boolean, enum, string or a nullable form of these. Other projection types throw `NotSupportedException`.

- `Distribution.Percentile(90)` returns an exact nearest-rank observation in its original numeric type. The median takes the lower middle of an even sample. Numeric ranges and percentiles exclude nulls, NaNs and infinities and are null without finite data. `NonFiniteCount` counts NaNs and infinities. When zeros dominate, use `NonZeroMinimum`, `NonZeroMedian`, `NonZeroP95` and `NonZeroMaximum` to see the remaining values.
- `Distribution.Frequencies` shows the 16 most frequent categories, breaking ties by ordinal key. Projected strings are kept verbatim. `OtherCount` counts the rest. Inspection counts every distinct category, so memory use grows with the number of distinct keys.
- `GeneratorInspection.EffectiveCategoryCount` is the equivalent number of equally common categories, calculated as `1 / sum(p²)` over **all** non-null categories. A 50/50 split gives 2 and a 99/1 split gives about 1.02. The result is null for numbers or when no category was observed.

## Properties

`Property.ForAll` pairs one to three generators with a body. The body can indicate failure either by returning false or throwing an exception.

```csharp
Property.ForAll(Generate.Integer<int>(), Generate.Integer<int>(), (a, b) => a + b == b + a).Assert();

Property.ForAll(Generate.String(), s =>
{
    var roundTripped = Decode(Encode(s));
    Assert.Equal(s, roundTripped);
}).Assert();
```

Two ways to run a property:

- `Assert(options)` throws `PropertyFailedException` on any outcome other than `Passed`. The exception message is the report shown above.
- `Check(options)` returns a `PropertyResult<T>` without throwing with some extra useful information. `result.ThrowIfFailed()` turns it back into the exception, and `result.ToString()` is the report.

Either way, a generator that throws ends the check like any other failure rather than escaping it: the outcome is `GenerationFailed`, `result.GenerationException` is what it threw, and the report carries the seed and a replay token for the draw.

### Preconditions

`Property.Assume(condition)` discards the current example when a precondition does not hold. Prefer a generator that only produces valid inputs. Note that a property that discards too much is reported as `Exhausted` rather than passing on only a few examples, with the estimated discard rate in the report.

A generator is held to the same rule: it must return a value or discard the example, with `Property.Assume` or `Where`. Any other exception it throws is a defect in the generator, not an input the check tolerates, so it ends the check.

### Explicit examples

Use `Example(value)` to keep testing a specific input after a generator changes. A replay token identifies a position in a seeded sequence, so changing a generator can change which input the token selects. For multiple generators, pass a tuple.

```csharp
Property
    .ForAll(Generate.Integer<int>(), Generate.Integer<int>(), (a, b) => _ = a / b)
    .Example((0, 0))
    .Assert();
```

QuickCheck runs explicit examples in the order you add them, before generating any values. The first failure ends the check.

- Explicit examples don't count towards `RunCount` or `Classify` statistics. They can fall outside the generator's range.
- If `Property.Assume` discards an explicit example, the report counts it as skipped.
- Use `result.IsFalsified && result.Minimal.IsExplicit` to detect a failing explicit example. QuickCheck reports the input as the test left it, without shrinking. `result.TestsRun` is 0 and `result.Replay` is null.

Replay runs only the example its token identifies. If you combine `CheckOptions.Replay` with explicit examples, `Check` throws `ArgumentException`.

### Reading counterexamples

You can often copy integers, `bool`, `char`, strings, tuples and collections into `Example`. Write C# expressions for object instances, `DateTime`, `decimal`, `NaN`, `Infinity` and `-Infinity`. Use `-0.0` for negative zero because C# reads the report's `-0` as positive zero.

For plain classes and structs, including records, the report uses your `ToString` override if you supply one. Otherwise it reads public instance fields and calls public getters, skipping indexers. For example, a basket might print as `Basket { Count = 0, Discount = 5 }`.

If a getter throws, the report shows `<threw ExceptionType: message>` for that property and continues with the others. Other formatting errors replace the value with `<Name threw ExceptionType: message>`.

If an object refers back to itself, directly or indirectly, the reference prints as `<cycle>`. Beyond `ValueFormatter.MaxDepth`, nested structures print as `…`.

The report prints up to `ReportOptions.MaxItems` items per collection. For arrays and standard collections such as `List<T>`, it counts omitted items, for example `… 50 more`. Other sequences may never end, so the report marks omissions with `…` alone.

### Formatting your own types

If `ToString` rounds a value, use a formatter to print the exact input as a C# expression you can paste into `Example`.

```csharp
var formatters = ReportFormatters.Empty
    .Add<Matrix>(m => $"new({m.A:R}, {m.B:R}, {m.C:R}, {m.D:R})");

Property
    .ForAll(matrices, m => m.Determinant != 0)
    .Assert(new CheckOptions { Report = new ReportOptions { Formatters = formatters } });
```

A formatter overrides built-in formats and applies to derived types and nested values, including object members. The last matching formatter wins, so register base types first. Formatters run under the invariant culture. `null` always prints as `null`.

A formatter can take a `ReportFormatContext` as its second argument. `Format` considers all formatters for a nested value. `FormatDefault` considers only earlier formatters for the current value or a changed copy. Nested values still use the full set.

```csharp
var formatters = ReportFormatters.Empty
    .Add<Box>((box, context) => $"Box({context.Format(box.Content)})")
    .Add<Order>((order, context) => $"{context.FormatDefault(order)} (total {order.Total})")
    .Add<User>((user, context) => context.FormatDefault(user with { Password = "***" }));
```

### Options

Configure via `CheckOptions`. Only set what you need:

| Option               | Default   | Effect                                                                                                                    |
| -------------------- | --------- | ------------------------------------------------------------------------------------------------------------------------- |
| `RunCount`           | 100       | Examples to try before passing; the fewest that must pass when `MinDuration` or `CoverageConfidence` is set.              |
| `MinDuration`        | 0         | Keeps generating examples for at least this long; see [Running for a fixed time](#running-for-a-fixed-time).              |
| `Seed`               | random    | Fixes the sequence of fresh examples. The report prints the seed used.                                                     |
| `Replay`             | none      | Runs only one specific example from an earlier report; see [Reproducing failures](#reproducing-failures).                 |
| `FailureStore`       | none      | [Remembers failures](#remembering-failures) across checks and retries them before fresh generation.                       |
| `MaxDiscardRatio`    | 10        | Discards allowed per passed example before the check is `Exhausted`, or sooner once that outcome is all but certain.      |
| `MaxShrinkAttempts`  | 10,000    | Candidates the shrinker may try; 0 disables shrinking.                                                                    |
| `MaxShrinkWork`      | 5,000,000 | Total choices shrinking may replay, which bounds the work one very large counterexample can cost.                         |
| `Diagnostics`        | false     | [Show input distributions, warnings and discard reasons](#input-diagnostics). |
| `MeasureTime`        | false     | [Measure generation, body and shrinking time](#measuring-execution-time). |
| `CoverageConfidence` | none      | Checks `Cover` requirements to a stated certainty and fails on a known miss; see [Checking coverage](#checking-coverage). |
| `Report`             | see right | How the report prints values. `Formatters` [formats your own types](#formatting-your-own-types); `MaxItems` (100) limits the items printed from each collection. |

### Running for a fixed time

A nightly run can afford more than 100 examples, but the right `RunCount` depends on the property and the machine. Set `MinDuration` to say how long to keep going instead:

```csharp
Property.ForAll(generator, body).Assert(new CheckOptions { MinDuration = TimeSpan.FromSeconds(20) });
```

The check passes once `RunCount` examples have passed and the time is up. The seed still fixes the sequence, so a faster machine checks more of the same examples, and a failure replays from its token as usual. Pinned examples and shrinking are not counted in the time, and an example that is running when the time is up runs to completion. The report gives the number of examples that passed.

### Cancellation

`Assert` and `Check` take a `CancellationToken`. It aborts the check between examples and between shrink attempts, throwing rather than reporting a result. The body is not given the token, so a long-running body runs to completion. A body that throws `OperationCanceledException` while that token is cancelled aborts the check rather than being recorded as a counterexample.

### Asynchronous bodies

`ForAll` with a `Task`-returning body gives an `AsyncProperty<T>` with `CheckAsync` and `AssertAsync`; examples are awaited one at a time so shrinking stays deterministic.

```csharp
await Property.ForAll(Generate.String(), async s => Assert.Equal(s, await RoundTripAsync(s))).AssertAsync();
```

Make sure to await the result.

## Stateful testing

A property over one value says little about a system with state. Whether `Delete` is valid depends on the `Put`s before it, and what `Get` should return depends on both. Stateful testing makes the property range over a sequence of operations. You describe each operation as a command against a model, a simplification of the system that is enough to say which commands are valid and what the system should answer, and the property runs a generated sequence against the real system, comparing as it goes. The model is not a second implementation: a `Dictionary` is a fine model of a database.

Implement `ICommand<TModel, TSystem>` for each operation. `Precondition(model)` returns whether the command can run in that state and defaults to `true`. `Run(model, system)` checks the real system against the model's state before the command. `Update(model)` returns the new state, which can be the same object for a mutable model.

```csharp
using Command = QuickCheck.ICommand<Dictionary<int, int>, Store>;

sealed record Put(int Key, int Value) : Command
{
    public Dictionary<int, int> Update(Dictionary<int, int> model) { model[Key] = Value; return model; }
    public void Run(Dictionary<int, int> model, Store store) => store.Put(Key, Value);
}

sealed record Get(int Key) : Command
{
    public Dictionary<int, int> Update(Dictionary<int, int> model) => model;
    public void Run(Dictionary<int, int> model, Store store) =>
        Assert.Equal(model.GetValueOrDefault(Key), store.Get(Key));
}

sealed record Delete(int Key) : Command
{
    public bool Precondition(Dictionary<int, int> model) => model.ContainsKey(Key);
    public Dictionary<int, int> Update(Dictionary<int, int> model) { model.Remove(Key); return model; }
    public void Run(Dictionary<int, int> model, Store store) => store.Delete(Key);
}

static Generator<Command> Next(Dictionary<int, int> model) => Generate.Frequency(
    (3, Generate.Build(Generate.Between(0, 3), Generate.Between(0, 100), Command (key, value) => new Put(key, value))),
    (2, Generate.Between(0, 3).Select(Command (key) => new Get(key))),
    (1, Generate.Between(0, 3).Select(Command (key) => new Delete(key))));

[Fact]
public void Store_agrees_with_a_dictionary() =>
    Property.ForAll(
        Generate.CommandSequence(() => new Dictionary<int, int>(), Next),
        sequence => sequence.Run(new Store(), (model, store) => Assert.Equal(model.Count, store.Count)))
    .Assert();
```

`Generate.CommandSequence(initialModel, command, maxLength)` generates a sequence by advancing the model alone. For each step it calls `command` with the current model, draws a command from the generator it returns, redraws up to ten times while the precondition rejects it, and applies `Update`. `Run` is never called while generating. Ten rejections discard the example, so a specification with a state that offers no valid command shows up as discards rather than as short sequences; to end a sequence on purpose in a terminal state, return `null` from `command`. A sequence nearly always has `maxLength` commands (50 by default), because each step continues with probability 1 − 2⁻¹⁶, and the shrinker rather than the length draw finds the shortest failing prefix.

`sequence.Run(system, invariant)` runs the commands in order against a fresh model from `initialModel`: `Run`, then `Update`, then the invariant, which is also checked before the first command. It returns the final model.

Suppose `Put` ignores a write to a key that already holds a value. The 50-command original shrinks to three:

```
Falsified after 1 tests and 56 shrinks (seed 2024).
  Minimal counterexample: Put { Key = 0, Value = 0 }
    Put { Key = 0, Value = 1 }
    Get { Key = 0 }
    threw Xunit.Sdk.EqualException: Assert.Equal() Failure: Values differ
    Expected: 1
    Actual:   0
  Original counterexample: Put { Key = 3, Value = 4 }
    Get { Key = 0 }
    Put { Key = 3, Value = 70 }
    …
  Replay with: new CheckOptions { Replay = Replay.Parse("2024:0") }
```

Shrinking deletes the commands the failure does not need and shrinks the arguments of the ones that remain. Every candidate is generated afresh against the model, so a precondition is re-evaluated in the shrunk state: `Delete` never runs on a key the model does not hold, however the sequence around it has been cut.

### Writing commands

**Return type.** `Generate.Between(0, 3).Select(key => new Get(key))` is a `Generator<Get>`, which is not a `Generator<Command>`. Name the return type on the lambda, `Command (key) => new Get(key)`, as the `Expression` example does.

**One shape in every state.** Have `command` return a generator of the same shape whatever the model holds. The shrinker deletes a step by removing its choices, and the steps after it are then regenerated from the choices they already had; a step whose layout depends on the model reads those choices as something else and the deletion is rejected. Where a command has no valid argument in some state, keep it in the `Frequency` and let its precondition reject it, or draw from a placeholder, rather than leaving it out. `Frequency` and `OneOf` shrink towards their first generator, so list the command that is always applicable first.

**Keys, not objects.** Every run of a sequence, including each replay while shrinking, starts from a new model, so a command may hold only what is equal across replays: a key, an id, or a value drawn from an immutable model. With a mutable model, never hold an object taken out of it. `Generate.Elements(model.Values)` into `Withdraw(Account Account, int Amount)` compiles and runs, but the account is the generation-time object, `Update` mutates it instead of the model being run, and the assertion fails on a nonsense minimum. Hold the key and look it up in the `model` argument of `Run`. For the same reason `initialModel` must return an equal model on every call.

### Handles and ids

A system that hands out handles (a file handle, a connection, a row id) cannot be modelled by holding them, because real results do not exist when the sequence is generated. Let the model assign sequential ids and let the system side map them to real handles as `Open` runs:

```csharp
sealed class Handles
{
    public int Next { get; set; }
    public List<int> Open { get; } = [];
}

sealed record Open : ICommand<Handles, Files>
{
    public Handles Update(Handles model) { model.Open.Add(model.Next); model.Next++; return model; }
    public void Run(Handles model, Files files) => files.ByModelId[model.Next] = files.Open();
}

sealed record Write(int Id) : ICommand<Handles, Files>
{
    public bool Precondition(Handles model) => model.Open.Contains(Id);
    public Handles Update(Handles model) => model;
    public void Run(Handles model, Files files) => files.Write(files.ByModelId[Id]);
}

static Generator<ICommand<Handles, Files>> Next(Handles model) => Generate.Frequency(
    (2, Generate.Constant<ICommand<Handles, Files>>(new Open())),
    (1, Generate.Elements(model.Open.AsEnumerable().Reverse().DefaultIfEmpty(-1))
        .Select(ICommand<Handles, Files> (id) => new Write(id))));
```

`Files` is the system under test with a `Dictionary<int, FileHandle>` from model id to real handle beside it. `Open` knows its id because `Run` sees the model before the command, where `Next` is the id `Update` is about to assign. The open ids are listed newest first because `Elements` shrinks towards its first item: a command that refers to the newest handle lets the shrinker delete the earlier `Open`s, where one that refers to the oldest keeps them all. The `-1` placeholder keeps the generator the same shape when nothing is open, and the precondition rejects it.

### Asynchronous systems

Use `IAsyncCommand<TModel, TSystem>` for asynchronous operations. It has the same `Precondition` and `Update` members as `ICommand`, with `Task RunAsync(model, system)` in place of `Run`. Generate sequences with `Generate.AsyncCommandSequence`.

`sequence.RunAsync(system, invariant)` awaits each command, updates the model, then checks the invariant. The invariant runs before the first command too, and may be synchronous or return a `Task`. Each operation completes before the next begins. Pass the returned task directly to `Property.ForAll`:

```csharp
using Command = QuickCheck.IAsyncCommand<Dictionary<int, int>, AsyncStore>;

sealed record Put(int Key, int Value) : Command
{
    public Dictionary<int, int> Update(Dictionary<int, int> model) { model[Key] = Value; return model; }
    public Task RunAsync(Dictionary<int, int> model, AsyncStore store) => store.PutAsync(Key, Value);
}

sealed record Get(int Key) : Command
{
    public Dictionary<int, int> Update(Dictionary<int, int> model) => model;
    public async Task RunAsync(Dictionary<int, int> model, AsyncStore store) =>
        Assert.Equal(model.GetValueOrDefault(Key), await store.GetAsync(Key));
}

sealed record Delete(int Key) : Command
{
    public bool Precondition(Dictionary<int, int> model) => model.ContainsKey(Key);
    public Dictionary<int, int> Update(Dictionary<int, int> model) { model.Remove(Key); return model; }
    public Task RunAsync(Dictionary<int, int> model, AsyncStore store) => store.DeleteAsync(Key);
}

static Generator<Command> Next(Dictionary<int, int> model) => Generate.Frequency(
    (3, Generate.Build(Generate.Between(0, 3), Generate.Between(0, 100), Command (key, value) => new Put(key, value))),
    (2, Generate.Between(0, 3).Select(Command (key) => new Get(key))),
    (1, Generate.Between(0, 3).Select(Command (key) => new Delete(key))));

[Fact]
public Task Async_store_agrees_with_a_dictionary() =>
    Property.ForAll(
        Generate.AsyncCommandSequence(() => new Dictionary<int, int>(), Next),
        sequence => sequence.RunAsync(new AsyncStore(), (model, store) => Assert.Equal(model.Count, store.Count)))
    .AssertAsync();
```

A command that needs a `CancellationToken` can obtain it from its system object. The check's cancellation token is not passed to commands.

`Precondition` and `Update` are now declared on `IModelCommand<TModel>`, the base of both command interfaces. Existing explicit implementations must change their qualifier from `ICommand<TModel, TSystem>` to `IModelCommand<TModel>`. Implicit implementations need no changes.

### Your own loop

Iterate `sequence.Commands` to control execution yourself, for example to schedule operations across replicas. Each command satisfied its precondition during generation. Shrinking still removes commands and simplifies their arguments while preserving the failure.

```csharp
foreach (var command in sequence.Commands)
{
    switch (command)
    {
        case Write write: primary.Append(write.Value); channel.Enqueue(write.Value); break;
        case Deliver: follower.Apply(channel.Dequeue()); break;
        case Drop: channel.Dequeue(); break;
    }
}
```

With the xUnit adapter, a `[Property]` parameter of type `CommandSequence<TModel, TSystem>` or `AsyncCommandSequence<TModel, TSystem>` takes its generator from a `[Generator(nameof(...))]` attribute, as any other type does.

### Statistics over sequences

`Collect` and `Cover` count each example once, so a table of command names would read 100% for every kind. Count what matters per example:

```csharp
Property.ForAll(Generate.CommandSequence(() => new Dictionary<int, int>(), Next), sequence =>
{
    Property.Collect("length", sequence.Commands.Count < 50 ? "under 50" : "50");
    Property.Cover(sequence.Commands.Any(command => command is Delete), 50, "has a delete");
    sequence.Run(new Store());
}).Assert();
```

## Reproducing failures

Every check has a seed which is printed in the report. The same seed produces the same examples on every machine and runtime. To replay a failure, pass the replay token from the report:

```csharp
Property.ForAll(generator, body).Assert(new CheckOptions { Replay = Replay.Parse("3468194371:11") });
```

A token is only good for as long as every generator in the property draws the same choices in the same order, so it is a way to look at a failure now, not a way to keep checking it. To pin a failure for good, pin the failing input with [`Example`](#explicit-examples) instead.

### Remembering failures

To retry rare failures automatically, give the property a stable, case-sensitive ID unique within a local directory.

```csharp
var store = new FailureStore(".quickcheck", "Orders.Total/v1");
Property.ForAll(generator, body).Assert(new CheckOptions { FailureStore = store });
```

QuickCheck runs pinned examples first, then saved failures in ordinal filename order, then the full run of fresh examples. `Seed` fixes the fresh sequence. Saved examples take no time out of `MinDuration` and do not affect `RunCount`, discards, coverage or statistics. `Replay` checks just its token and bypasses the store. Leaving `FailureStore` unset also avoids all store I/O.

QuickCheck saves a new token only when the property fails on a fresh example or the generator throws during fresh generation. It saves the original token before shrinking. QuickCheck never saves pinned examples.

When a saved example still fails, the report identifies it and shows its original seed and token. QuickCheck shrinks the failing value again using the current limits. If the generator throws, there is no value to shrink. A single pass or discard removes the token, even for an intermittent bug.

Tokens run against the current generator. Changing the generator can make the same token produce a different value. Change the ID to start over, or pin the exact input with `Example` to keep checking it across generator changes.

The directory resolves against the working directory when you construct the store. QuickCheck creates it on the first save. Each token is an empty file at `v1/<id hash>/<seed>-<run>.replay`, where the hash is the lowercase SHA-256 hex digest of the UTF-8 ID. Anyone with the generator and token can reproduce the input. Delete a file to forget one failure or the store's `v1` directory to forget them all.

Concurrent writers create separate files and identical tokens share one file. A simultaneous removal and save of the same token can leave it absent. QuickCheck ignores malformed or unreadable entries and reports a failed save without changing the test outcome.

## Input diagnostics

A generator can produce varied inputs while an assumption throws away every interesting case. Here the assumption accidentally selects only empty lists.

```csharp
var lists = Generate.Integer<int>().List();
var result = Property.ForAll(lists, xs =>
{
    Property.Assume(xs.Count == 0);
    return xs.AsEnumerable().Reverse().Reverse().SequenceEqual(xs);
}).Check(new CheckOptions { Seed = 42, Diagnostics = true });

Console.WriteLine(result);
result.ThrowIfFailed();
```

```text
Passed 100 tests with 445 discards (seed 42).
Input warnings
  List was empty in all 100 passes.
    95% upper confidence bound for the non-empty rate in passes  2.95%.
    Non-empty  445/545 (81.7%) at body entry, 0/100 (0%) in passes, down 81.7 percentage points.
  Discarded 445 of 545 attempts (81.7%).
Discards
  Body  445 (Property.Assume)
  5.45 attempts per fresh pass
```

Partial filtering also shows up. Change the assumption to `Property.Assume(xs.Count is 0 or 10)`. The property passes without warnings, but the proportion of non-empty lists changes substantially.

```text
    Non-empty  374/455 (82.2%) at body entry, 19/100 (19%) in passes, down 63.2 percentage points.
```

Read `result.Diagnostics.Inputs` from `Check` or `CheckAsync` for each path's `Distribution` and optional `Warning`. Observations happen before the body can mutate its input. Distributions count fresh passes only. Pins, saved retries, direct replay and shrink candidates stay separate. The report includes distributions on a pass, exhaustion or insufficient coverage. For a counterexample, inspect the result for earlier passes.

The report compares inputs at body entry (fresh passes and body discards) with the passes alone. Generation discards never reach the body. The report compares only paths measured throughout both groups and ranks up to five warnings and five distribution rows by the largest change on each path. The non-null, non-empty and finite nonzero rates all include nulls in their denominators.

For example, with `Generate.Between(1, 100)`, `Property.Assume(x <= 20)` and seed 42, every input is nonzero. The report still shows what the assumption removed.

```text
  Int32  1–20, p25 3, median 8, p75 14, p95 18
    Values above 20 fell from 351/451 (77.8%) to 0/100 (0%).
```

For numbers and lengths, `NumericDistance` is the largest absolute change in the fraction above any threshold (the Kolmogorov–Smirnov distance). `NumericThreshold` gives the lowest observed threshold attaining that distance. Both fractions use finite observations only. The distance describes the change. A two-sample significance test would assume independent samples, but the passes are a subset of the inputs at body entry.

For booleans and enums, the report ranks by the largest change in any one category, counting null separately. `CategoryDistance` still measures total variation across all categories. Identical proportions give 0. When passes and discards share no categories, total variation equals the fraction discarded, even if every value appeared just once.

- An input warning requires at least 100 fresh passes, with every observation present and always null, empty or numerically zero. If a case has a constant probability `p` in each of `n` independent passes, the chance of missing it every time is `(1 - p)^n`. Setting that chance to 5% gives the exact one-sided 95% upper confidence bound for that case, `1 - 0.05^(1/n)`. Treat it as a guide when the run length depends on the observations.
- In 100 passes a 3% case has a 4.8% chance of going unseen, and a 1% case has a 36.6% chance. For at least a 95% chance of seeing a case with rate `p` at least once, plan for `ceil(log(0.05) / log(1 - p))` passes. That takes 299 passes at 1% or 2,995 at 0.1%. Diagnostics never fail the check. Use [`Cover` and `CoverageConfidence`](#checking-coverage) to enforce a requirement.
- `HasHighDiscardRate` flags a discard rate of at least 80% after 100 fresh attempts. If the check gives up sooner, it flags only runs where every fresh attempt was discarded. `GenerationDiscards` and `BodyDiscards` count whole examples by reason. A `Where` retry within one draw costs time but only exhausting its retries discards the example.
- QuickCheck tracks up to 16 paths across arguments and their direct public fields and recognized auto-properties. It measures string, array and list lengths without printing their contents. Numeric values and enum names can appear in output. Computed getters are skipped. Values with custom formatters and collections it cannot measure safely count as non-null, and the report shows their share as `not measured`. A path with only such values is omitted. A null parent leaves its member paths unobserved. Trimming can hide members. `OmittedCount` counts known skipped paths.
- Checks keep exact numeric ranges and counts of negative, zero and positive values. Beyond 4,096 finite nonzero observations per path, `PercentilesEstimated` flags percentiles estimated from separate reproducible samples of negative and positive values that share the 4,096 slots. QuickCheck omits `NumericDistance` and `NumericThreshold` if either passes or body discards exceed this limit or lack finite observations.
- Checks track up to 4,096 distinct categories separately for passes and body discards. Beyond that limit, frequent categories can still enter the summary. `FrequencyErrorBound` gives the maximum undercount for each reported category. `OtherCount` includes unassigned observations. `CategoryDistance` is omitted if either group uses approximate counts, lacks observations or has unmeasured values. Use [`Inspect`](#inspecting-a-generator) for larger exact samples or a computed projection.

### Measuring execution time

Set `MeasureTime = true` on `CheckOptions`, independently of `Diagnostics`. `result.Diagnostics.Timings` separates fresh generation and awaited body time from pinned examples, saved failures, replay, shrinking and counterexample rebuilding. Both options report discard reasons and shrink work. `result.ShrinkWork` counts choices consumed across `ShrinkAttempts`, including padding. `Shrinks` counts accepted reductions.

With discards, the report shows `FreshAttempts / FreshPasses`. Timing also shows generation and body time per fresh pass. These averages include discarded work and any final failure, and are omitted when no fresh example passed.

Neither option draws extra examples. With `MinDuration`, observation takes time, so a timed check can stop at a different point in the same seeded sequence.

## Statistics

A property can pass while exercising almost nothing. Four methods report what each example exercised and the passing report prints the distribution:

- `Property.Classify(condition, label)` counts the example under `label` when `condition` holds. `Property.Label(label)` counts it unconditionally.
- `Property.Collect(name, value)` counts the example under `value` in a table called `name`.
- `Property.Cover(condition, minimumPercent, label)` counts like `Classify` and states that at least `minimumPercent` of the examples should hit the label. A shortfall prints as a warning, `Only 3% label, but required 20% (the true rate is 1% to 8%)`, under the headline of a passing report; see [Checking coverage](#checking-coverage) to make it fail the check. The range is where the generator's real rate plausibly lies given these examples: when it covers the minimum the dip may be seed luck, when it sits wholly below the minimum the gap is real, and more runs narrow it.

```csharp
Property.ForAll(Generate.Integer<int>().List(), list =>
{
    Property.Classify(list.Count is 0, "empty");
    Property.Cover(list.Count >= 5, 20, "five or more");
    Property.Collect("sign of first", list.Count is 0 ? "none" : Math.Sign(list[0]).ToString());
    Assert.Equal(list, list.AsEnumerable().Reverse().Reverse());
}).Assert();
```

```
Passed 100 tests (seed 1).
  34% five or more (required 20%)
  19% empty
  sign of first:
    43% -1
    37% 1
    19% none
    1% 0
```

### Checking coverage

A `Cover` shortfall is only a warning by default because a plain threshold over one seed's `RunCount` examples fails about half the time when the real rate equals the minimum. To make the requirement an assertion, set `CoverageConfidence`, which is Haskell QuickCheck's [`checkCoverage`](https://hackage-content.haskell.org/package/QuickCheck-2.18.0.0/docs/Test-QuickCheck.html#v:checkCoverage):

```csharp
Property.ForAll(generator, body).Assert(new CheckOptions { CoverageConfidence = Confidence.Default });
```

The check then treats `RunCount` as the fewest examples that must pass and looks at the coverage at `RunCount` and after 100, 200, 400, … passes until every requirement is known to be met or one is known to be missed. A run can therefore be much longer than `RunCount`, and a shortfall known early fails with `InsufficientCoverage` before `RunCount` is reached. "Known" means to the `Certainty` of the confidence, one wrong decision in a billion checks by default.

A true rate near the minimum is the slowest to decide, and a small minimum needs far more examples than a large one: with the defaults, a rate at a 50% minimum decides after about 6,400 examples, one in the middle of the tolerance band after about 25,600, and a rate at a 1% minimum takes around a million. A rate between `Tolerance` (0.9 by default) times the minimum and the minimum may be accepted or rejected, so state the minimum you need rather than the rate you expect. [Haskell QuickCheck's rule](https://hackage-content.haskell.org/package/QuickCheck-2.18.0.0/docs/Test-QuickCheck.html#t:Confidence) for `Certainty` is 100 times the number of `Cover` calls in the suite, times how often the suite is expected to run, for a 1% chance of a wrong failure over the project's lifetime.

Each look tests the requirement's count against the stated minimum and against `Tolerance` times the minimum with [binomial Chernoff tail bounds](https://www.probabilitycourse.com/chapter6/6_2_3_chernoff_bounds.php), which hold for any sample size and any rate, however rare the event, where a normal approximation such as the Wilson interval does not. Each look spends half the error budget the previous look left, split between the two tails, so the chance of a wrong decision across every look of a check is at most `1 / Certainty` per requirement, given independent examples with a fixed hit probability. The bounds are exact inequalities rather than approximations, so they can ask for more examples than an approximate interval would.

The default coverage warning without `CoverageConfidence` shows the Jeffreys interval recommended by [Brown, Cai and DasGupta](https://doi.org/10.1214/ss/1009213286). It takes the middle 95% of the posterior under the Beta(½, ½) prior. With no hits or all hits, QuickCheck extends the interval to 0 or 1 respectively, including 97.5% of the posterior. QuickCheck computes the quantiles from the regularized incomplete beta function ([DLMF 8.17](https://dlmf.nist.gov/8.17)'s continued fraction, with a Lanczos log-gamma).

## How shrinking works

During generation, every decision a generator makes is recorded as an integer _choice_, with `0` always meaning the simplest option. A generated value is entirely a function of that choice sequence.

When an example fails, the shrinker edits the choice sequence by deleting spans, merging adjacent collections, zeroing spans, binary-searching individual choices towards zero, shrinking equal choices together, and moving value between numeric pairs. It then replays the generator on the edited sequence and keeps any simpler candidate that fails in the same way. That means the same exception type thrown from the same line of the property body (or, in a command sequence, from the same line of the same type of command), or the property returning `false` again. The shrinker rejects a candidate that fails a different way, so the minimal counterexample is for the bug the check found first. This is the approach [Hypothesis](https://hypothesis.readthedocs.io/) takes, and its papers and documentation are the best place to read more.

In a Release build the JIT can merge identical calls in a property body, such as two calls to the same throwing helper. Both then report the same line, and the shrinker can move from one failure to the other. If you run tests in Release, turn optimisation off in the test project:

```xml
<PropertyGroup>
    <Optimize>false</Optimize>
</PropertyGroup>
```

This affects only code compiled into the test project, so QuickCheck and code under test in other projects stay optimised. Most properties run at about the same speed, but a model, generator or property body that does heavy computation can be several times slower. Move that code into a separate, optimised project.

If you leave optimisation on, the shrinker still tells commands of different types apart. It can stop early, with a larger counterexample than necessary, when the JIT recompiles a method partway through a check.
