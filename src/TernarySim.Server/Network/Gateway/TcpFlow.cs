using System.Text;

namespace TernarySim.Server.Network.Gateway;

/// <summary>Opens the outer end of a connection. Until it returns, the machine waits. Null when the machine has been told no with <see cref="TcpFlow.Refuse"/>.</summary>
internal delegate Task<IHostConnection?> Opener(TcpFlow flow, CancellationToken stop);

/// <summary>A TCP connection of the machine and the connection of the host that belongs to it, with the two tasks that carry the bytes.</summary>
/// <remarks><see cref="Tcp"/> may only be touched while the lock is held that the constructor was given.</remarks>
internal sealed class TcpFlow
{
    /// <summary>Bytes carried at once. Small enough to share the speed fairly, large enough for one frame after the other.</summary>
    private const int Piece = 8192;

    /// <summary>For the machine to end its side after a refusal.</summary>
    private static readonly TimeSpan FarewellPatience = TimeSpan.FromSeconds(10);

    private readonly Lock _gate;
    private readonly Budget _outSpeed;
    private readonly Budget _inSpeed;
    private readonly ILogger _problems;
    private readonly CancellationTokenSource _stop = new CancellationTokenSource();
    private readonly Pulse _fromMachine = new Pulse();
    private readonly Pulse _toMachine = new Pulse();
    private string? _reason;

    public TcpFlow(MachineTcp tcp, Lock gate, Budget outSpeed, Budget inSpeed, ILogger problems)
    {
        Tcp = tcp;
        _gate = gate;
        _outSpeed = outSpeed;
        _inSpeed = inSpeed;
        _problems = problems;
        tcp.Changed = Notice;
    }

    public MachineTcp Tcp { get; }

    /// <summary>What the policy has allowed. Null as long as the machine has not said where it wants to go.</summary>
    public Permit? Permit { get; set; }

    /// <summary>Its line in the log, as soon as there is a permit.</summary>
    public LoggedFlow? Line { get; set; }

    /// <summary>Ends when nothing is left to do for the host. The machine may still be told about the end after that.</summary>
    public Task Work { get; private set; } = Task.CompletedTask;

    /// <summary>It takes up one of the places. The short wait after an orderly end does not.</summary>
    public bool IsActive => !Work.IsCompleted || !(Tcp.IsLingering || Tcp.IsClosed);

    public void Start(Opener open)
    {
        Work = Task.Run(() => Run(open));
    }

    /// <summary>Breaks off both ends. To be called with the lock held.</summary>
    public void Stop(string reason)
    {
        _reason ??= reason;
        Tcp.Abort();
        // Not Cancel: that would run whatever waits for it in here, inside the lock.
        _ = _stop.CancelAsync();
    }

    /// <summary>Lets the machine speak before there is anything outside.</summary>
    public void Accept()
    {
        lock (_gate)
        {
            Tcp.Accept();
        }
    }

    /// <summary>One line of the machine without its end. What follows it stays where it is.</summary>
    /// <returns>Null when it is longer than allowed or the machine has ended before it.</returns>
    public async Task<string?> ReadLine(int longest, CancellationToken stop)
    {
        List<byte> line = new List<byte>();
        while (true)
        {
            lock (_gate)
            {
                while (Tcp.Read(1) is [byte next])
                {
                    Tcp.Used(1);
                    if (next == '\n')
                    {
                        return Encoding.ASCII.GetString([.. line]).TrimEnd('\r');
                    }
                    line.Add(next);
                    if (line.Count > longest)
                    {
                        return null;
                    }
                }
                if (Tcp.PeerFinished)
                {
                    return null;
                }
            }
            await _fromMachine.Wait(stop);
        }
    }

    public void Say(string line)
    {
        lock (_gate)
        {
            Tcp.Write(Encoding.ASCII.GetBytes(line + "\r\n"));
        }
    }

    /// <summary>Tells the machine no and why, in words. The connection ends in order, so that it can read them.</summary>
    public void Refuse(string reason)
    {
        lock (_gate)
        {
            _reason ??= reason;
            Tcp.Write(Encoding.ASCII.GetBytes($"NO {reason}\r\n"));
            Tcp.Finish();
        }
    }

