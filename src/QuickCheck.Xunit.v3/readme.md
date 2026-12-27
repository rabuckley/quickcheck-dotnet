# QuickCheck.Xunit.v3

The xUnit v3 adapter for [QuickCheck](https://www.nuget.org/packages/QuickCheck), a property-based testing library for .NET. This library contains a `[Property]` attribute that generates each parameter of a test method, runs many examples and reports a shrunk counterexample when it fails. Everything else about the test (fixtures, `ITestOutputHelper`, `Skip`, `Timeout`, traits) works as for `[Fact]`.

Requires xunit.v3 4.0.0 or later.

- [Install](#install)
- [Writing properties](#writing-properties)
- [Where generators come from](#where-generators-come-from)
- [Settings](#settings)
  - [Remembering failures](#remembering-failures)
- [Reports](#reports)

## Install

```shell
dotnet add package QuickCheck.Xunit.v3
```

The package references the core `QuickCheck` library, so `Generate`, `Property.Assume` and the statistics statics are all available.

## Writing properties

```csharp
using QuickCheck;
using QuickCheck.Xunit;

public sealed class EncodingTests
{
    [Property]
    public void Round_trips(string s) => Assert.Equal(s, Decode(Encode(s)));

    [Property(RunCount = 500)]
    public bool Sorting_is_idempotent(List<int> items) =>
        items.Order().SequenceEqual(items.Order().Order());

    [Property]
    public async Task Handles_any_request(Request request) => await Handle(request);
}
```

A method may return `void`, `bool`, `Task`, `ValueTask`, `Task<bool>`, or `ValueTask<bool>`. A `bool` result of `false` fails the example and anything else fails by throwing, so ordinary xUnit assertions work. The body may call `Property.Assume` to discard an example and `Property.Classify`, `Label`, `Collect`, and `Cover` to report what it exercised.

To see what a green test exercised, set `[Property(Diagnostics = true)]` and open the passing test's output. With Microsoft Testing Platform you can also use `dotnet test -- --show-live-output on`. To enable this for a group of tests, set `Diagnostics = true` in a [derived property attribute](#reports).

You can also use `Property.ForAll` inside an ordinary `[Fact]` test.

### Explicit examples

Use `[Example]` to keep testing a specific input even if the generator changes. Add one attribute per argument list.

```csharp
[Property]
[Example(0, 0)]
public void Division_is_total(int a, int b) => _ = a / b;
```

QuickCheck converts compatible attribute arguments to the parameter type. For example, `[Example(3)]` supplies `3m` to a `decimal` parameter. To supply values such as `0.01m`, a `Guid` or a custom object directly, use `[MemberExample]`. Each row supplies one argument per parameter.

```csharp
private static IEnumerable<object?[]> Prices => [[0.01m], [9.99m]];

[Property]
[MemberExample(nameof(Prices))]
public bool Rounding_is_idempotent(decimal value) =>
    Math.Round(Math.Round(value)) == Math.Round(value);
```

Name a static property, field or parameterless method returning `IEnumerable<object?[]>`. It can be private. QuickCheck looks on the type where you wrote the attribute, even when an override inherits it. To use another type, specify it explicitly as in `[MemberExample(typeof(Shared), nameof(Shared.Prices))]`.

Supply a finite, repeatable sequence. QuickCheck reads it during discovery and again when the test runs. If the property mutates an object, create a fresh instance for each row. The failure report shows the object as the property left it.

QuickCheck runs explicit examples before generating values. It checks `[Example]` pins first, sorted by their default report text regardless of attribute order or custom formatters. It then checks `[MemberExample]` sources in ordinal order by full type name and member name, preserving the order of rows in each source. The first failure ends the test without shrinking.

Each parameter still needs a generator for the random checks. Explicit examples don't count towards `RunCount` or `Classify` statistics. If `Property.Assume` discards one, the test output reports it as skipped.

A replay token identifies a position in a seeded sequence, so a change to the generator can change the input. Replay runs only that example. Combining `[Property(Replay = …)]` with `[Example]` or `[MemberExample]` causes a discovery error on that test. In the core library, `Check` throws `ArgumentException` for the same combination.

Each argument must match its parameter type or convert to it via `Convert.ChangeType`. For a `byte` parameter, `[Example(3)]` works but `[Example(300)]` fails discovery. You can supply an enum's underlying integer.

## Where generators come from

QuickCheck resolves each parameter's generator in this order.

1. `[Generator(nameof(Member))]` on the parameter names a static `Generator<T>` property, field or parameterless method on the test class or the `Generators` type. The member may be private. Use `[Generator(typeof(Source), "Member")]` to search only `Source`. You can also annotate constructor parameters, including positional record parameters.
2. A public static `Generator<T>` member on the `Generators` type supplies values by type, including for nested members.
3. If the type implements `IArbitrary<T>`, QuickCheck uses its `Arbitrary` generator.
4. QuickCheck has built-in generators for integers, `double`, `float`, `Half`, `NFloat`, `decimal`, `bool`, `char`, `System.Text.Rune`, `string`, enums, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `Guid`, `Nullable<T>`, one-dimensional arrays, `List<T>`, `HashSet<T>` and `Dictionary<TKey, TValue>` and their collection interfaces. Nullable annotations allow `null` except as a dictionary key.
5. For tuples and user types with one public constructor, including records, QuickCheck generates each constructor argument recursively. It also assigns `required` members unless the constructor has `[SetsRequiredMembers]`.

Discovery fails if a type has public writable instance fields or properties but QuickCheck would generate neither constructor arguments nor `required` members. Indexers don't count. Add constructor parameters, use `required` without `[SetsRequiredMembers]`, or supply a generator. To keep the defaults, use `[Generator]` with a member that returns `Generate.Fresh(() => new Settings())`.

For derived generators, QuickCheck lists public writable members it leaves unchanged. The note appears once per type in the test output before the examples run, even for passing tests. For example, `QuickCheck leaves Basket.Discount as constructed.` means QuickCheck keeps the discount's initial value. The constructor can still compute it from generated arguments.

QuickCheck skips indexers, `required` members and names that match constructor parameters, ignoring case. It doesn't inspect assignments.

`Generate.Rune()` supplies Unicode scalars for `System.Text.Rune` parameters. `Generate.String()` supplies arbitrary UTF-16 code units for strings. For well-formed strings, use `[Generator(nameof(Text))]` on the parameter with `private static Generator<string> Text => Generate.UnicodeString();` on the test class.

On .NET 11, `[Property]` also resolves `BFloat16`, `Decimal32`, `Decimal64` and `Decimal128` from `System.Numerics`. Each IEEE 754 parameter draws from the full range, so it gets `NaN`, both infinities and `-0.0` as well as finite values. For finite values only, or any narrower range, name a generator built from `Generate.FloatingPoint(min, max)` with `[Generator]`.

```csharp
public sealed class AccountTests
{
    private static Generator<int> Small { get; } = Generate.Between(-10, 10);

    [Property]
    public void Deposits_commute([Generator(nameof(Small))] int a, [Generator(nameof(Small))] int b) =>
        Assert.Equal(Deposit(Deposit(Empty, a), b), Deposit(Deposit(Empty, b), a));

    [Property(Generators = typeof(Generators))]
    public void Transfers_preserve_total(Transfer transfer) =>
        Assert.Equal(Total(Apply(transfer)), Total(Empty));

    public static class Generators
    {
        public static Generator<int> Small => Generate.Between(-10, 10);
    }
}
```

## Settings

`[Property]` accepts the same options as `CheckOptions` in the core library. The `Report` options are set directly, as `MaxReportedItems` and `Formatters`, and `Formatters` names a type. It also accepts `Generators`:

| Setting             | Default   | Effect                                                                                             |
| ------------------- | --------- | -------------------------------------------------------------------------------------------------- |
| `RunCount`          | 100       | Examples to try before passing.                                                                    |
| `MinDuration`       | 0         | Keeps generating examples for at least this many milliseconds. A `Timeout` must be longer. |
| `Seed`              | random    | Fixes the sequence of fresh examples.                                                              |
| `Replay`            | none      | Runs only the example named by a token such as `"3468194371:11"`. Incompatible with [explicit examples](#explicit-examples). |
| `FailureStoreDirectory` | none   | [Remembers failures](#remembering-failures) across runs in this directory.                        |
| `MaxDiscardRatio`   | 10        | Discards allowed per passed example before the test fails as exhausted.                            |
| `MaxShrinkAttempts` | 10,000    | Candidates the shrinker may try; 0 disables shrinking.                                             |
| `MaxShrinkWork`     | 5,000,000 | Total choices shrinking may replay.                                                                |
| `Diagnostics`       | false     | Shows input warnings, distributions and discards by reason. |
| `MeasureTime`       | false     | Times generation, execution and shrinking independently of input diagnostics. |
| `CheckCoverage`     | false     | Fails the test when a `Property.Cover` requirement is known to be missed; see [Reports](#reports). |
| `MaxReportedItems`  | 100       | Items the report prints of each collection before it leaves out the rest.                          |
| `Generators`        | none      | A type whose public static `Generator<T>` members supply generators by type.                       |
| `Formatters`        | none      | A type whose public static `ReportFormatters` member chooses how arguments print; see [Reports](#reports). |

### Remembering failures

Set `[Property(FailureStoreDirectory = ".quickcheck")]` to retry failures on the next run, even with a different seed. Relative paths start at `AppContext.BaseDirectory` at discovery, usually the test output folder. Cleaning that folder can remove the store. Use an absolute path to keep it elsewhere.

QuickCheck runs `[Example]` and `[MemberExample]` pins first, then saved examples, then the full `RunCount`. Saved examples do not affect statistics, discard limits or `MinDuration`. `Replay` bypasses the store. Without a directory, QuickCheck performs no store I/O.

Each property has its own ID based on the test assembly's simple name, target framework, target platform and version (when declared), concrete test class, method name and parameter types. Under `v1/<ID hash>/`, an empty `<seed>-<run>.replay` file remembers the original token for a failing example or generator exception. Tokens use the current generator, so generator changes can change the input. QuickCheck removes tokens that pass or discard. To forget a failure, delete its file. Delete the store's `v1` directory to clear all failures.

## Reports

With `Diagnostics = true`, QuickCheck names inputs by parameter, for example `basket.Items was empty in all 100 passes.` If non-empty baskets reached the body and every one was discarded, the report shows how many. The warnings are advisory and go to ordinary test output. Numeric inputs and enum names can appear in that output. Strings and lists are measured by length. Computed getters are skipped. Values covered by custom formatters count only as non-null.

```
Falsified after 12 tests and 34 shrinks (seed 3468194371).
  Minimal counterexample: s = "\u0000"
  Original counterexample: s = "K\u0000ap9"
  Replay with: [Property(Replay = "3468194371:11")]
```

By default, plain classes and structs without a custom `ToString` print like records, for example `basket = Basket { Count = 0, Discount = 5 }`. The report reads public instance fields and calls public getters, skipping indexers.

Set `Formatters` to a type with one public static `ReportFormatters` property, field or parameterless method. The core library accepts the same set in `ReportOptions.Formatters`.

```csharp
public static class TestFormatters
{
    public static ReportFormatters All { get; } = ReportFormatters.Empty
        .Add<Matrix>(m => $"new({m.A:R}, {m.B:R}, {m.C:R}, {m.D:R})");
}

[Property(Formatters = typeof(TestFormatters))]
public void Is_invertible(Matrix m) => Assert.NotEqual(0, m.Determinant);
```

To use the same formatters throughout a project, set them in an attribute of your own. Pass the caller information through so that test runners can find the source:

```csharp
public sealed class FormattedPropertyAttribute : PropertyAttribute
{
    public FormattedPropertyAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Formatters = typeof(TestFormatters);
    }
}
```

A passing property writes `Passed 100 tests (seed …)` and any label distribution to the test output. An unmet `Property.Cover` requirement prints there as `Only 3% label, but required 20% (the true rate is 1% to 8%)` and the test still passes; with `CheckCoverage = true` the property runs past `RunCount` until the requirement is known to be met or missed, and a known miss fails the test with `Insufficient coverage after … tests`. Deciding a small minimum can take a million or more examples, so give such a test a `Timeout`.
