namespace TernarySim.Toolchain;

/// <summary>
/// A time limit for work that nobody can interrupt from outside. A cancellation token with a delay needs a second thread that notices the time; a page has
/// only the one that is busy translating. So the work looks at the clock itself, wherever it looks at its token.
/// </summary>
public static class Patience
{
    [ThreadStatic]
    private static long _endsAt;

    /// <summary>Runs something on this thread, and gives it up after a while.</summary>
    /// <exception cref="OperationCanceledException">It took too long.</exception>
    public static T For<T>(TimeSpan most, Func<T> work)
    {
        long before = _endsAt;
        _endsAt = Environment.TickCount64 + (long)most.TotalMilliseconds;
        try
        {
            return work();
        }
        finally
        {
            _endsAt = before;
        }
    }

    internal static void Check(CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        if (_endsAt != 0 && Environment.TickCount64 >= _endsAt)
        {
            throw new OperationCanceledException("This takes too long.");
        }
    }
}
