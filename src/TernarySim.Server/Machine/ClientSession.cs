using System.Buffers;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Channels;
using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Machine;

/// <summary>
/// One browser. The machine thread fills <see cref="Frame"/> and hands it over; a separate loop does the sending, so a
/// slow browser never holds up the machine. While a frame is still on its way no new one is built.
/// </summary>
public sealed class ClientSession
{
    public const int MaxMessageBytes = 1 << 20;

    private const int MaxWaitingEvents = 4000;
    private const int MaxWaitingBytes = 16 << 20;

    private static readonly byte[] FrameMarker = [];

    private readonly WebSocket? _socket;
    private readonly Action _frameSent;
    private readonly Channel<byte[]> _outgoing = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
    private int _frameOnItsWay;
    private int _waitingEvents;
    private int _waitingBytes;

    /// <param name="socket">Null in tests that read the frames themselves.</param>
    /// <param name="frameSent">Called when the next frame may be built.</param>
    public ClientSession(WebSocket? socket, Action frameSent)
    {
        _socket = socket;
        _frameSent = frameSent;
    }

    /// <summary>A browser on another computer: it may ask for pictures of the machine, everything else it says is ignored.</summary>
    public bool IsViewer { get; init; }

    // The machine thread owns everything in this group.
    internal FrameBuffer Frame { get; } = new FrameBuffer();

    internal HashSet<string> Blocks { get; } = new HashSet<string>();

    /// <summary>The codes of the keys that this browser has pressed and not released yet.</summary>
    internal HashSet<int> KeysDown { get; } = new HashSet<int>();

    /// <summary>The contacts of the header J10 that this browser holds, and that nobody else has moved since.</summary>
    internal HashSet<int> PinsHeld { get; } = new HashSet<int>();

    internal double FramePeriod { get; set; } = 1.0 / 30;

    internal double NextFrameAt { get; set; }

    internal double LastFrameAt { get; set; }

    internal double NextStatusAt { get; set; }

    internal double NextHeartbeatAt { get; set; }

    internal long SeenStatus { get; set; } = -1;

    internal long SeenSlow { get; set; } = -1;

    internal double NextSlowAt { get; set; }

    /// <summary>A step was made or the wishes changed: send at once.</summary>
    internal bool FrameWanted { get; set; }

    internal List<WatchedPart> Watches { get; } = new List<WatchedPart>();

    /// <summary>The list as the browser sent it, for when the circuit is replaced.</summary>
    internal WatchItem[] WatchItems { get; set; } = [];

    internal MemoryWindow[] Windows { get; set; } = [];

    internal bool CanTakeFrame => Volatile.Read(ref _frameOnItsWay) == 0;

    internal void SendFrame()
    {
        Volatile.Write(ref _frameOnItsWay, 1);
        _outgoing.Writer.TryWrite(FrameMarker);
    }

    public void SendEvent<T>(T message, JsonTypeInfo<T> typeInfo)
    {
        byte[] item = JsonSerializer.SerializeToUtf8Bytes(message, typeInfo);
        if (Interlocked.Increment(ref _waitingEvents) > MaxWaitingEvents || Interlocked.Add(ref _waitingBytes, item.Length) > MaxWaitingBytes)
        {
            // This browser has stopped reading. It gets a fresh start when it connects again. The send loop is probably
            // stuck in the middle of a message, which only an abort ends.
            _outgoing.Writer.TryComplete();
            _socket?.Abort();
            return;
        }
        _outgoing.Writer.TryWrite(item);
    }

    /// <summary>Without a socket, in tests and in a page that has the machine itself: takes the finished frame, or null when none waits.</summary>
    internal byte[]? TakeFrame()
    {
        if (CanTakeFrame)
        {
            return null;
        }
        byte[] frame = Frame.Written.ToArray();
        Volatile.Write(ref _frameOnItsWay, 0);
        return frame;
    }

    /// <summary>Without a socket: takes the events that wait.</summary>
    internal List<string> TakeEvents()
    {
        List<string> events = new List<string>();
        while (_outgoing.Reader.TryRead(out byte[]? item))
        {
            if (!ReferenceEquals(item, FrameMarker))
            {
                Interlocked.Decrement(ref _waitingEvents);
                Interlocked.Add(ref _waitingBytes, -item.Length);
                events.Add(System.Text.Encoding.UTF8.GetString(item));
            }
        }
        return events;
    }

    /// <summary>Runs until the browser leaves.</summary>
    public async Task Run(Action<ClientMessage> receive, CancellationToken stop)
    {
        using CancellationTokenSource leaving = CancellationTokenSource.CreateLinkedTokenSource(stop);
        Task sending = SendLoop(leaving.Token);
        try
        {
            await ReceiveLoop(receive, leaving.Token);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException)
        {
            // The usual way for a browser tab to go.
        }
        finally
        {
            leaving.Cancel();
            await sending;
        }
    }

    private async Task ReceiveLoop(Action<ClientMessage> receive, CancellationToken stop)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(16384);
        try
        {
            while (true)
            {
                int length = 0;
                ValueWebSocketReceiveResult part;
                do
                {
                    if (length == buffer.Length)
                    {
                        byte[] larger = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                        buffer.CopyTo(larger, 0);
                        ArrayPool<byte>.Shared.Return(buffer);
                        buffer = larger;
                    }
                    part = await _socket!.ReceiveAsync(buffer.AsMemory(length), stop);
                    length += part.Count;
                    if (length > MaxMessageBytes)
                    {
                        await _socket.CloseOutputAsync(WebSocketCloseStatus.MessageTooBig, "Messages may have at most 1 MB.", stop);
                        return;
                    }
                }
                while (!part.EndOfMessage);
                if (part.MessageType == WebSocketMessageType.Close)
                {
                    await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, stop);
                    return;
                }
                ClientMessage? message = null;
                try
                {
                    message = JsonSerializer.Deserialize(buffer.AsSpan(0, length), WireInput.Default.ClientMessage);
                }
                catch (JsonException e)
                {
                    SendEvent(new NoticeEvent("notice", "error", "A message from this page could not be read: " + e.Message), WireJson.Default.NoticeEvent);
                }
                if (message is not null)
                {
                    receive(message);
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private async Task SendLoop(CancellationToken stop)
    {
        try
        {
            await foreach (byte[] item in _outgoing.Reader.ReadAllAsync(stop))
            {
                if (ReferenceEquals(item, FrameMarker))
                {
                    await _socket!.SendAsync(Frame.Written, WebSocketMessageType.Binary, true, stop);
                    Volatile.Write(ref _frameOnItsWay, 0);
                    _frameSent();
                }
                else
                {
                    Interlocked.Decrement(ref _waitingEvents);
                    Interlocked.Add(ref _waitingBytes, -item.Length);
                    await _socket!.SendAsync(item.AsMemory(), WebSocketMessageType.Text, true, stop);
                }
            }
            _socket!.Abort();
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
            // The receive loop sees the same end and cleans up.
        }
    }
}
