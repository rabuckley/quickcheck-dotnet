using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace QuickCheck.Xunit;

/// <summary>
/// A validated <see cref="PropertyAttribute"/> method together with the
/// generator for its argument list and any <see cref="ExampleAttribute"/>
/// pins, ready to be turned into an <see cref="AsyncProperty{T}"/> over an
/// instance of the test class.
/// </summary>
/// <remarks>
/// Hidden from stack traces so that the frames between the test method and the core's body adapter
/// neither clutter the trace xUnit prints nor count as the frame a failure came through.
/// </remarks>
[StackTraceHidden]
internal sealed class PropertyMethod
{
    private readonly MethodInfo _method;
    private readonly PropertyArguments[] _examples;

    private PropertyMethod(
        MethodInfo method,
        Generator<PropertyArguments> arguments,
        PropertyArguments[] examples,
        ReportFormatters formatters)
    {
        _method = method;
        _examples = examples;
        Arguments = arguments;
        Formatters = formatters;
    }

    public Generator<PropertyArguments> Arguments { get; }

    public ReportFormatters Formatters { get; }

    public static PropertyMethod Create(MethodInfo method, Type? generators, Type? formatters = null)
    {
        try
        {
            var parameters = method.GetParameters();
            var names = Array.ConvertAll(parameters, static parameter => parameter.Name!);

            return new PropertyMethod(
                method,
                ArgumentsGenerator(method, parameters, names, generators),
                ExplicitExamples(method, parameters, names),
                ReportFormattersFor(formatters));
        }
        catch (PropertyDefinitionException exception)
        {
            throw new PropertyDefinitionException($"{Describe(method)}: {exception.Message}", exception);
        }
    }

    /// <summary>
    /// How a property method is named at the head of every message about it,
    /// so a failure at discovery says which method it is about.
    /// </summary>
    public static string Describe(MethodInfo method) =>
        $"[Property] method {method.DeclaringType!.Name}.{method.Name}";

    public AsyncProperty<PropertyArguments> ToProperty(object? testClassInstance)
    {
        var property = Property.ForAll(Arguments, arguments => InvokeAsync(testClassInstance, arguments.Values));

        foreach (var example in _examples)
        {
            property = property.Example(example);
        }

        return property;
    }

    // Added last so that it wins over a caller's formatter for object, which would otherwise replace
    // the "name = value" layout.
    private static ReportFormatters ReportFormattersFor(Type? formatters) =>
        (formatters is null ? ReportFormatters.Empty : FormattersResolver.Resolve(formatters))
            .Add<PropertyArguments>(static (arguments, context) => arguments.Format(context.Format));

    private static Generator<PropertyArguments> ArgumentsGenerator(
        MethodInfo method,
        ParameterInfo[] parameters,
        string[] names,
        Type? generators)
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

        var argumentGenerators = new Generator<object?>[parameters.Length];

        for (var i = 0; i < parameters.Length; i++)
        {
            var parameter = parameters[i];

            if (parameter.ParameterType.IsByRef)
            {
                throw new PropertyDefinitionException(
                    $"parameter '{parameter.Name}' is passed by reference (ref, in, or out), which is not supported.");
            }

            argumentGenerators[i] = GeneratorResolver.ForParameter(parameter, generators, method.DeclaringType!);
        }

        return Generate.Sequence(argumentGenerators)
            .Select(values => new PropertyArguments(names, values));
    }

    /// <remarks>
    /// Reflection does not order attributes and the report shows only the first failure, so sorting
    /// the pins reports the same one on every machine. The key is the default text, so that
    /// formatters do not change which pin is reported.
    /// </remarks>
    private static PropertyArguments[] ExplicitExamples(MethodInfo method, ParameterInfo[] parameters, string[] names)
    {
        var attributes = method.GetCustomAttributes<ExampleAttribute>().ToArray();
        var examples = new PropertyArguments[attributes.Length];

        for (var i = 0; i < attributes.Length; i++)
        {
            var values = attributes[i].Values;

            if (values.Count != parameters.Length)
            {
                throw new PropertyDefinitionException(
                    $"[Example] has {values.Count} value{Plural(values.Count)} but the method has "
                    + $"{parameters.Length} parameter{Plural(parameters.Length)}.");
            }

            var arguments = new object?[parameters.Length];

            for (var argument = 0; argument < parameters.Length; argument++)
            {
                arguments[argument] = Coerce(values[argument], parameters[argument]);
            }

            examples[i] = new PropertyArguments(names, arguments);
        }

        Array.Sort(
            examples,
            static (left, right) =>
                StringComparer.Ordinal.Compare(left.ToString(), right.ToString()));

        return examples;
    }

    /// <summary>
    /// The attribute value as the parameter's type. An attribute argument is
    /// boxed as whatever the C# literal was, so <c>[Example(3)]</c> arrives as
    /// an <see cref="int"/> even for a <see cref="byte"/> parameter, which is
    /// why this converts rather than only widening. Conversion still rejects
    /// what the narrower type cannot hold.
    /// </summary>
    private static object? Coerce(object? value, ParameterInfo parameter)
    {
        var type = parameter.ParameterType;
        var target = Nullable.GetUnderlyingType(type) ?? type;

        if (value is null)
        {
            return target != type || !type.IsValueType
                ? null
                : throw new PropertyDefinitionException(
                    $"{Describe(parameter)}: cannot use null; {GeneratorResolver.TypeName(type)} cannot hold it.");
        }

        if (target.IsInstanceOfType(value))
        {
            return value;
        }

        try
        {
            return target.IsEnum
                ? Enum.ToObject(
                    target,
                    Convert.ChangeType(value, target.GetEnumUnderlyingType(), CultureInfo.InvariantCulture))
                : Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
        }
        catch (Exception exception) when (exception is InvalidCastException or OverflowException or FormatException)
        {
            throw new PropertyDefinitionException(
                $"{Describe(parameter)}: cannot use {ValueFormatter.Format(value)}. {exception.Message}");
        }

        static string Describe(ParameterInfo parameter) =>
            $"[Example] parameter '{parameter.Name}' ({GeneratorResolver.TypeName(parameter.ParameterType)})";
    }

    private static string Plural(int count) => count == 1 ? string.Empty : "s";

    private async Task<bool> InvokeAsync(object? testClassInstance, object?[] arguments)
    {
        object? result;

        try
        {
            result = _method.Invoke(testClassInstance, arguments);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(exception.InnerException);
            throw;
        }

        // Dispatch on the declared type rather than the value: Task<bool> derives from Task, so
        // only the declaration says whether a bool the body hands back is meant as the verdict.
        var returnType = _method.ReturnType;

        if (returnType == typeof(void))
        {
            return true;
        }

        if (returnType == typeof(bool))
        {
            return (bool)result!;
        }

        if (result is null)
        {
            throw new InvalidOperationException(
                $"the property returned a null {GeneratorResolver.TypeName(returnType)}, so its body was never awaited.");
        }

        if (returnType == typeof(Task<bool>))
        {
            return await ((Task<bool>)result).ConfigureAwait(false);
        }

        if (returnType == typeof(Task))
        {
            await ((Task)result).ConfigureAwait(false);
            return true;
        }

        if (returnType == typeof(ValueTask<bool>))
        {
            return await ((ValueTask<bool>)result).ConfigureAwait(false);
        }

        if (returnType == typeof(ValueTask))
        {
            await ((ValueTask)result).ConfigureAwait(false);
            return true;
        }

        throw new UnreachableException("Return type was validated at construction.");
    }
}
