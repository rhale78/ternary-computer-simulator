using System.Buffers.Binary;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using TernarySim.Server;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>A complete server on a free port with a folder of its own.</summary>
internal sealed class TestServer : IAsyncDisposable
{
    private TestServer(TernaryServer server, string folder)
    {
        Server = server;
        Folder = folder;
        Http = new HttpClient { BaseAddress = new Uri(server.Address.Replace("localhost", "127.0.0.1")) };
    }

    public TernaryServer Server { get; }

    public string Folder { get; }

    public HttpClient Http { get; }

    /// <param name="change">Other options than the usual ones.</param>
    /// <param name="prepare">Puts files into the data folder before the server looks into it.</param>
    public static async Task<TestServer> Start(Func<ServerOptions, ServerOptions>? change = null, Action<string>? prepare = null)
    {
        string folder = Directory.CreateTempSubdirectory("ternarysim-server-").FullName;
        ServerOptions options = new ServerOptions
        {
            Port = 0,
            DataFolder = Path.Combine(folder, "data"),
            OsFolder = Path.Combine(folder, "os"),
            WebFolder = Path.Combine(folder, "web"),
            OpenBrowser = false,
            LogToFile = false,
            WithMachine = false,
        };
        prepare?.Invoke(options.DataFolder);
        TernaryServer server = TernaryServer.Create(change is null ? options : change(options));
        await server.Start();
        return new TestServer(server, folder);
    }

    public async Task<JsonElement> Get(string path)
    {
        string text = await Http.GetStringAsync(path);
        return JsonDocument.Parse(text).RootElement;
    }

    public async Task<TestSocket> Connect(string? origin = null)
    {
        ClientWebSocket socket = new ClientWebSocket();
        if (origin is not null)
        {
            socket.Options.SetRequestHeader("Origin", origin);
        }
        await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{Http.BaseAddress!.Port}/ws"), new CancellationTokenSource(10000).Token);
        return new TestSocket(socket);
    }

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        await Server.DisposeAsync();
        try
        {
            Directory.Delete(Folder, true);
        }
        catch (IOException)
        {
            // A virus scanner may still hold a file. The folder is in the temporary directory.
        }
    }
}

internal sealed class TestSocket(ClientWebSocket socket) : IDisposable
{
    public ClientWebSocket Socket { get; } = socket;

    public Task Send(string json)
    {
        return Socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, CancellationToken.None);
    }

    /// <summary>The next message, either an event or a frame.</summary>
    public async Task<(JsonElement? Event, Frame? Frame)> Next(int timeoutMs = 10000)
    {
        using CancellationTokenSource timeout = new CancellationTokenSource(timeoutMs);
        MemoryStream message = new MemoryStream();
        byte[] buffer = new byte[65536];
        WebSocketReceiveResult part;
        do
        {
            part = await Socket.ReceiveAsync(buffer, timeout.Token);
            message.Write(buffer, 0, part.Count);
        }
        while (!part.EndOfMessage);
        return part.MessageType switch
        {
            WebSocketMessageType.Text => (JsonDocument.Parse(message.ToArray()).RootElement, null),
            WebSocketMessageType.Binary => (null, Frame.Parse(message.ToArray())),
            _ => throw new InvalidOperationException($"The server closed the connection: {Socket.CloseStatus} {Socket.CloseStatusDescription}"),
        };
    }

    public async Task<JsonElement> NextEvent(string type, int timeoutMs = 10000)
    {
        DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < end)
        {
            (JsonElement? found, _) = await Next(timeoutMs);
            if (found is not null && found.Value.GetProperty("t").GetString() == type)
            {
                return found.Value;
            }
        }
        throw new TimeoutException($"No '{type}' event arrived.");
    }

    private byte[]? lastScreen;

    /// <summary>Waits for a frame with a block that fulfils the condition and returns its payload.</summary>
    public async Task<byte[]> NextBlock(byte type, int id = 0, Func<byte[], bool>? condition = null, int timeoutMs = 10000)
    {
        DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < end)
        {
            (_, Frame? frame) = await Next(timeoutMs);
            lastScreen = frame?.Find(Block.Screen, 0) ?? lastScreen;
            byte[]? payload = frame?.Find(type, id);
            if (payload is not null && (condition is null || condition(payload)))
            {
                return payload;
            }
        }
        throw new TimeoutException($"No block {type} with the wanted content arrived. The screen: {(lastScreen is null ? "none" : SystemFixture.ScreenText(lastScreen).Trim())}");
    }

    public async Task<JsonElement> NextJson(byte type, Func<JsonElement, bool>? condition = null, int timeoutMs = 10000)
    {
        byte[] payload = await NextBlock(type, 0, (byte[] p) => condition is null || condition(JsonDocument.Parse(p).RootElement), timeoutMs);
        return JsonDocument.Parse(payload).RootElement;
    }

    public void Dispose()
    {
        Socket.Dispose();
    }
}

/// <summary>Reads frames strictly by the description in web/src/net/protocol.ts, independent of the server's writer.</summary>
internal sealed record Frame(double Cycle, List<(byte Type, int Id, byte[] Payload)> Blocks)
{
    public byte[]? Find(byte type, int id = 0)
    {
        foreach ((byte blockType, int blockId, byte[] payload) in Blocks)
        {
            if (blockType == type && blockId == id)
            {
                return payload;
            }
        }
        return null;
    }

    public static Frame Parse(byte[] data)
    {
        Assert.Equal("TRN1"u8.ToArray(), data[..4]);
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4));
        double cycle = BinaryPrimitives.ReadDoubleLittleEndian(data.AsSpan(8));
        List<(byte Type, int Id, byte[] Payload)> blocks = new List<(byte Type, int Id, byte[] Payload)>();
        int at = 16;
        for (uint i = 0; i < count; i++)
        {
            Assert.Equal(0, data[at + 1]);
            int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at + 4));
            blocks.Add((data[at], BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 2)), data[(at + 8)..(at + 8 + length)]));
            int padded = (length + 7) / 8 * 8;
            Assert.All(data[(at + 8 + length)..(at + 8 + padded)], (byte b) => Assert.Equal(0, b));
            at += 8 + padded;
        }
        Assert.Equal(data.Length, at);
        return new Frame(cycle, blocks);
    }
}
