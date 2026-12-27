using System.Buffers.Binary;
using System.Net.WebSockets;
using System.Threading.Channels;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Server.Link;

/// <summary>One connection to another TernarySim. Trytes travel as 16-bit numbers, lowest byte first, in binary messages.</summary>
/// <param name="partner">The port of the TernarySim at the other end.</param>
/// <param name="longest">Trytes in the longest message that is allowed. A longer one ends the connection.</param>
internal sealed class LinkLine(int partner, int longest = LinkLine.MaxTrytesPerMessage)
{
    public const int MaxTrytesPerMessage = 729;

    /// <summary>The close code that says: the user has pulled the cable. Any other end is an accident, after which the caller tries again.</summary>
    private const WebSocketCloseStatus Unplugged = (WebSocketCloseStatus)4000;

    private readonly Channel<byte[]> _outgoing = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _cut = new CancellationTokenSource();
    private readonly TaskCompletionSource _ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _waiting;
    private long _lost;
    private volatile bool _pulledHere;

    /// <summary>The port of the TernarySim at the other end.</summary>
    public int Partner { get; } = partner;

    /// <summary>Completes when the line is out of the socket, also when it never got as far as Run.</summary>
    public Task Ended => _ended.Task;

    /// <summary>Trytes the other side did not take in time.</summary>
    public long Lost => Interlocked.Read(ref _lost);

    /// <summary>Hands over trytes for the other side. As many as fit into a message stay together.</summary>
    /// <returns>False when some of them got lost, because the other side takes them too slowly.</returns>
    public bool Send(ReadOnlySpan<short> trytes)
    {
        bool complete = true;
        while (trytes.Length > 0)
        {
            ReadOnlySpan<short> part = trytes[..Math.Min(trytes.Length, longest)];
            trytes = trytes[part.Length..];
            if (Interlocked.Add(ref _waiting, part.Length) > SerialCable.Capacity)
            {
                Interlocked.Add(ref _waiting, -part.Length);
                Interlocked.Add(ref _lost, part.Length);
                complete = false;
                continue;
            }
            byte[] message = new byte[2 * part.Length];
            for (int i = 0; i < part.Length; i++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(message.AsSpan(2 * i), part[i]);
            }
            _outgoing.Writer.TryWrite(message);
        }
        return complete;
    }

    /// <summary>The user pulls the cable: the other side is told, so that it does not try again.</summary>
    public void Unplug()
    {
        _pulledHere = true;
        _outgoing.Writer.TryComplete();
        _cut.CancelAfter(2000);
    }

    public void Abort()
    {
        _cut.Cancel();
    }

    /// <summary>The line is out of the socket. Whoever waits for that may go on.</summary>
    public void End()
    {
        _ended.TrySetResult();
    }

    /// <summary>Runs until either side ends it.</summary>
    /// <returns>True when the user of the other side has pulled the cable.</returns>
    public async Task<bool> Run(WebSocket socket, Func<short[], Task> deliver, CancellationToken stop)
    {
        using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(stop, _cut.Token);
        Task sending = SendLoop(socket, ending.Token);
        bool pulledThere = false;
        try
        {
            pulledThere = await ReceiveLoop(socket, deliver, ending.Token) && !_pulledHere;
            _outgoing.Writer.TryComplete();
            ending.CancelAfter(2000);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or InvalidDataException)
        {
            ending.Cancel();
        }
        finally
        {
            await sending;
            socket.Abort();
        }
        return pulledThere;
    }

    private async Task<bool> ReceiveLoop(WebSocket socket, Func<short[], Task> deliver, CancellationToken stop)
    {
        // One byte more than allowed, to notice a message that is too long.
        byte[] buffer = new byte[(2 * longest) + 1];
        while (true)
        {
            int length = 0;
            ValueWebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(buffer.AsMemory(length), stop);
                length += part.Count;
                if (length == buffer.Length)
                {
                    throw new InvalidDataException("The message is too long.");
                }
            }
            while (!part.EndOfMessage);
            if (part.MessageType == WebSocketMessageType.Close)
            {
                return socket.CloseStatus == Unplugged;
            }
            await deliver(Decode(part.MessageType, buffer.AsSpan(0, length))).WaitAsync(stop);
        }
    }

    private static short[] Decode(WebSocketMessageType type, ReadOnlySpan<byte> message)
    {
        if (type != WebSocketMessageType.Binary || message.Length % 2 != 0)
        {
            throw new InvalidDataException("The message has the wrong form.");
        }
        short[] trytes = new short[message.Length / 2];
        for (int i = 0; i < trytes.Length; i++)
        {
            trytes[i] = BinaryPrimitives.ReadInt16LittleEndian(message[(2 * i)..]);
            if (trytes[i] is < -T3.TryteMax or > T3.TryteMax)
            {
                throw new InvalidDataException("That is not a tryte.");
            }
        }
        return trytes;
    }

    private async Task SendLoop(WebSocket socket, CancellationToken stop)
    {
        try
        {
            await foreach (byte[] message in _outgoing.Reader.ReadAllAsync(stop))
            {
                await socket.SendAsync(message.AsMemory(), WebSocketMessageType.Binary, true, stop);
                Interlocked.Add(ref _waiting, -message.Length / 2);
            }
            await socket.CloseOutputAsync(_pulledHere ? Unplugged : WebSocketCloseStatus.NormalClosure, null, stop);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
            // The receive loop sees the same end.
        }
    }
}
