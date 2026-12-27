using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace QuickCheck.Xunit;

[StackTraceHidden]
internal sealed class PropertyMethod
{
    private readonly MethodInfo _method;
    private readonly PropertyArguments[] _examples;
    private readonly CheckOptions _options;

    private PropertyMethod(
        MethodInfo method,
        Generator<PropertyArguments> arguments,
        IEnumerable<string> derivationNotes,
        PropertyArguments[] examples,
        CheckOptions options)
    {
        _method = method;
        _examples = examples;
        _options = options;
        Arguments = arguments;
        DerivationNotes = derivationNotes;
    }

    public Generator<PropertyArguments> Arguments { get; }

    public IEnumerable<string> DerivationNotes { get; }

    public static PropertyMethod Create(MethodInfo method, PropertyDefinition definition)
    {
        ValidateMethod(method);
        var parameters = method.GetParameters();
        var names = Array.ConvertAll(parameters, static parameter => parameter.Name!);
        var (generators, notes) = GeneratorResolver.ForParameters(parameters, definition.Generators, method.DeclaringType!);

        return new PropertyMethod(
            method,
            Generate.Sequence(generators).Select(values => new PropertyArguments(names, values)),
            notes,
            ExplicitExamples.Read(method, parameters, names),
            ResolvedOptions(definition));
    }

    public Task<PropertyResult<PropertyArguments>> CheckAsync(
        object? testClassInstance, CancellationToken cancellationToken) =>
        ToProperty(testClassInstance).CheckAsync(_options, cancellationToken);

    private AsyncProperty<PropertyArguments> ToProperty(object? testClassInstance)
    {
        var returnType = _method.ReturnType;
        var property = returnType == typeof(void) || returnType == typeof(Task) || returnType == typeof(ValueTask)
            ? Property.ForAll(Arguments, Run)
            : Property.ForAll(Arguments, Holds);

        foreach (var example in _examples)
        {
            property = property.Example(example);
        }

        return property;

        [StackTraceHidden]
        Task Run(PropertyArguments arguments) => Invoke(testClassInstance, arguments) switch
        {
            null => Task.CompletedTask,
            Task task => task,
            ValueTask task => task.AsTask(),
            _ => throw new UnreachableException()
        };

        [StackTraceHidden]
        Task<bool> Holds(PropertyArguments arguments) => Invoke(testClassInstance, arguments) switch
        {
            bool holds => Task.FromResult(holds),
            Task<bool> task => task,
            ValueTask<bool> task => task.AsTask(),
            _ => throw new UnreachableException()
        };
    }

    private static CheckOptions ResolvedOptions(PropertyDefinition definition) =>
        definition.Options with
        {
            Report = definition.Options.Report with { Formatters = ReportFormattersFor(definition.Formatters) }
        };

    private static ReportFormatters ReportFormattersFor(Type? formatters) =>
        (formatters is null ? ReportFormatters.Empty : FormattersResolver.Resolve(formatters))
            .Add<PropertyArguments>(static (arguments, context) => arguments.Format(context.Format));

    private static void ValidateMethod(MethodInfo method)
    {
        if (method.IsGenericMethodDefinition)
        {
            throw new PropertyDefinitionException("generic methods are not supported.");
        }

        if (method.ReturnType == typeof(void) && method.IsDefined(typeof(AsyncStateMachineAttribute)))
        {
            throw new PropertyDefinitionException("'async void' is not supported; return Task or ValueTask.");
        }

        if (method.ReturnType != typeof(void)
            && method.ReturnType != typeof(bool)
            && method.ReturnType != typeof(Task)
            && method.ReturnType != typeof(Task<bool>)
            && method.ReturnType != typeof(ValueTask)
            && method.ReturnType != typeof(ValueTask<bool>))
        {
            throw new PropertyDefinitionException(
                $"the return type {GeneratorResolver.TypeName(method.ReturnType)} is not supported; "
                + "return void, bool, Task, ValueTask, Task<bool>, or ValueTask<bool>.");
        }
    }

    private object? Invoke(object? testClassInstance, PropertyArguments arguments)
    {
        var result = _method.Invoke(testClassInstance, BindingFlags.DoNotWrapExceptions, null, arguments.Values, null);

        if (result is null && _method.ReturnType != typeof(void))
        {
            throw new InvalidOperationException(
                $"the property returned a null {GeneratorResolver.TypeName(_method.ReturnType)}, so its body was never awaited.");
        }

        return result;
    }
}
