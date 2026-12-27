namespace TernarySim.Server.Network.Gateway;

/// <summary>A port of the machine and a port outside that exchange UDP, with the socket of the host between them.</summary>
internal sealed class UdpFlow
{
    private readonly IHostDatagrams _outside;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _stop = new CancellationTokenSource();
    private long _last;

    public UdpFlow(Permit permit, IHostDatagrams outside, LoggedFlow line, TimeProvider time)
    {
        Permit = permit;
        Line = line;
        _outside = outside;
        _time = time;
        _last = time.GetTimestamp();
    }

    public Permit Permit { get; }

    public LoggedFlow Line { get; }

    public Task Work { get; private set; } = Task.CompletedTask;

    public TimeSpan Quiet => _time.GetElapsedTime(Interlocked.Read(ref _last));

    /// <param name="arrived">Takes each datagram from outside, and null when nobody has the port there.</param>
    public void Start(Action<byte[]?> arrived)
    {
        Work = Task.Run(() => Listen(arrived));
    }

    public void Send(byte[] data)
    {
        Interlocked.Exchange(ref _last, _time.GetTimestamp());
        Line.Out(data.Length);
        _ = Deliver(data);
    }

    public void Stop(string? reason)
    {
        Line.End(reason);
        _ = _stop.CancelAsync();
    }

    private async Task Deliver(byte[] data)
    {
        try
        {
            await _outside.Send(data, _stop.Token);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // A datagram may get lost.
        }
    }

    private async Task Listen(Action<byte[]?> arrived)
    {
        try
        {
            while (true)
            {
                byte[]? data = await _outside.Receive(_stop.Token);
                if (data is not null)
                {
                    Interlocked.Exchange(ref _last, _time.GetTimestamp());
                }
                arrived(data);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // It was stopped, or the host has no way there any more. Silence ends it then.
        }
        finally
        {
            _outside.Dispose();
        }
    }
}
