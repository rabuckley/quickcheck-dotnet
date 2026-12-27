using System.Collections;
using System.Globalization;

namespace QuickCheck.Tests;

public sealed class ReportFormattersTests
{
    private sealed class Matrix(double a, double b, double c, double d)
    {
        public double A => a;
        public double B => b;
        public double C => c;
        public double D => d;
        public double Determinant => (a * d) - (b * c);

        public override string ToString() => $"[{a:G6}, {b:G6}; {c:G6}, {d:G6}]";
    }

    private class IntRows : IEnumerable<int[]>
    {
        IEnumerator<int[]> IEnumerable<int[]>.GetEnumerator() => new List<int[]> { new[] { 7 } }.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => new[] { new[] { 4000000000 } }.GetEnumerator();
    }

    private sealed class UintRowsOverIntRows : IntRows, IEnumerable<uint[]>
    {
        IEnumerator<uint[]> IEnumerable<uint[]>.GetEnumerator() => new List<uint[]> { new[] { 4000000000 } }.GetEnumerator();
    }

    private sealed class UintAndIntRows : IEnumerable<uint[]>, IReadOnlyCollection<int[]>
    {
        public int Count => 1;

        IEnumerator<uint[]> IEnumerable<uint[]>.GetEnumerator() => new List<uint[]> { new[] { 4000000000 } }.GetEnumerator();

