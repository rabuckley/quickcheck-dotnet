using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

// The notnull constraint is a warning, not an error, and the dictionary generator redraws null
// keys, so a Dictionary<int?, string> parameter is legal.
#pragma warning disable CS8714

namespace QuickCheck.Xunit.Tests;

public sealed class GeneratorResolverTests
{
    public sealed record Address(string Street, string? Flat);

    public sealed record Customer(string Name, Address Home, Address? Work, IReadOnlyList<Address> Previous);

    public sealed record Box<T>(T Value);

    public sealed record Optional<T>(List<T?>? Items);

    public sealed record Batch<T>(List<T> Values, T? Optional, T[] Items);

    public sealed record Ledger(List<Dictionary<int, string?>> Entries, Ledger? Next);

    public sealed record Tree(List<Tree> Children);

    public sealed record Graph(Dictionary<string, Graph> Nodes);

    public sealed record Cycle(Dictionary<Cycle, string> Edges);

    public sealed class Chain(Chain next)
    {
        public Chain Next { get; } = next;
    }

    public record Named
    {
        public required string Name { get; init; }
        public required int? Rank;
    }

    public sealed record Titled(int Number) : Named
    {
        public required string Title { get; init; }
        public string? Untouched { get; init; }
    }

    public record Holder<T>
    {
        public required T Value { get; init; }
        public required T? Maybe { get; init; }
    }

    public sealed record InheritedHolder<TOther, T> : Holder<T>
    {
        public required TOther Other { get; init; }
    }

    public record OptionalHolder<T>
    {
        public required T? Value { get; init; }
    }

    public sealed record OptionalListHolder<T> : OptionalHolder<List<T>>;

    public record MiddleHolder<T> : Holder<List<T?>>;

    public sealed record ClosedHolder : MiddleHolder<string>;

    public sealed record StructKeyed<TKey, T>
        where TKey : struct
    {
        public required KeyValuePair<TKey, T?> Entry { get; init; }
    }

    public sealed class Asymmetric<T>([DisallowNull] string? refused, [AllowNull] string accepted)
    {
        public string? Refused { get; } = refused;
        public string? Accepted { get; } = accepted;
        [DisallowNull] public required string? RefusedMember { get; set; }
        [AllowNull] public required string AcceptedMember { get; set => field = value ?? "was null"; }
        [DisallowNull] public required T? RefusedGeneric { get; set; }
        [DisallowNull] public required string? RefusedField;
        public required string? WriteOnly { set => HasWriteOnly = value is not null; }
        public bool HasWriteOnly { get; private set; }
    }

    public abstract class GenericTests<T>
    {
        public void Inherited(T value, T? maybe) => _ = (value, maybe);
    }

    public sealed class ListTests : GenericTests<List<string>>;

    public sealed class NullableItemTests : GenericTests<List<string?>>;

    public static class Outer<T>
    {
        public sealed class Settings
        {
            public T? Value { get; set; }
        }

        public sealed class Pair<TOther>
        {
            public TOther? Value { get; set; }
        }
    }

    public sealed record Preset
    {
        [SetsRequiredMembers]
        public Preset(int size) => Name = $"preset {size}";

        public required string Name { get; init; }
    }

    public sealed record Guarded
    {
        public required string Code
        {
            get;
            init => field = value.Length < 0 ? value : throw new ArgumentException("The code is invalid.");
        }
    }

    public class Settings
    {
        public string Host { get; set; } = "localhost";
        public int Port { get; init; }
        public bool Verbose;
        public int Version { get; private set; }
        public int this[int index] { get => index; set => _ = value; }
    }

    public sealed class DerivedSettings : Settings;

    public sealed record Configured(string Name, Settings Settings);

    public sealed record PresetWithoutParameters
    {
        [SetsRequiredMembers]
        public PresetWithoutParameters() => Name = "preset";

        public required string Name { get; init; }
    }

    public sealed record Empty;

    public sealed class Counter
    {
        public readonly int Start = 1;
        public int Count { get; private set; }
        public int this[int index] { get => index; set => Count = value; }
    }

    public sealed record Annotated(int Id)
    {
        public string? Note { get; set; }
    }

    public static class SettingsRegistry
    {
        public static Generator<Settings> Default => Generate.Fresh(static () => new Settings());
    }

    public abstract class Shape;

    public sealed class TwoConstructors
    {
        public TwoConstructors() { }
        public TwoConstructors(int x) => _ = x;
    }

    public readonly record struct Cents(int Value) : IArbitrary<Cents>
    {
        public static Generator<Cents> Arbitrary { get; } = Generate.Between(0, 99).Select(static c => new Cents(c));
    }

    public sealed record Price(Cents Amount, string Currency);

    public sealed record Quote(decimal Amount, string Currency);

    public interface IStock : IArbitrary<IStock>
    {
        int Count { get; }

        static Generator<IStock> IArbitrary<IStock>.Arbitrary { get; } =
            Generate.Between(1, 9).Select(static count => (IStock)new Shelf(count));
    }

    public sealed record Shelf(int Count) : IStock;

    public static class ThrowingRegistry
    {
        public static Generator<int> Small => throw new InvalidOperationException("no generators today");
    }

