using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using TernarySim.Server.Debug;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Storage;
using TernarySim.SystemImage;

namespace TernarySim.Server.Tests;

/// <summary>One server with the real system, shared by the tests below because building it takes a while.</summary>
/// <remarks>
/// 2026-12-25: every class of tests built the system for itself, a dozen at the same moment. That kept all processors and all threads
/// of the pool busy for half a minute, and tests with a time limit failed now and then. Now it is built once, and each server gets a copy.
/// </remarks>
public sealed class SystemFixture : IAsyncLifetime
{
    private static readonly Lazy<string> Built = new Lazy<string>(Build);

    internal TestServer Server { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Server = await StartWithSystem();
    }

    /// <summary>A server of its own with the real system, for tests that need other options.</summary>
    internal static async Task<TestServer> StartWithSystem(Func<ServerOptions, ServerOptions>? change = null)
    {
        // On a thread of its own, because the others wait for it.
        string built = await Task.Factory.StartNew(() => Built.Value, TaskCreationOptions.LongRunning);
        return await TestServer.Start(
            (ServerOptions o) => (change ?? ((ServerOptions same) => same))(o with { WithMachine = true, OsFolder = OsFolder() }), (string data) => Copy(built, data));
    }

    internal static string OsFolder()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "TernarySim.slnx")))
        {
            root = Path.GetDirectoryName(root)!;
        }
        return Path.Combine(root, "os");
    }

    private static string Build()
    {
        string folder = Directory.CreateTempSubdirectory("ternarysim-built-").FullName;
        AppDomain.CurrentDomain.ProcessExit += (object? _, EventArgs _) => Directory.Delete(folder, true);
        InstalledSystem? system = new SystemSetup(OsFolder(), folder, SystemBuilder.Build).Prepare(out string? problem);
        Assert.True(system is not null && problem is null, problem);
        return folder;
    }

    private static void Copy(string from, string to)
    {
        foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    public async Task DisposeAsync()
    {
        await Server.DisposeAsync();
    }

    internal static string ScreenText(byte[] block)
    {
        StringBuilder text = new StringBuilder();
        for (int row = 0; row < 25; row++)
        {
            for (int column = 0; column < 80; column++)
            {
                int at = 2 * (Block.ScreenHeader + (2 * ((row * 80) + column)));
                int character = BinaryPrimitives.ReadInt16LittleEndian(block.AsSpan(at));
                text.Append(character >= 32 ? (char)character : ' ');
            }
            text.Append('\n');
        }
        return text.ToString();
    }

    /// <summary>A browser that sees the prompt of a machine running at full speed.</summary>
    internal Task<TestSocket> ConnectAtPrompt(string blocks = "'status','screen'")
    {
        return ConnectAtPrompt(Server, blocks);
    }

    internal static async Task<TestSocket> ConnectAtPrompt(TestServer server, string blocks = "'status','screen'")
    {
        TestSocket socket = await server.Connect();
        await socket.Send("{'t':'engine','mode':'auto'}".Replace('\'', '"'));
        await socket.Send("{'t':'clock','hz':0}".Replace('\'', '"'));
        await socket.Send("{'t':'run'}".Replace('\'', '"'));
        await socket.Send(("{'t':'subscribe','fps':30,'blocks':[" + blocks + "]}").Replace('\'', '"'));
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => ScreenText(b).Contains(@"C:\>"), 120_000);
        return socket;
    }

    internal static Task Order(TestSocket socket, string json)
    {
        return socket.Send(json.Replace('\'', '"'));
    }
}

public sealed class SystemTests(SystemFixture fixture) : IClassFixture<SystemFixture>
{
    /// <summary>A new drive C must leave the user room. When this fails, look at what became large before the number is changed.</summary>
    [Fact]
    public void ANewDriveHasRoomAndTheDebuggerStillKnowsTheNames()
    {
        string data = Path.Combine(fixture.Server.Folder, "data");
        MemoryDisk disk = MemoryDisk.Load(Path.Combine(data, "disk.tfs"));
        TfsVolume volume = TfsVolume.Open(disk);
        Assert.InRange(volume.FreeSectors, 9_000, TfsVolume.MaxSectors);
        SourceStore sources = new SourceStore(SystemFixture.OsFolder(), new SharedFolder(Path.Combine(data, "share")), () => disk, SystemSetup.SystemFolder(data));
        Assert.Contains(" command/", sources.ReadSymbols(@"C:\COMMAND.EXE"));
        foreach (TfsEntry program in volume.List(@"C:\BIN").Where((TfsEntry e) => e.Name.EndsWith(".EXE", StringComparison.Ordinal)))
        {
            Assert.Contains($" bin/{program.Name[..^4]}/", sources.ReadSymbols(@"C:\BIN\" + program.Name), StringComparison.OrdinalIgnoreCase);
        }
        Assert.Contains(" samples/", sources.ReadSymbols(@"C:\SAMPLES\HELLO.EXE"));
    }

    [Fact]
    public async Task BootsToThePromptAndObeysTheKeyboard()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        await SystemFixture.Order(socket, "{'t':'text','text':'ECHO ternary works\\n'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("\nternary works "), 30_000);
    }

    [Fact]
    public async Task ShowsRegistersProcessesAndCounters()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen','cpu','os','stats'");
        JsonElement os = await socket.NextJson(Block.Os, (JsonElement o) => o.GetProperty("ready").GetBoolean());
        string[] names = os.GetProperty("processes").EnumerateArray().Select((JsonElement p) => p.GetProperty("name").GetString()!).ToArray();
        Assert.Contains("COMMAND", string.Join(' ', names).ToUpperInvariant());
        Assert.Equal(9, os.GetProperty("locks").GetArrayLength());
        Assert.True(os.GetProperty("memory").GetProperty("free").GetInt32() > 100_000);
        Assert.Contains(os.GetProperty("consoles").EnumerateArray(), (JsonElement c) => c.GetProperty("visible").GetBoolean());
        await SystemFixture.Order(socket, "{'t':'pause'}");
        JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) => !s.GetProperty("running").GetBoolean());
        Assert.Equal("pause", status.GetProperty("stop").GetProperty("kind").GetString());
        Assert.NotEqual("", status.GetProperty("where").GetProperty("text").GetString());
        await SystemFixture.Order(socket, "{'t':'setRegister','name':'X','value':1234}");
        await socket.NextJson(Block.Cpu, (JsonElement c) => c.GetProperty("registers").GetProperty("X").GetInt32() == 1234);
    }

    [Fact]
    public async Task IdleMachineDoesNotRace()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        await Task.Delay(1500);
        JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("halted").GetBoolean() && s.GetProperty("actualHz").GetDouble() > 0);
        Assert.InRange(status.GetProperty("actualHz").GetDouble(), 1e6, 2e7);
    }
}
