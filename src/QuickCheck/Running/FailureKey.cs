using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace QuickCheck.Running;

/// <summary>
/// Identifies how an example failed. Every member is <see langword="null"/> when the property
/// returned <see langword="false"/>.
/// </summary>
/// <param name="ExceptionType">
/// The type of exception thrown.
/// </param>
/// <param name="Origin">
/// The frame in user code the exception left through, or <see langword="null"/> when its trace
/// holds no user frame.
/// </param>
/// <param name="Step">
/// The type of the command or invariant delegate that threw, or <see langword="null"/> when
/// neither did.
/// </param>
internal readonly record struct FailureKey(Type? ExceptionType, FailureOrigin? Origin, Type? Step)
{
    public static FailureKey None => default;

    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2026",
        Justification = "A frame whose method metadata was trimmed is skipped, so Origin is less precise or null rather than the key breaking.")]
    public static FailureKey For(Exception? exception, Type? step)
    {
        if (exception is null)
        {
            return None;
        }

        FailureOrigin? origin = null;

        foreach (var frame in new StackTrace(exception, fNeedFileInfo: true).GetFrames())
        {
            if (frame.GetMethod() is not { } method)
            {
                continue;
            }

            if (IsLibrary(method))
            {
                break;
            }

            if (IsRuntime(method) || IsHidden(method))
            {
                continue;
            }

            origin = new FailureOrigin(method, frame.GetFileLineNumber());
        }

        return new FailureKey(exception.GetType(), origin, step);
    }

    private static bool IsLibrary(MethodBase method) => method.Module.Assembly == typeof(FailureKey).Assembly;

    private static bool IsRuntime(MethodBase method)
    {
        var assembly = method.Module.Assembly;
        return assembly == typeof(object).Assembly
            || assembly.GetName().Name is { } name && name.StartsWith("System.", StringComparison.Ordinal);
    }

    // StackTrace.GetFrames includes frames that StackTrace.ToString hides. Checking the enclosing
    // types lets an attribute on a class cover the compiler-generated state machines nested in it.
    private static bool IsHidden(MethodBase method)
    {
        if (method.IsDefined(typeof(StackTraceHiddenAttribute), inherit: false))
        {
            return true;
        }

        for (var type = method.DeclaringType; type is not null; type = type.DeclaringType)
        {
            if (type.IsDefined(typeof(StackTraceHiddenAttribute), inherit: false))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// The last user frame an exception left before it reached this library, ignoring runtime frames
/// and frames hidden from stack traces. <paramref name="Line"/> is 0 when no symbols are available.
/// </summary>
internal readonly record struct FailureOrigin(MethodBase Method, int Line);
