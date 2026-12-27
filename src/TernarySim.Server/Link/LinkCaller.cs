using System.Net;
using System.Net.WebSockets;

namespace TernarySim.Server.Link;

/// <summary>What became of a call.</summary>
internal enum CallResult
{
    Connected,

    /// <summary>Nothing listens there.</summary>
    Silent,

    /// <summary>A TernarySim that does not want this cable now.</summary>
    Refused,

    /// <summary>A TernarySim without a free place.</summary>
    Full,

    /// <summary>Some other program.</summary>
    Stranger,
}

/// <summary>
/// Calls another TernarySim on this computer, for the serial cable and for the network. Never another address, whatever is chosen:
/// the port is all there is to choose. So no proxy, and whoever answers there cannot send us on to somebody else.
/// </summary>
internal sealed class LinkCaller(HttpMessageHandler network, Func<TimeSpan, CancellationToken, Task> wait) : IDisposable
{
    /// <summary>The pause after a new choice and after a connection. It doubles with every call that leads to nothing.</summary>
    private static readonly TimeSpan FirstPause = TimeSpan.FromSeconds(1);

    /// <summary>
    /// So long a user waits at most who has started the other side again and looks at "connecting". A longer limit would save
    /// nothing worth that wait: a call stays on this computer and costs next to nothing.
    /// </summary>
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(3);

    private readonly HttpMessageInvoker _direct = new HttpMessageInvoker(network);

    public static HttpMessageHandler Direct()
    {
        return new SocketsHttpHandler { UseProxy = false, UseCookies = false, AllowAutoRedirect = false };
    }

    /// <summary>Calls until it is stopped, with a pause after each call.</summary>
    /// <param name="call">Returns when the call has failed or the connection has ended; true when there was a connection.</param>
    public async Task Repeat(Func<Task<bool>> call, CancellationToken stop)
    {
        TimeSpan pause = FirstPause;
        try
        {
            while (true)
            {
                if (await call())
                {
                    // Whoever was there a moment ago is probably only being restarted.
                    pause = FirstPause;
                }
                await wait(pause, stop);
                pause = pause * 2 < LongestPause ? pause * 2 : LongestPause;
            }
        }
        catch (Exception e) when (e is OperationCanceledException || (e is WebSocketException && stop.IsCancellationRequested))
        {
            // Something else was chosen, or the server stops. A call can fail for a reason of its own at the same moment, and then it
            // ends with the other exception.
        }
    }

    /// <summary>One call. The socket has got its headers already, among them the one that says who calls.</summary>
    public async Task<CallResult> Connect(ClientWebSocket socket, int port, string path, string protocol, CancellationToken stop)
    {
        socket.Options.CollectHttpResponseDetails = true;
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        socket.Options.AddSubProtocol(protocol);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(Patience);
        try
        {
            await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}{path}"), _direct, timeout.Token);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException && !stop.IsCancellationRequested)
        {
            return socket.HttpStatusCode switch
            {
                HttpStatusCode.Conflict => CallResult.Refused,
                HttpStatusCode.ServiceUnavailable => CallResult.Full,
                0 when e.InnerException is not HttpRequestException { HttpRequestError: HttpRequestError.InvalidResponse } => CallResult.Silent,
                _ => CallResult.Stranger,
            };
        }
        // ClientWebSocket is content with a server that names no protocol at all.
        return socket.SubProtocol == protocol ? CallResult.Connected : CallResult.Stranger;
    }

    public void Dispose()
    {
        _direct.Dispose();
    }
}