        IEnumerator<int[]> IEnumerable<int[]>.GetEnumerator() => new List<int[]> { new[] { 7 } }.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<uint[]>)this).GetEnumerator();
    }

    private abstract record Shape;

    private sealed record Circle(int Radius) : Shape;

    private sealed record Labelled(string Label, Shape? Shape);

    private sealed class Box(object? content)
    {
        public object? Content { get; set; } = content;
    }

    private sealed record Push(int Value) : ICommand<int, object>, IAsyncCommand<int, object>
    {
        public int Update(int model) => model + 1;

        public void Run(int model, object system)
        {
        }

        public Task RunAsync(int model, object system) => Task.CompletedTask;
    }

    private sealed record User(string Name, string Password);

    private sealed record Node(int Id)
    {
        public Node? Next { get; set; }
    }

    private static string Printed<T>(T value, ReportFormatters formatters)
    {
        var result = Property
            .ForAll(Generate.Constant(value), static _ => false)
            .Check(new CheckOptions { Seed = 1, Report = new ReportOptions { Formatters = formatters } });
        var printed = result.Minimal!.ToString();
        Assert.Contains("Minimal counterexample: " + printed.Replace("\n", "\n    "), result.ToString());

        return printed;
    }

    [Fact]
    public void Check_WithAFormatterForARoundingType_ShouldReportTheExactValue()
    {
        // Arrange
        // The readmes of QuickCheck and QuickCheck.Xunit.v3 show this formatter, so change all three together.
        var matrices = Generate.Between(3, 9).Select(static n => new Matrix(1, 1.0 / n, n, 1));
        var property = Property.ForAll(matrices, static m => m.Determinant != 0);
        var formatters = ReportFormatters.Empty
            .Add<Matrix>(static m => $"new({m.A:R}, {m.B:R}, {m.C:R}, {m.D:R})");

        // Act
        var failed = property.Check(new CheckOptions { Seed = 1, Report = new ReportOptions { Formatters = formatters } });
        var replayed = property.Check(new CheckOptions { Replay = failed.Replay, Report = new ReportOptions { Formatters = formatters } });

        // Assert
        Assert.Contains("Minimal counterexample: new(1, 0.3333333333333333, 3, 1)", failed.ToString());
        Assert.Contains("Original counterexample: new(1, ", failed.ToString());
        Assert.Contains("Minimal counterexample: new(1, 0.3333333333333333, 3, 1)", replayed.ToString());
    }

    [Fact]
    public void Check_WithAFormatterAndAFailingExplicitExample_ShouldFormatTheExample()
    {
        // Arrange
        var property = Property.ForAll(Generate.Between(1, 9), static value => value > 0).Example(0);

        // Act
        var result = property.Check(new CheckOptions { Report = new ReportOptions { Formatters = ReportFormatters.Empty.Add<int>(static value => $"#{value}") } });

        // Assert
        Assert.Contains("  Counterexample: #0", result.ToString());
    }

    [Fact]
    public void Check_WhenThePropertyPasses_ShouldNotCallTheFormatter()
    {
        // Arrange
        var calls = 0;
        var formatters = ReportFormatters.Empty.Add<int>(_ => $"{++calls}");

        // Act
        var report = Property.ForAll(Generate.Integer<int>(), static _ => true)
            .Check(new CheckOptions { Report = new ReportOptions { Formatters = formatters } })
            .ToString();

        // Assert
        Assert.StartsWith("Passed", report);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Formatter_ShouldApplyWhereverAMatchingValueIsNested()
    {
        // Arrange
        var formatters = ReportFormatters.Empty.Add<Shape>(static _ => "shape");
        var circle = new Circle(1);

        // Act & Assert
        Assert.Equal("shape", Printed(circle, formatters));
        Assert.Equal("(1, shape)", Printed((1, circle), formatters));
        Assert.Equal("[\"a\": shape]", Printed(new Dictionary<string, Circle> { ["a"] = circle }, formatters));
        Assert.Equal("[Labelled { Label = \"b\", Shape = shape }]", Printed(new[] { new Labelled("b", circle) }, formatters));
    }

    [Fact]
    public void Formatter_ShouldApplyToTheMembersOfCommands()
    {
        // Arrange
        var formatters = ReportFormatters.Empty.Add<int>(static value => $"#{value}");
        var expected = "Push { Value = #7 }" + Environment.NewLine + "Push { Value = #7 }";
        var synchronous = Generate.CommandSequence(
            static () => 0,
            static _ => Generate.Constant<ICommand<int, object>>(new Push(7)),
            maxLength: 2);
        var asynchronous = Generate.AsyncCommandSequence(
            static () => 0,
            static _ => Generate.Constant<IAsyncCommand<int, object>>(new Push(7)),
            maxLength: 2);

        // Act & Assert
        Assert.Equal(expected, Printed(synchronous.Sample(50, seed: 1).First(static s => s.Commands.Count == 2), formatters));
        Assert.Equal(expected, Printed(asynchronous.Sample(50, seed: 1).First(static s => s.Commands.Count == 2), formatters));
    }

    [Fact]
    public void Format_WithMoreCommandsThanMaxItems_ShouldPrintEveryStepInOrder()
    {
        // Arrange
        var sequence = new CommandSequence<int, object>(static () => 0, [new Push(7), new Push(9)]);

        // Act
        var formatted = ValueFormatter.Format(sequence, new ReportOptions { MaxItems = 1 });

        // Assert
        Assert.Equal("Push { Value = 7 }" + Environment.NewLine + "Push { Value = 9 }", formatted);
    }

    [Fact]
    public void Formatter_ShouldOverrideBuiltInFormatsButNotNull()
    {
        // Arrange
        var formatters = ReportFormatters.Empty
            .Add<string>(static text => $"text of {text.Length}")
            .Add<int?>(static value => $"#{value}");

        // Act & Assert
        Assert.Equal("(text of 3, #1, null, null)", Printed(("abc", (int?)1, (string?)null, (int?)null), formatters));
    }

    [Fact]
    public void Add_WithOverlappingFormatters_ShouldUseTheLastAddedAndLeaveTheOriginalSetAlone()
    {
        // Arrange
        var original = ReportFormatters.Empty.Add<Circle>(static _ => "circle");
        var extended = original.Add<Shape>(static _ => "shape");

        // Act & Assert
        Assert.Equal("shape", Printed(new Circle(1), extended));
        Assert.Equal("circle", Printed(new Circle(1), original));
    }

    [Fact]
    public void Formatter_ThatThrowsOrReturnsNull_ShouldPrintThePlaceholderInItsSlot()
    {
        // Arrange
        var throwing = ReportFormatters.Empty.Add<Circle>(static _ => throw new NotSupportedException("no"));
        var returningNull = ReportFormatters.Empty.Add<Circle>(static _ => null!);

        // Act & Assert
        Assert.Equal("(1, <Circle threw NotSupportedException: no>)", Printed((1, new Circle(1)), throwing));
        Assert.Equal("(1, <Circle threw InvalidOperationException: The formatter returned null.>)", Printed((1, new Circle(1)), returningNull));
    }

    [Fact]
    public void Format_ShouldFormatThePartsAsTheReportWould()
    {
        // Arrange
        var formatters = ReportFormatters.Empty
            .Add<Box>(static (box, context) => $"Box({context.Format(box.Content)}, {context.Format("a\n")})")
            .Add<Circle>(static circle => $"circle {circle.Radius}");

        // Act & Assert
        Assert.Equal("[Box([circle 1], \"a\\n\"), 2]", Printed(new object[] { new Box(new[] { new Circle(1) }), 2 }, formatters));
    }

    [Fact]
    public void Format_OnAValueThatContainsItself_ShouldTerminate()
    {
        // Arrange
        var box = new Box(null);
        box.Content = new[] { box };
        var formatters = ReportFormatters.Empty
            .Add<Box>(static (box, context) => $"Box({context.Format(box.Content)})")
            .Add<int>(static (value, context) => $"<{context.Format(value + 1)}>");

        // Act
        var recursive = Printed(5, formatters);

        // Assert
        Assert.Equal("Box([<cycle>])", Printed(box, formatters));
        Assert.Equal(new string('<', ValueFormatter.MaxDepth) + "…" + new string('>', ValueFormatter.MaxDepth), recursive);
    }

    [Fact]
    public void FormatDefault_ShouldAddToTheDefault()
    {
        // Arrange
        var formatters = ReportFormatters.Empty
            .Add<Labelled>(static (labelled, context) => $"{context.FormatDefault(labelled)}!")
            .Add<int>(static (value, context) => $"#{context.FormatDefault(value)}")
            .Add<int[]>(static (items, context) => $"{items.Length} of {context.FormatDefault(items)}")
            .Add<string>(static (text, context) => $"{context.FormatDefault(text)}({text.Length})");

        // Act & Assert
        Assert.Equal("Labelled { Label = \"a\"(1), Shape = Circle { Radius = #3 } }!", Printed(new Labelled("a", new Circle(3)), formatters));
        Assert.Equal("2 of [#1, #1]", Printed(new[] { 1, 1 }, formatters));
    }

    [Fact]
    public void FormatDefault_ShouldUseTheFormatterAddedBefore()
    {
        // Arrange
        var formatters = ReportFormatters.Empty
            .Add<Shape>(static (shape, context) => $"shape {context.FormatDefault(shape)}")
            .Add<Box>(static _ => "unrelated")
            .Add<Circle>(static (circle, context) => $"circle {context.FormatDefault(circle)}");

        // Act & Assert
        Assert.Equal("circle shape Circle { Radius = 1 }", Printed(new Circle(1), formatters));
    }

    [Fact]
    public void FormatDefault_OnAValueThatContainsItself_ShouldPrintCycleWhereItRecurs()
    {
        // Arrange
        var items = new List<object>();
        items.Add(items);
        items.Add(1);
        var formatters = ReportFormatters.Empty.Add<List<object>>(static (list, context) => $"{context.FormatDefault(list)}{context.FormatDefault(list)}");

        // Act & Assert
        Assert.Equal("[<cycle>, 1][<cycle>, 1]", Printed(items, formatters));
    }

    [Fact]
    public void Format_WhenAPartThrows_ShouldKeepTheRest()
    {
        // Arrange
        var formatters = ReportFormatters.Empty
            .Add<Box>(static (box, context) => $"Box({context.Format(box.Content)})")
            .Add<Circle>(static _ => throw new NotSupportedException("no"));

        // Act & Assert
        Assert.Equal("Box(<Circle threw NotSupportedException: no>)", Printed(new Box(new Circle(1)), formatters));
    }

    [Fact]
    public void FormatDefault_GivenAChangedCopy_ShouldPrintTheCopyWithoutTheFormatter()
    {
        // Arrange
        var noon = new DateTimeOffset(2024, 1, 2, 12, 0, 0, TimeSpan.FromHours(5));
        var formatters = ReportFormatters.Empty
            .Add<int[]>(static (items, context) => $"sorted {context.FormatDefault(items.Order().ToArray())}")
            .Add<User>(static (user, context) => context.FormatDefault(user with { Password = "***" }))
            .Add<DateTimeOffset>(static (value, context) => $"utc {context.FormatDefault(value.ToUniversalTime())}")
            .Add<int>(static (value, context) => context.FormatDefault(value + 1));

        // Act & Assert
        Assert.Equal("sorted [2, 3, 4]", Printed(new[] { 3, 1, 2 }, formatters));
        Assert.Equal("[User { Name = \"a\", Password = \"***\" }]", Printed(new[] { new User("a", "secret") }, formatters));
        Assert.Equal("utc 2024-01-02T07:00:00+00:00", Printed(noon, formatters));
    }

    [Fact]
    public void FormatDefault_GivenACopyThatReachesTheOriginal_ShouldPrintCycleWhereItRecurs()
    {
        // Arrange
        var node = new Node(1);
        node.Next = node;
        var formatters = ReportFormatters.Empty
            .Add<Node>(static (value, context) => context.FormatDefault(value with { Id = 2 }));

        // Act & Assert
        Assert.Equal("Node { Id = 2, Next = <cycle> }", Printed(node, formatters));
    }

    [Fact]
    public void Formatter_UnderACultureWithADecimalComma_ShouldPrintInvariantText()
    {
        // Arrange
        var formatters = ReportFormatters.Empty.Add<double>(static value => $"{value:R}");
        var matrix = new Matrix(1, 0.5, 3, 1);
        var original = CultureInfo.CurrentCulture;
        var german = CultureInfo.GetCultureInfo("de-DE");

        try
        {
            CultureInfo.CurrentCulture = german;

            // Act
            var formatted = Printed(new object[] { 0.5, 0.5m, matrix }, formatters);

            // Assert
            Assert.Equal("[0.5, 0.5, [1, 0.5; 3, 1]]", formatted);
            Assert.Same(german, CultureInfo.CurrentCulture);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Format_WithOptions_ShouldUseTheFormattersAndItemLimit()
    {
        // Arrange
        var options = new ReportOptions
        {
            Formatters = ReportFormatters.Empty.Add<int>(static value => $"#{value}"),
            MaxItems = 2
        };

        // Act
        var formatted = ValueFormatter.Format(new[] { 1, 2, 3 }, options);

        // Assert
        Assert.Equal("[#1, #2, … 1 more]", formatted);
    }

    [Fact]
    public void Formatter_ForAVariantInterface_ShouldNotApplyWhenItWouldReinterpretNestedArrays()
    {
        // Arrange
        var sequences = ReportFormatters.Empty.Add<IEnumerable<int[]>>(static _ => "ints");
        var nested = ReportFormatters.Empty.Add<IEnumerable<IEnumerable<IEnumerable<int>>>>(static _ => "ints");
        var comparers = ReportFormatters.Empty.Add<IComparer<uint[]>>(static _ => "uints");
        var objects = ReportFormatters.Empty.Add<IEnumerable<object>>(static _ => "objects");

        // Act & Assert
        Assert.Equal("[[4000000000]]", Printed(new List<uint[]> { new[] { 4000000000 } }, sequences));
        Assert.Equal("ints", Printed(new List<int[]> { new[] { 1 } }, sequences));
        Assert.Equal("[[[4000000000]]]", Printed(new List<List<uint[]>> { new() { new[] { 4000000000 } } }, nested));
        Assert.Equal("ints", Printed(new List<List<int[]>> { new() { new[] { 1 } } }, nested));
        Assert.NotEqual("uints", Printed(Comparer<int[]>.Default, comparers));
        Assert.Equal("uints", Printed(Comparer<uint[]>.Default, comparers));
        Assert.Equal("uints", Printed(Comparer<object>.Default, comparers));
        Assert.Equal("objects", Printed(new List<uint[]> { new[] { 1u } }, objects));
    }

    [Fact]
    public void Formatter_ForAnInterfaceImplementedMoreThanOnce_ShouldNotApplyWhenTheRuntimeCouldReinterpretItems()
    {
        // Arrange
        static string Sum(IEnumerable<IEnumerable<int>> rows) => $"sum {rows.Sum(static row => row.Sum())}";
        var sequences = ReportFormatters.Empty.Add<IEnumerable<IEnumerable<int>>>(Sum);
        var exact = ReportFormatters.Empty.Add<IEnumerable<int[]>>(Sum);
        var inherited = ReportFormatters.Empty.Add<IReadOnlyCollection<IEnumerable<int>>>(Sum);

        // Act & Assert
        Assert.Equal("[[4000000000]]", Printed(new UintAndIntRows(), sequences));
        Assert.Equal("[[4000000000]]", Printed(new UintAndIntRows(), inherited));
        Assert.Equal("[[4000000000]]", Printed(new UintRowsOverIntRows(), sequences));
        Assert.Equal("[[4000000000]]", Printed(new UintRowsOverIntRows(), exact));
        Assert.Equal("sum 7", Printed(new IntRows(), sequences));
        Assert.Equal("sum 7", Printed(new IntRows(), exact));
    }

    [Fact]
    public void Formatter_ForACollectionOfAValueType_ShouldNotApplyToAnArrayOfAnotherValueType()
    {
        // Arrange
        ReportFormatters[] matchingInt =
        [
            ReportFormatters.Empty.Add<int[]>(static _ => "ints"),
            ReportFormatters.Empty.Add<IEnumerable<int>>(static _ => "ints"),
            ReportFormatters.Empty.Add<IReadOnlyList<int>>(static _ => "ints")
        ];
        ReportFormatters[] matchingNestedInt =
        [
            ReportFormatters.Empty.Add<int[][]>(static _ => "ints"),
            ReportFormatters.Empty.Add<IEnumerable<int[]>>(static _ => "ints"),
            ReportFormatters.Empty.Add<IList<int>[]>(static _ => "ints")
        ];

        // Act & Assert
        Assert.All(matchingInt, static formatters =>
        {
            Assert.Equal("[4000000000]", Printed(new[] { 4000000000 }, formatters));
            Assert.Equal("[Friday]", Printed(new[] { DayOfWeek.Friday }, formatters));
            Assert.Equal("ints", Printed(new[] { 1 }, formatters));
        });
        Assert.All(matchingNestedInt, static formatters => Assert.Equal("[[4000000000]]", Printed(new[] { new[] { 4000000000 } }, formatters)));
        Assert.Equal("ints", Printed(new[] { new[] { 1 } }, matchingNestedInt[0]));
        Assert.Equal("ints", Printed(new[] { new[] { 1 } }, matchingNestedInt[1]));
    }

    [Fact]
    public void Formatter_ForAnArrayOfABaseType_ShouldApplyToAnArrayOfADerivedType()
    {
        // Arrange
        var arrays = ReportFormatters.Empty.Add<Shape[]>(static _ => "shapes");
        var sequences = ReportFormatters.Empty.Add<IEnumerable<object>>(static _ => "objects");

        // Act & Assert
        Assert.Equal("shapes", Printed(new[] { new Circle(1) }, arrays));
        Assert.Equal("objects", Printed(new[] { new Circle(1) }, sequences));
    }
}