    private async Task Run(Opener open)
    {
        IHostConnection? connection = null;
        try
        {
            connection = await open(this, _stop.Token);
            if (connection is null)
            {
                await Farewell();
                return;
            }
            Accept();
            await Carry(connection);
        }
        catch (IOException e)
        {
            Break(connection is null ? e.Message : "The other side broke off.");
        }
        catch (ObjectDisposedException)
        {
            Break("The other side broke off.");
        }
        catch (OperationCanceledException)
        {
            Break("Nobody answered.");
        }
        catch (Exception e)
        {
            // Otherwise its place would stay taken until the silence ends it.
            _problems.LogError(e, "The gateway could not carry a connection");
            Break("The gateway made a mistake.");
        }
        finally
        {
            connection?.Dispose();
            lock (_gate)
            {
                Line?.End(_reason);
            }
        }
    }

    /// <summary>Lets the last words arrive. What the machine still says goes nowhere.</summary>
    private async Task Farewell()
    {
        using CancellationTokenSource patience = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        patience.CancelAfter(FarewellPatience);
        while (true)
        {
            lock (_gate)
            {
                Tcp.Used(Tcp.Read(int.MaxValue).Length);
                if (Tcp.IsClosed || Tcp.IsLingering)
                {
                    return;
                }
            }
            await _fromMachine.Wait(patience.Token);
        }
    }

    private void Break(string reason)
    {
        lock (_gate)
        {
            Stop(reason);
        }
    }

    /// <summary>Runs until both directions have ended, or one has failed.</summary>
    private async Task Carry(IHostConnection connection)
    {
        Task out_ = CarryOut(connection);
        Task in_ = CarryIn(connection.Stream);
        Task first = await Task.WhenAny(out_, in_);
        if (!first.IsCompletedSuccessfully)
        {
            // The other direction must not wait for something that never comes.
            _ = _stop.CancelAsync();
            try
            {
                await Task.WhenAll(out_, in_);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
            {
                // The first failure is the one to tell about.
            }
            await first;
        }
        await Task.WhenAll(out_, in_);
    }

    private async Task CarryOut(IHostConnection connection)
    {
        while (true)
        {
            byte[] bytes;
            bool isAtEnd;
            lock (_gate)
            {
                bytes = Tcp.Read(Piece);
                isAtEnd = Tcp.PeerFinished;
            }
            if (bytes.Length > 0)
            {
                await Pace(_outSpeed, bytes.Length);
                await connection.Stream.WriteAsync(bytes, _stop.Token);
                Line?.Out(bytes.Length);
                lock (_gate)
                {
                    Tcp.Used(bytes.Length);
                }
            }
            else if (isAtEnd)
            {
                // The end can be a message, and a server that does not read can hold it up.
                await connection.EndSending().WaitAsync(_stop.Token);
                return;
            }
            else
            {
                await _fromMachine.Wait(_stop.Token);
            }
        }
    }

    private async Task CarryIn(Stream stream)
    {
        byte[] buffer = new byte[Piece];
        while (true)
        {
            int room;
            lock (_gate)
            {
                room = Tcp.Room;
            }
            if (room == 0)
            {
                await _toMachine.Wait(_stop.Token);
                continue;
            }
            int length = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(room, Piece)), _stop.Token);
            if (length == 0)
            {
                lock (_gate)
                {
                    Tcp.Finish();
                }
                return;
            }
            await Pace(_inSpeed, length);
            Line?.In(length);
            lock (_gate)
            {
                Tcp.Write(buffer.AsSpan(0, length));
            }
        }
    }

    private Task Pace(Budget speed, int bytes)
    {
        TimeSpan wait = speed.Take(bytes);
        return wait > TimeSpan.Zero ? Task.Delay(wait, _stop.Token) : Task.CompletedTask;
    }

    /// <summary>Called by <see cref="Tcp"/>, so inside the lock.</summary>
    private void Notice()
    {
        if (Tcp.IsClosed && !Tcp.EndedWell)
        {
            _reason ??= Tcp.WasReset ? "The machine broke off." : "The machine did not answer.";
            _ = _stop.CancelAsync();
        }
        _fromMachine.Set();
        _toMachine.Set();
    }
}
