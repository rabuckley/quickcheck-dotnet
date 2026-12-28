using System.Collections;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace QuickCheck.Running;

internal readonly record struct InputObservations(IReadOnlyList<InputDistribution> Inputs, int OmittedCount);

internal sealed class InputObserver(ReportFormatters formatters)
{
    private static readonly object Unmeasured = new();

    private Plan? _plan;

    public void Capture<T>(T value)
    {
        object? root = value;
        try
        {
            var named = typeof(INamedArguments).IsAssignableFrom(typeof(T)) ? (INamedArguments?)root : null;
            _plan ??= Plan.Discover(typeof(T), named);

            if (named is not null)
            {
                foreach (var (index, inputs) in _plan.Arguments)
                {
                    CaptureArgument(named.Values[index], inputs);
                }
            }
            else if (_plan.Arguments.Length == 0)
            {
                CaptureArgument(root, _plan.Inputs);
            }
            else if (root is not null && InputPath.IsTuple(root.GetType()) && !Skip(root, formatters))
            {
                var tuple = (ITuple)root;
                foreach (var (index, inputs) in _plan.Arguments)
                {
                    CaptureArgument(tuple[index], inputs);
                }
            }
        }
        catch (Exception)
        {
            // Trimming and Native AOT can omit reflection metadata.
            _plan ??= new Plan([], 1);
        }
    }

    private void CaptureArgument(object? argument, Input[] inputs)
    {
        argument = Readable(argument, formatters);
        foreach (var input in inputs)
        {
            input.Capture(argument, formatters);
        }
    }

    public void Commit(bool passed)
    {
        foreach (var input in _plan!.Inputs)
        {
            input.Commit(passed);
        }
    }

    public InputObservations Snapshot(int passes, int bodyDiscards)
    {
        if (_plan is null || (passes == 0 && bodyDiscards == 0))
        {
            return new InputObservations([], 0);
        }

        var inputs = new List<InputDistribution>(_plan.Inputs.Length);
        foreach (var input in _plan.Inputs)
        {
            if (input.Observed)
            {
                inputs.Add(input.Snapshot(passes, bodyDiscards));
            }
        }

        return new InputObservations(inputs.AsReadOnly(), _plan.TotalCount - inputs.Count);
    }

    // Interface checks can run user code through IsInterfaceImplemented.
    private static bool Skip(object? value, ReportFormatters formatters) =>
        value is not null && (value is IDynamicInterfaceCastable || formatters.Resolve(value) is not null);

    private static object? Readable(object? value, ReportFormatters formatters) =>
        Skip(value, formatters) ? Unmeasured : value;

    private sealed record Plan(Input[] Inputs, int TotalCount)
    {
        public (int Index, Input[] Inputs)[] Arguments { get; } = Inputs.Length == 0 || Inputs[0].Index is null
            ? []
            : Inputs.GroupBy(input => input.Index!.Value).Select(group => (group.Key, group.ToArray())).ToArray();

        public static Plan Discover(Type type, INamedArguments? named)
        {
            var (paths, total) = InputPath.Discover(type, named?.Parameters);
            return new Plan(paths.Select(path => new Input(path)).ToArray(), total);
        }
    }

    private sealed class Input(InputPath path)
    {
        private static readonly object Missing = new();
        private readonly DistributionBuilder _passed = DistributionBuilder.Create(path.ObservedType);
        private DistributionBuilder? _discarded;
        private object? _pending = Missing;

        private DistributionBuilder Discarded => _discarded ??= DistributionBuilder.Create(path.ObservedType);

        public int? Index => path.Index;
        public bool Observed => HasFacts(_passed) || (_discarded is not null && HasFacts(_discarded));

        public void Capture(object? value, ReportFormatters formatters)
        {
            if (path.Field is { } field)
            {
                if (value is null || ReferenceEquals(value, Unmeasured))
                {
                    return;
                }

                value = Readable(field.GetValue(value), formatters);
            }

            _pending = !path.IsLength ? value : value switch
            {
                null => null,
                string text => text.Length,
                Array array => array.Length,
                ICollection list when InputPath.IsList(list.GetType()) => list.Count,
                _ => Unmeasured
            };
        }

        public void Commit(bool passed)
        {
            var value = _pending;
            _pending = Missing;
            if (ReferenceEquals(value, Missing))
            {
                return;
            }

            var sample = passed ? _passed : Discarded;
            if (ReferenceEquals(value, Unmeasured))
            {
                sample.AddUnmeasured();
            }
            else
            {
                sample.Add(value);
            }
        }

        private static bool HasFacts(DistributionBuilder sample) => sample.Count > sample.UnmeasuredCount;

        public InputDistribution Snapshot(int passes, int bodyDiscards) =>
            new(path.Name, path.IsLength, _passed, _discarded, passes, bodyDiscards);
    }
}
