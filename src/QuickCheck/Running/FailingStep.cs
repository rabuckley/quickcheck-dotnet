namespace QuickCheck.Running;

internal static class FailingStep
{
    // Always returns false, so that a catch filter can record the step without catching the
    // exception.
    public static bool Record(Exception exception, object? step)
    {
        if (step is not null)
        {
            Property.CurrentExample.Value?.RecordFailingStep(exception, step.GetType());
        }

        return false;
    }
}