    public static class UninitializableRegistry
    {
        public static Generator<int> Small = Generate.Between(0, 5);

        static UninitializableRegistry() => throw new InvalidOperationException("the registry blew up");
    }

    public sealed record Label(string Value)
    {
        public string Value { get; } = string.IsNullOrEmpty(Value)
            ? throw new ArgumentException("The value cannot be an empty string.", nameof(Value))
            : Value;
    }

    private sealed record Wrapped([Generator(nameof(Samples.Big))] int Value, [Generator(nameof(NamedRegistry.Loud))] string Text);

    public static class AutoPropertyRegistry
    {
        public static Generator<int> Small { get; } = Generate.Between(0, 5);
    }

    public static class Registry
    {
        public static Generator<string> Currency => Generate.Elements("GBP", "EUR");
        public static Generator<int> Small = Generate.Between(0, 5);
    }

    public static class AmbiguousRegistry
    {
        public static Generator<int> Small = Generate.Between(0, 5);
        public static Generator<int> AlsoSmall() => Generate.Between(0, 5);
    }

    public static class PrivateHelperRegistry
    {
        public static Generator<int> Small => Generate.Between(0, 5);

        private static Generator<int> Helper => Generate.Between(90, 99);
    }

    public static class PrivateOnlyRegistry
    {
        public static Generator<bool> Flag => Hidden.Select(static x => x > 0);

        private static Generator<int> Hidden => Generate.Constant(42);
    }

    private sealed class Samples
    {
        public void Nullables(int? maybe, string? text, Customer customer) => _ = (maybe, text, customer);
        public void Ledgers(Ledger[] ledgers) => _ = ledgers;
        public void Recursive(Tree tree) => _ = tree;
        public void Networked(Graph graph) => _ = graph;
        public void Cyclic(Cycle cycle) => _ = cycle;
        public void Collected(
            HashSet<int> set,
            ISet<string> setInterface,
            IReadOnlySet<bool> readOnlySet,
            Dictionary<string, int> dictionary,
            IDictionary<int, string?> nullableValues,
            Dictionary<int?, string> nullableKeys) =>
            _ = (set, setInterface, readOnlySet, dictionary, nullableValues, nullableKeys);
        public void Nullable_keys(Dictionary<int?, string> keyed) => _ = keyed;
        public void Required(Titled titled, Preset preset) => _ = (titled, preset);
        public void Required_generic(Holder<string> plain, Holder<string?> nullable, InheritedHolder<string?, string> inherited) =>
            _ = (plain, nullable, inherited);
        public void Required_inherited(
            OptionalListHolder<string> plain, OptionalListHolder<string?> nullable, ClosedHolder closed) =>
            _ = (plain, nullable, closed);
        public void Required_struct_keyed(StructKeyed<int, string> keyed) => _ = keyed;
        public void Input_contracts(Asymmetric<string?> value) => _ = value;
        public void Unset_in_generic(Outer<int>.Settings settings) => _ = settings;
        public void Unset_generic_in_generic(Outer<int>.Pair<string> pair) => _ = pair;
        public void Required_guarded(Guarded guarded) => _ = guarded;
        public void Unset(Settings settings) => _ = settings;
        public void Unset_inherited(DerivedSettings settings) => _ = settings;
        public void Unset_nested(List<Configured> configured) => _ = configured;
        public void Unset_preset(PresetWithoutParameters preset) => _ = preset;
        public void Nothing_to_set(Empty empty, Counter counter, Annotated annotated) => _ = (empty, counter, annotated);
        public void Endless(Chain chain) => _ = chain;
        public void Abstract(Shape shape) => _ = shape;
        public void Ambiguous(TwoConstructors value) => _ = value;
        public void Nested_arbitrary(Price price) => _ = price;
        public void Registered(Price price, int x) => _ = (price, x);
        public void Tuples((int, string?) pair, KeyValuePair<string, int> entry, Tuple<int, bool> boxed) => _ = (pair, entry, boxed);
        public void OptionalItems(Optional<string> record) => _ = record;
        public void GenericArguments(
            (string, string?) pair,
            (string?, string)? maybe,
            Box<Box<string>> required,
            Box<Box<string?>> optional,
            Batch<string> batch,
            Batch<string?> nullableBatch) => _ = (pair, maybe, required, optional, batch, nullableBatch);
        public void Named_ambiguity([Generator(nameof(Text))] string text) => _ = text;
        public void Named_in_a_record(Wrapped wrapped) => _ = wrapped;
        public void Validated(Label label) => _ = label;
        public void Counted(int x) => _ = x;
        public void Named_private([Generator("Helper")] int x) => _ = x;
        public void Stocked(IStock stock) => _ = stock;
        public void Scalars(Rune rune, Rune? maybe, Rune[] runes) => _ = (rune, maybe, runes);
        public void Temporal(DateTime moment, DateTimeOffset instant, DateOnly date, TimeOnly time, TimeSpan span, Guid id, DateTime? maybe) =>
            _ = (moment, instant, date, time, span, id, maybe);
        public void Fractional(double x, float y, Half z, NFloat w, decimal amount, double? maybe, List<double> xs, Quote quote) =>
            _ = (x, y, z, w, amount, maybe, xs, quote);
#if NET11_0_OR_GREATER
        public void Net11Fractional(BFloat16 binary, Decimal32 small, Decimal64 medium, Decimal128 large) =>
            _ = (binary, small, medium, large);
#endif
        public static Generator<string> Text => Generate.Constant("test class");
        public static Generator<int> Big => Generate.Between(1000, 1099);
    }

