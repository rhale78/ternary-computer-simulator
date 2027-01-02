namespace TernarySim.Toolchain;

/// <summary>
/// A cancellation token that is cancelled after a while, also when all threads of the pool are busy. The timer of
/// <see cref="CancellationTokenSource.CancelAfter(TimeSpan)"/> needs one of them: on a loaded computer a limit of one second let the compiler work for more
/// than a minute. Here a thread of its own waits. Not for a page in the browser, which has only one thread, see <see cref="Patience"/>.
/// </summary>
public sealed class TimeLimit : IDisposable
{
    private readonly CancellationTokenSource _stop;
    private readonly ManualResetEventSlim _done = new ManualResetEventSlim();
    private readonly Thread _clock;

    /// <param name="most">After this time the token is cancelled.</param>
    /// <param name="other">Cancels it earlier.</param>
    public TimeLimit(TimeSpan most, CancellationToken other = default)
    {
        _stop = CancellationTokenSource.CreateLinkedTokenSource(other);
        _clock = new Thread(() =>
        {
            if (!_done.Wait(most))
            {
                IsOver = true;
                _stop.Cancel();
            }
        })
        {
            IsBackground = true,
            Name = "Time limit",
        };
        _clock.Start();
    }

    public CancellationToken Token => _stop.Token;

    /// <summary>The time was over before the work was done.</summary>
    public bool IsOver { get; private set; }

    public void Dispose()
    {
        _done.Set();
        _clock.Join();
        _done.Dispose();
        _stop.Dispose();
    }
}
