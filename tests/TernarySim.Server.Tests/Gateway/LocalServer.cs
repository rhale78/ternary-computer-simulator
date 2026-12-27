using System.Net;
using System.Net.Sockets;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>A TCP server of the test on 127.0.0.1.</summary>
internal sealed class LocalServer : IDisposable
{
    private readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new CancellationTokenSource();
    private int _accepted;

    /// <param name="serve">What it does with each connection.</param>
    public LocalServer(Func<TcpClient, Task> serve)
    {
        _listener.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
                Interlocked.Increment(ref _accepted);
                _ = Task.Run(async () =>
                {
                    using (client)
                    {
                        await serve(client);
                    }
                });
            }
        });
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public int Accepted => Volatile.Read(ref _accepted);

    /// <summary>Sends back what comes, and ends when the other side has ended.</summary>
    public static LocalServer Echo()
    {
        return new LocalServer(async (TcpClient client) => await client.GetStream().CopyToAsync(client.GetStream()));
    }

    /// <summary>Says nothing until the other side is gone.</summary>
    public static LocalServer Quiet(Action? gone = null)
    {
        return new LocalServer(async (TcpClient client) =>
        {
            try
            {
                while (await client.GetStream().ReadAsync(new byte[100]) > 0)
                {
                }
            }
            catch (IOException)
            {
            }
            gone?.Invoke();
        });
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Dispose();
    }
}