    public static class NullableKeyRegistry
    {
        public static Generator<int?> Keys =>
            Generate.Between(100, 109).Select(static x => x % 3 == 0 ? null : (int?)x);
    }

    public class BaseRegistry
    {
        public static Generator<int> Small = Generate.Constant(1);
    }

    public sealed class HidingFieldRegistry : BaseRegistry
    {
        public static new Generator<int> Small = Generate.Constant(2);
    }

    public class BaseHelperRegistry
    {
        public static Generator<int> Helper() => Generate.Constant(1);
    }

    public sealed class HidingMethodRegistry : BaseHelperRegistry
    {
        public static new Generator<int> Helper() => Generate.Constant(2);
    }

    public sealed class RetypingRegistry : BaseRegistry
    {
        public static new Generator<string> Small = Generate.Constant("derived");
    }

    public sealed class OverloadingRegistry : BaseHelperRegistry
    {
        public static Generator<int> Helper(int value) => Generate.Constant(value);
    }

    public static class NamedRegistry
    {
        public static Generator<string> Text => Generate.Constant("registry");
        public static Generator<string> Loud => Generate.Constant("REGISTRY");
    }

    private static Generator<PropertyArguments> Arguments(string method, Type? generators = null) =>
        PropertyMethod.Create(typeof(Samples).GetMethod(method, BindingFlags.Public | BindingFlags.Instance)!, new PropertyDefinition(CheckOptions.Default, generators)).Arguments;

    private static PropertyDefinitionException Error(string method, Type? generators = null) =>
        Assert.Throws<PropertyDefinitionException>(() => Arguments(method, generators));

    [Fact]
    public void GeneratorResolver_WithRecursiveLedgers_ShouldApplyRegistryInsideNestedCollections()
    {
        var arguments = Arguments(nameof(Samples.Ledgers), typeof(Registry));
        var currencies = new HashSet<string?>();
        foreach (var sample in arguments.Sample(count: 24, seed: 17))
        {
            foreach (var ledger in Assert.IsType<Ledger[]>(sample.Values[0]))
            {
                Assert.NotNull(ledger);
                var depth = 0;
                for (var node = ledger; node is not null; node = node.Next)
                {
                    Assert.InRange(++depth, 1, GeneratorResolver.MaxRecursionDepth);
                    foreach (var entries in node.Entries)
                    {
                        foreach (var (key, currency) in entries)
                        {
                            Assert.InRange(key, 0, 5);
                            currencies.Add(currency);
                        }
                    }
                }
            }
        }

        Assert.Equal(new HashSet<string?> { null, "GBP", "EUR" }, currencies);
    }

    [Fact]
    public void GeneratorResolver_WithNullableAnnotations_ShouldAddNullsAtEveryLevel()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Nullables));

        // Act
        var samples = arguments.Sample(count: 300, seed: 1);
        var customers = samples.Select(static a => (Customer)a.Values[2]!).ToList();

        // Assert
        Assert.Contains(samples, static a => a.Values[0] is null);
        Assert.Contains(samples, static a => a.Values[0] is int);
        Assert.Contains(samples, static a => a.Values[1] is null);
        Assert.Contains(samples, static a => a.Values[1] is string);
        Assert.All(customers, static c => Assert.NotNull(c.Name));
        Assert.All(customers, static c => Assert.NotNull(c.Home));
        Assert.Contains(customers, static c => c.Work is null);
        Assert.Contains(customers, static c => c.Work is not null);
        Assert.Contains(customers, static c => c.Home.Flat is null);
        Assert.Contains(customers, static c => c.Previous.Count > 1);
    }

    [Fact]
    public void GeneratorResolver_WithRuneParameters_ShouldUseTheBuiltInGenerator()
    {
        var samples = Arguments(nameof(Samples.Scalars)).Sample(count: 100, seed: 5);

        Assert.Contains(samples, static a => a.Values[0] is Rune { IsBmp: false });
        Assert.Contains(samples, static a => a.Values[1] is null);
        Assert.Contains(samples, static a => a.Values[1] is Rune);
        Assert.All(samples, static a => Assert.IsType<Rune[]>(a.Values[2]));
    }

    [Fact]
    public void GeneratorResolver_WithDateTimeAndGuidParameters_ShouldUseTheBuiltInGenerators()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Temporal));

        // Act
        var samples = arguments.Sample(count: 100, seed: 5);

        // Assert
        Assert.All(samples, static a => Assert.IsType<DateTime>(a.Values[0]));
        Assert.All(samples, static a => Assert.IsType<DateTimeOffset>(a.Values[1]));
        Assert.All(samples, static a => Assert.IsType<DateOnly>(a.Values[2]));
        Assert.All(samples, static a => Assert.IsType<TimeOnly>(a.Values[3]));
        Assert.All(samples, static a => Assert.IsType<TimeSpan>(a.Values[4]));
        Assert.All(samples, static a => Assert.IsType<Guid>(a.Values[5]));
        Assert.Contains(samples, static a => a.Values[6] is null);
        Assert.Contains(samples, static a => a.Values[6] is DateTime);
        Assert.Equal(100, samples.Select(static a => (Guid)a.Values[5]!).Distinct().Count());
    }

