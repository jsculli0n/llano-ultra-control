namespace Llano.Core;

// A brief USB error should not end a cooling session. Give up only when writes keep failing without a confirmation.
public sealed class WriteRetry(int maximumFailures)
{
    private int failures;

    /// <summary>Records a failed write. Returns true when the session should stop.</summary>
    public bool Fail() => ++failures >= maximumFailures;

    public void Reset() => failures = 0;
}