#if NET11_0_OR_GREATER
    [Fact]
    public void GeneratorResolver_WithNet11FloatingPointParameters_ShouldUseUnboundedGenerators()
    {
        var samples = Arguments(nameof(Samples.Net11Fractional)).Sample(count: 2000, seed: 6);

        AssertUnbounded<BFloat16>(0);
        AssertUnbounded<Decimal32>(1);
        AssertUnbounded<Decimal64>(2);
        AssertUnbounded<Decimal128>(3);

        void AssertUnbounded<T>(int index) where T : IFloatingPointIeee754<T>
        {
            var values = samples.Select(a => Assert.IsType<T>(a.Values[index])).ToArray();
            Assert.Contains(values, T.IsNaN);
            Assert.Contains(values, T.IsFinite);
        }
    }
#endif

    [Fact]
    public void GeneratorResolver_WithFloatingPointParameters_ShouldUseTheBuiltInGenerators()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Fractional));

        // Act
        var samples = arguments.Sample(count: 500, seed: 6);
        var doubles = samples.Select(static a => a.Values[0]).ToList();
        var singles = samples.Select(static a => a.Values[1]).ToList();
        var halves = samples.Select(static a => a.Values[2]).ToList();
        var natives = samples.Select(static a => a.Values[3]).ToList();
        var amounts = samples.Select(static a => a.Values[4]).ToList();
        var maybes = samples.Select(static a => a.Values[5]).ToList();
        var lists = samples.Select(static a => a.Values[6]).ToList();
        var quotes = samples.Select(static a => a.Values[7]).ToList();

        // Assert
        Assert.All(doubles, static x => Assert.IsType<double>(x));
        Assert.All(singles, static y => Assert.IsType<float>(y));
        Assert.All(halves, static z => Assert.IsType<Half>(z));
        Assert.All(natives, static w => Assert.IsType<NFloat>(w));
        Assert.All(amounts, static amount => Assert.IsType<decimal>(amount));
        Assert.All(quotes, static quote => Assert.IsType<Quote>(quote));
        Assert.Contains(doubles, static x => x is double value && double.IsNaN(value));
        Assert.Contains(singles, static y => y is float value && float.IsInfinity(value));
        Assert.Contains(halves, static z => z is Half value && Half.IsNaN(value));
        Assert.Contains(natives, static w => w is NFloat value && NFloat.IsNaN(value));
        Assert.Contains(amounts, static amount => amount is decimal value && !decimal.IsInteger(value));
        Assert.Contains(maybes, static maybe => maybe is null);
        Assert.Contains(maybes, static maybe => maybe is double);
        Assert.Contains(lists, static list => list is List<double> { Count: > 1 });
        Assert.Contains(quotes, static quote => quote is Quote { Amount: var amount } && !decimal.IsInteger(amount));
    }

    [Fact]
    public void GeneratorResolver_WithRecursiveType_ShouldUnrollToTheDepthLimitAndEndInEmptyCollections()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Recursive));

        // Act
        var trees = arguments.Sample(count: 50, seed: 2).Select(static a => (Tree)a.Values[0]!);

        // Assert
        Assert.All(trees, static tree => Assert.InRange(Depth(tree), 1, GeneratorResolver.MaxRecursionDepth));
        Assert.Contains(trees, static tree => Depth(tree) > 1);

        static int Depth(Tree tree) => 1 + (tree.Children.Count == 0 ? 0 : tree.Children.Max(Depth));
    }

    [Fact]
    public void GeneratorResolver_WithSetAndDictionaryParameters_ShouldGenerateEveryDeclaredShape()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Collected));

        // Act
        var samples = arguments.Sample(count: 100, seed: 14);
        var nullableValues = samples.Select(static a => (IDictionary<int, string?>)a.Values[4]!).ToList();
        var nullableKeys = samples.Select(static a => (Dictionary<int?, string>)a.Values[5]!).ToList();

        // Assert
        Assert.All(samples, static a =>
        {
            Assert.IsType<HashSet<int>>(a.Values[0]);
            Assert.IsType<HashSet<string>>(a.Values[1]);
            Assert.IsType<HashSet<bool>>(a.Values[2]);
            Assert.IsType<Dictionary<string, int>>(a.Values[3]);
            Assert.IsType<Dictionary<int, string?>>(a.Values[4]);
            Assert.IsType<Dictionary<int?, string>>(a.Values[5]);
        });
        Assert.Contains(samples, static a => ((HashSet<int>)a.Values[0]!).Count > 1);
        Assert.Contains(samples, static a => ((ISet<string>)a.Values[1]!).Count > 1);
        Assert.Contains(samples, static a => ((IReadOnlySet<bool>)a.Values[2]!).Count > 1);
        Assert.Contains(samples, static a => ((Dictionary<string, int>)a.Values[3]!).Count > 1);
        Assert.Contains(nullableValues, static d => d.Values.Any(static v => v is null));
        Assert.Contains(nullableValues, static d => d.Values.Any(static v => v is not null));
        Assert.Contains(nullableKeys, static d => d.Count > 1);
        Assert.All(nullableKeys, static d => Assert.All(d.Keys, static k => Assert.True(k.HasValue)));
    }

    [Fact]
    public void GeneratorResolver_WithARegisteredNullableKeyGenerator_ShouldUseItAndRedrawItsNulls()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Nullable_keys), typeof(NullableKeyRegistry));

        // Act
        var dictionaries = arguments.Sample(count: 100, seed: 15).Select(static a => (Dictionary<int?, string>)a.Values[0]!).ToList();

        // Assert
        Assert.All(dictionaries, static d => Assert.All(d.Keys, static k => Assert.InRange(k!.Value, 100, 109)));
        Assert.Contains(dictionaries, static d => d.Count == 5);
    }

    [Fact]
    public void GeneratorResolver_WithRecursiveDictionary_ShouldUnrollToTheDepthLimitAndEndInEmptyDictionaries()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Networked));

        // Act
        var graphs = arguments.Sample(count: 50, seed: 15).Select(static a => (Graph)a.Values[0]!);

        // Assert
        Assert.All(graphs, static graph => Assert.InRange(Depth(graph), 1, GeneratorResolver.MaxRecursionDepth));
        Assert.Contains(graphs, static graph => Depth(graph) > 1);

        static int Depth(Graph graph) => 1 + (graph.Nodes.Count == 0 ? 0 : graph.Nodes.Values.Max(Depth));
    }

    [Fact]
    public void GeneratorResolver_WithARecursiveDictionaryKey_ShouldUnrollToTheDepthLimit()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Cyclic));

        // Act
        var cycles = arguments.Sample(count: 50, seed: 16).Select(static a => (Cycle)a.Values[0]!);

        // Assert
        Assert.All(cycles, static cycle => Assert.InRange(Depth(cycle), 1, GeneratorResolver.MaxRecursionDepth));
        Assert.Contains(cycles, static cycle => Depth(cycle) > 1);

        static int Depth(Cycle cycle) => 1 + (cycle.Edges.Count == 0 ? 0 : cycle.Edges.Keys.Max(Depth));
    }

    [Fact]
    public void GeneratorResolver_WithRequiredMembers_ShouldGenerateThoseTheConstructorDoesNotSet()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Required));

        // Act
        var samples = arguments.Sample(count: 100, seed: 19);
        var titled = samples.Select(static a => (Titled)a.Values[0]!).ToList();

        // Assert
        Assert.Contains(titled, static t => t.Name.Length > 0);
        Assert.Contains(titled, static t => t.Title.Length > 0);
        Assert.Contains(titled, static t => t.Rank is null);
        Assert.Contains(titled, static t => t.Rank is not null);
        Assert.All(titled, static t => Assert.Null(t.Untouched));
        Assert.All(samples, static a => Assert.StartsWith("preset ", ((Preset)a.Values[1]!).Name));
    }

    [Fact]
    public void GeneratorResolver_WithRequiredMembersOfGenericTypes_ShouldFollowTheTypeArgumentsNullability()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Required_generic));

        // Act
        var samples = arguments.Sample(count: 200, seed: 20);
        var plain = samples.Select(static a => (Holder<string>)a.Values[0]!).ToList();
        var nullable = samples.Select(static a => (Holder<string?>)a.Values[1]!).ToList();
        var inherited = samples.Select(static a => (InheritedHolder<string?, string>)a.Values[2]!).ToList();

        // Assert
        Assert.All(plain, static h => Assert.NotNull(h.Value));
        Assert.Contains(plain, static h => h.Maybe is null);
        Assert.Contains(nullable, static h => h.Value is null);
        Assert.All(inherited, static h => Assert.NotNull(h.Value));
        Assert.Contains(inherited, static h => h.Other is null);
    }

    [Fact]
    public void GeneratorResolver_WithRequiredMembersInheritedFromAConstructedBase_ShouldKeepEachAnnotationInPlace()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Required_inherited));

        // Act
        var samples = arguments.Sample(count: 200, seed: 24);
        var plain = samples.Select(static a => ((OptionalListHolder<string>)a.Values[0]!).Value).ToList();
        var nullable = samples.Select(static a => ((OptionalListHolder<string?>)a.Values[1]!).Value).ToList();
        var closed = samples.Select(static a => (ClosedHolder)a.Values[2]!).ToList();

        // Assert
        Assert.Contains(plain, static list => list is null);
        Assert.All(plain.OfType<List<string>>().SelectMany(static list => list), static item => Assert.NotNull(item));
        Assert.Contains(nullable, static list => list is null);
        Assert.Contains(nullable, static list => list?.Contains(null) == true);
        Assert.All(closed, static h => Assert.NotNull(h.Value));
        Assert.Contains(closed, static h => h.Value.Contains(null));
        Assert.Contains(closed, static h => h.Maybe is null);
    }

    [Fact]
    public void GeneratorResolver_WithAStructConstrainedTypeParameter_ShouldReadTheAnnotationAfterIt()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Required_struct_keyed));

        // Act
        var samples = arguments.Sample(count: 100, seed: 25);

        // Assert
        Assert.Contains(samples, static a => ((StructKeyed<int, string>)a.Values[0]!).Entry.Value is null);
    }

    [Fact]
    public void GeneratorResolver_WithInputNullabilityAttributes_ShouldGenerateWhatTheMemberAccepts()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Input_contracts));

        // Act
        var samples = arguments.Sample(count: 200, seed: 26).Select(static a => (Asymmetric<string?>)a.Values[0]!).ToList();

        // Assert
        Assert.All(samples, static s => Assert.NotNull(s.Refused));
        Assert.Contains(samples, static s => s.Accepted is null);
        Assert.All(samples, static s => Assert.NotNull(s.RefusedMember));
        Assert.Contains(samples, static s => s.AcceptedMember == "was null");
        Assert.All(samples, static s => Assert.NotNull(s.RefusedGeneric));
        Assert.All(samples, static s => Assert.NotNull(s.RefusedField));
        Assert.Contains(samples, static s => !s.HasWriteOnly);
        Assert.Contains(samples, static s => s.HasWriteOnly);
    }

    [Fact]
    public void GeneratorResolver_WithAMethodInheritedFromAGenericTestClass_ShouldFollowTheBaseTypesAnnotations()
    {
        // Act
        var plain = InheritedArguments(typeof(ListTests)).Sample(count: 200, seed: 27);
        var nullable = InheritedArguments(typeof(NullableItemTests)).Sample(count: 200, seed: 27);

        // Assert
        Assert.All(plain, static a => Assert.NotNull(a.Values[0]));
        Assert.Contains(plain, static a => a.Values[1] is null);
        Assert.All(
            plain.SelectMany(static a => a.Values).OfType<List<string>>().SelectMany(static list => list),
            static item => Assert.NotNull(item));
        Assert.Contains(nullable, static a => ((List<string?>)a.Values[0]!).Contains(null));

        static Generator<PropertyArguments> InheritedArguments(Type testClass) =>
            PropertyMethod.Create(
                testClass.GetMethod(nameof(ListTests.Inherited))!, new PropertyDefinition(CheckOptions.Default, null)).Arguments;
    }

    [Fact]
    public void GeneratorResolver_WithARequiredMemberThatRejectsItsValue_ShouldNameTheTypeAndValues()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Required_guarded));

        // Act
        var exception = Assert.Throws<PropertyDefinitionException>(() => arguments.Sample(count: 1, seed: 1));

        // Assert
        Assert.Contains("Guarded: its required members rejected the generated values (Code = ", exception.Message);
        Assert.IsType<ArgumentException>(exception.InnerException);
    }

    [Theory]
    [InlineData(nameof(Samples.Unset), "would generate no values for Settings.")]
    [InlineData(nameof(Samples.Unset_inherited), "would generate no values for DerivedSettings.")]
    [InlineData(nameof(Samples.Unset_nested), "in Configured, member 'Settings' (Settings): QuickCheck would generate no values for Settings.")]
    public void GeneratorResolver_WithSettableMembersButNothingToGenerate_ShouldNameTheMembers(string method, string expectedMessage)
    {
        // Act
        var message = Error(method).Message;

        // Assert
        Assert.Contains(expectedMessage, message);
        Assert.Contains("does not set Host, Port, Verbose. Mark the members to generate as required", message);
    }

    [Theory]
    [InlineData(nameof(Samples.Unset_in_generic), "Outer<Int32>.Settings")]
    [InlineData(nameof(Samples.Unset_generic_in_generic), "Outer<Int32>.Pair<String>")]
    public void GeneratorResolver_WithATypeNestedInAGenericType_ShouldNameBothTypes(string method, string expectedName)
    {
        // Act
        var message = Error(method).Message;

        // Assert
        Assert.Contains($"would generate no values for {expectedName}.", message);
        Assert.Contains("does not set Value.", message);
        Assert.Contains($"public static Generator<{expectedName}> member", message);
    }

    [Fact]
    public void GeneratorResolver_WithAParameterlessConstructorThatSetsRequiredMembers_ShouldNotSuggestRequired()
    {
        // Act
        var message = Error(nameof(Samples.Unset_preset)).Message;

        // Assert
        Assert.Contains("does not set Name. Accept the values to generate in the constructor", message);
    }

    [Fact]
    public void GeneratorResolver_WithNoSettableMembersOrSomeGeneratedValues_ShouldDeriveAGenerator()
    {
        // Act
        var samples = Arguments(nameof(Samples.Nothing_to_set)).Sample(count: 50, seed: 21);

        // Assert
        Assert.All(samples, static a => Assert.IsType<Empty>(a.Values[0]));
        Assert.All(samples, static a => Assert.IsType<Counter>(a.Values[1]));
        Assert.True(samples.Select(static a => ((Annotated)a.Values[2]!).Id).Distinct().Count() > 1);
    }

    [Fact]
    public void GeneratorResolver_WithARegisteredGeneratorForATypeItWouldReject_ShouldUseTheGenerator()
    {
        // Act
        var samples = Arguments(nameof(Samples.Unset), typeof(SettingsRegistry)).Sample(count: 2, seed: 22);

        // Assert
        Assert.All(samples, static a => Assert.Equal("localhost", ((Settings)a.Values[0]!).Host));
    }

    [Fact]
    public void GeneratorResolver_WithUnderivableTypes_ShouldExplainWhy()
    {
        // Act & Assert
        Assert.Contains("Chain is recursive without a nullable or collection member", Error(nameof(Samples.Endless)).Message);
        Assert.Contains("no generator can be derived for Shape", Error(nameof(Samples.Abstract)).Message);
        Assert.Contains("TwoConstructors has 2 public constructors", Error(nameof(Samples.Ambiguous)).Message);
    }

    [Fact]
    public void GeneratorResolver_WithNestedMembers_ShouldUseIArbitraryAndTheRegistry()
    {
        // Arrange
        var nested = Arguments(nameof(Samples.Nested_arbitrary));
        var withRegistry = Arguments(nameof(Samples.Registered), typeof(Registry));

        // Act
        var prices = nested.Sample(count: 50, seed: 3).Select(static a => (Price)a.Values[0]!).ToList();
        var registered = withRegistry.Sample(count: 50, seed: 3).ToList();

        // Assert
        Assert.All(prices, static p => Assert.InRange(p.Amount.Value, 0, 99));
        Assert.All(registered, static a => Assert.Contains(((Price)a.Values[0]!).Currency, new[] { "GBP", "EUR" }));
        Assert.All(registered, static a => Assert.InRange((int)a.Values[1]!, 0, 5));
    }

    [Fact]
    public void GeneratorResolver_WithTuplesAndPairs_ShouldBuildThemFromTheirConstructors()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Tuples));

        // Act
        var samples = arguments.Sample(count: 20, seed: 4);

        // Assert
        Assert.All(samples, static a =>
        {
            Assert.IsType<(int, string?)>(a.Values[0]);
            Assert.IsType<KeyValuePair<string, int>>(a.Values[1]);
            Assert.IsType<Tuple<int, bool>>(a.Values[2]);
        });
    }

    [Fact]
    public void GeneratorResolver_WithNullableConstructorContext_ShouldRetainNestedNullableAnnotations()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.OptionalItems));

        // Act
        var items = arguments.Sample(count: 100, seed: 23).Select(static a => ((Optional<string>)a.Values[0]!).Items);

        // Assert
        Assert.Contains(items, static list => list is null);
        Assert.Contains(items, static list => list?.Contains(null) == true);
        Assert.Contains(items, static list => list?.Exists(static item => item is not null) == true);
    }

    [Fact]
    public void GeneratorResolver_WithGenericConstructors_ShouldUseEachTypeArgumentsNullability()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.GenericArguments));

        // Act
        var samples = arguments.Sample(count: 200, seed: 22);
        var pairs = samples.Select(static a => ((string, string?))a.Values[0]!);
        var present = samples.Select(static a => a.Values[1]).OfType<(string?, string)>();
        var batches = samples.Select(static a => (Batch<string>)a.Values[4]!);
        var nullableBatches = samples.Select(static a => (Batch<string?>)a.Values[5]!);

        // Assert
        Assert.All(pairs, static pair => Assert.NotNull(pair.Item1));
        Assert.Contains(pairs, static pair => pair.Item2 is null);
        Assert.All(present, static pair => Assert.NotNull(pair.Item2));
        Assert.Contains(present, static pair => pair.Item1 is null);
        Assert.All(samples, static a => Assert.NotNull(((Box<Box<string>>)a.Values[2]!).Value.Value));
        Assert.Contains(samples, static a => ((Box<Box<string?>>)a.Values[3]!).Value.Value is null);
        Assert.All(batches.SelectMany(static b => b.Values.Concat(b.Items)), static value => Assert.NotNull(value));
        Assert.Contains(batches, static b => b.Optional is null);
        Assert.Contains(nullableBatches.SelectMany(static b => b.Values), static value => value is null);
        Assert.Contains(nullableBatches.SelectMany(static b => b.Items), static value => value is null);
    }

    [Fact]
    public void GeneratorResolver_WithAmbiguousRegistryMembers_ShouldReportAnError()
    {
        // Act
        var registryByType = Error(nameof(Samples.Registered), typeof(AmbiguousRegistry));

        // Assert
        Assert.Contains("AmbiguousRegistry has more than one Generator<Int32> member (", registryByType.Message);
        Assert.Contains("name one with [Generator]", registryByType.Message);
    }

    [Fact]
    public void GeneratorResolver_WithPrivateRegistryMembers_ShouldNotMatchThemByType()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Counted), typeof(PrivateHelperRegistry));

        // Act
        var samples = arguments.Sample(count: 20, seed: 11);

        // Assert
        Assert.All(samples, static a => Assert.InRange((int)a.Values[0]!, 0, 5));
    }

    [Fact]
    public void GeneratorResolver_WithOnlyAPrivateRegistryGenerator_ShouldFallThroughToTheBuiltIn()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Counted), typeof(PrivateOnlyRegistry));

        // Act
        var samples = arguments.Sample(count: 20, seed: 12);

        // Assert
        Assert.Contains(samples, static a => (int)a.Values[0]! != 42);
    }

    [Fact]
    public void GeneratorResolver_WithNamedPrivateMember_ShouldStillUseIt()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Named_private), typeof(PrivateHelperRegistry));

        // Act
        var samples = arguments.Sample(count: 20, seed: 13);

        // Assert
        Assert.All(samples, static a => Assert.InRange((int)a.Values[0]!, 90, 99));
    }

    [Fact]
    public void GeneratorResolver_WithRegistryAutoProperty_ShouldTreatItAsOneMemberRatherThanAnAmbiguity()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Counted), typeof(AutoPropertyRegistry));

        // Act
        var samples = arguments.Sample(count: 20, seed: 5);

        // Assert
        Assert.All(samples, static a => Assert.InRange((int)a.Values[0]!, 0, 5));
    }

    [Fact]
    public void GeneratorResolver_WithNamedGeneratorsOnRecordParameters_ShouldApplyThem()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Named_in_a_record), typeof(NamedRegistry));

        // Act
        var samples = arguments.Sample(count: 20, seed: 6).Select(static a => (Wrapped)a.Values[0]!);

        // Assert
        Assert.All(samples, static wrapped => Assert.InRange(wrapped.Value, 1000, 1099));
        Assert.All(samples, static wrapped => Assert.Equal("REGISTRY", wrapped.Text));
    }

    [Fact]
    public void GeneratorResolver_WithConstructorThatRejectsGeneratedArguments_ShouldNameTheTypeAndTheArguments()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Validated));

        // Act
        var exception = Assert.Throws<PropertyDefinitionException>(() => arguments.Sample(count: 200, seed: 7));

        // Assert
        Assert.Contains("Deriving a generator for Label", exception.Message);
        Assert.Contains("Value = \"\"", exception.Message);
        Assert.Contains("public static Generator<Label> member on the Generators type", exception.Message);
        Assert.IsType<ArgumentException>(exception.InnerException);
    }

    [Fact]
    public void GeneratorResolver_WithInterfaceDeclaringIArbitrary_ShouldGenerateItsImplementations()
    {
        // Arrange
        var arguments = Arguments(nameof(Samples.Stocked));

        // Act
        var samples = arguments.Sample(count: 20, seed: 8);

        // Assert
        Assert.All(samples, static a => Assert.InRange(((IStock)a.Values[0]!).Count, 1, 9));
    }

    [Fact]
    public void GeneratorResolver_WithThrowingGeneratorMember_ShouldReportItsNameAndTheCause()
    {
        // Act
        var error = Error(nameof(Samples.Counted), typeof(ThrowingRegistry));
        var uninitializable = Error(nameof(Samples.Counted), typeof(UninitializableRegistry));

        // Assert
        Assert.Contains("'ThrowingRegistry.Small' threw InvalidOperationException: no generators today", error.Message);
        Assert.IsType<InvalidOperationException>(error.GetBaseException());
        Assert.Contains("'UninitializableRegistry.Small' threw InvalidOperationException: the registry blew up", uninitializable.Message);
    }

    [Fact]
    public void GeneratorResolver_WithNamedGeneratorOnTestClassAndGeneratorsType_ShouldUseTheClassAloneOrReportAmbiguity()
    {
        // Act
        var fromClass = Arguments(nameof(Samples.Named_ambiguity)).Sample(count: 1)[0].Values[0];
        var ambiguous = Error(nameof(Samples.Named_ambiguity), typeof(NamedRegistry));

        // Assert
        Assert.Equal("test class", fromClass);
        Assert.Contains("the generator name 'Text' is ambiguous", ambiguous.Message);
    }

    [Fact]
    public void GeneratorResolver_WithARegistryMemberThatHidesAnInheritedOne_ShouldUseTheDerivedMember()
    {
        // Act
        var byTypeFromField = Arguments(nameof(Samples.Counted), typeof(HidingFieldRegistry)).Sample(count: 1)[0].Values[0];
        var byTypeFromMethod = Arguments(nameof(Samples.Counted), typeof(HidingMethodRegistry)).Sample(count: 1)[0].Values[0];
        var byName = Arguments(nameof(Samples.Named_private), typeof(HidingMethodRegistry)).Sample(count: 1)[0].Values[0];

        // Assert
        Assert.Equal(2, byTypeFromField);
        Assert.Equal(2, byTypeFromMethod);
        Assert.Equal(2, byName);
    }

    [Fact]
    public void GeneratorResolver_WithARegistryMemberThatHidesOneOfAnotherType_ShouldNotUseTheHiddenMember()
    {
        // Act
        var values = Arguments(nameof(Samples.Counted), typeof(RetypingRegistry)).Sample(count: 50).Select(static x => x.Values[0]);

        // Assert
        Assert.Contains(values, static value => !Equals(value, 1));
    }

    [Fact]
    public void GeneratorResolver_WithARegistryMethodThatOverloadsAnInheritedOne_ShouldUseTheInheritedMethod()
    {
        // Act
        var values = Arguments(nameof(Samples.Counted), typeof(OverloadingRegistry)).Sample(count: 50).Select(static x => x.Values[0]);

        // Assert
        Assert.All(values, static value => Assert.Equal(1, value));
    }
}
