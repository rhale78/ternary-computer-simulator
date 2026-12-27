using System.Text.Json;
using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Server.Debug;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.SystemImage.Bare;

namespace TernarySim.Server.Tests;

public sealed class BareMachineTests : IDisposable
{
    private const string System = """
        _start: MOV A, 1
        loop:   ADD A, 1
                ST  [3000], A
                JMP loop
        """;

    private readonly HostBench _bench = new HostBench();

    public void Dispose()
    {
        _bench.Dispose();
    }

    [Fact]
    public void ItStandsBeforeTheFirstInstruction()
    {
        ClientSession client = _bench.Connect("status", "cpu");
        _bench.Run(System);
        Load(_bench, "NOP\n_start: MOV A, 5\n HLT");
        JsonElement status = _bench.StatusAfter(client, 100);
        Assert.False(status.GetProperty("running").GetBoolean());
        Assert.Equal("Before the first instruction", status.GetProperty("stop").GetProperty("text").GetString());
        JsonElement bare = status.GetProperty("bare");
        Assert.Equal((1000, 1001, 1000, true), (bare.GetProperty("base").GetInt32(), bare.GetProperty("start").GetInt32(), bare.GetProperty("stack").GetInt32(),
            bare.GetProperty("wasOn").GetBoolean()));
        Assert.Equal("_start", status.GetProperty("where").GetProperty("symbol").GetString());
        Assert.Equal((1001, 0L), (_bench.Computer.Cpu.Pc, _bench.Computer.Cpu.Instructions));
        Assert.Null(_bench.Computer.Disk.Store);
        Assert.DoesNotContain(_bench.Host.Debug.Images, (ProgramImage i) => i.Id == DebugInfo.KernelId);
    }

    [Theory]
    [InlineData("MOV A, 5\n HLT", "halt", "The program has ended")]
    [InlineData("MOV A, 5", "trap", "There is no instruction at 1002")]
    [InlineData("MOV A, 5\nbad: DIV A, 0\n HLT", "trap", "A division by zero at bad")]
    public void TheEndIsExplained(string program, string kind, string text)
    {
        ClientSession client = _bench.Connect("status");
        _bench.Run(System);
        Load(_bench, "_start: " + program);
        _bench.Send(client, new ClientMessage { T = "run" });
        JsonElement stop = _bench.StatusAfter(client, 200).GetProperty("stop");
        Assert.Equal(kind, stop.GetProperty("kind").GetString());
        Assert.StartsWith(text, stop.GetProperty("text").GetString());
    }

    [Fact]
    public void AStepIntoAnEmptyVectorIsExplainedToo()
    {
        ClientSession client = _bench.Connect("status", "trace");
        Load(_bench, "_start: MOV A, 5");
        _bench.Send(client, new ClientMessage { T = "step", Unit = "instruction", Count = 2 });
        Assert.StartsWith("There is no instruction at", _bench.StatusAfter(client, 100).GetProperty("stop").GetProperty("text").GetString());
    }

    [Fact]
    public void AProgramMayBringItsOwnHandlerAtTheUsualPlace()
    {
        ClientSession client = _bench.Connect("status");
        Load(_bench, """
            _start: MOV X, -18
                    MOV A, 163 ; one tryte of HLT is made below
                    LDT A, [handler]
                    STT [X], A
                    DIV B, 0
            handler: HLT
            """);
        _bench.Send(client, new ClientMessage { T = "run" });
        Assert.StartsWith("The program has ended", _bench.StatusAfter(client, 200).GetProperty("stop").GetProperty("text").GetString());
        Assert.Equal(-17, _bench.Computer.Cpu.Pc);
    }

    [Fact]
    public void TernDosComesBackExactlyAsItWasLeft()
    {
        ClientSession client = _bench.Connect("status");
        _bench.Run(System);
        _bench.Pass(50);
        _bench.Send(client, new ClientMessage { T = "pause" });
        _bench.Send(client, new ClientMessage { T = "text", Text = "dir" });
        _bench.Pass(20);
        byte[] before = Snapshot.Save(_bench.Computer);
        ISectorStore? disk = _bench.Computer.Disk.Store;
        string[] images = _bench.Host.Debug.Images.Select((ProgramImage i) => i.Id).ToArray();

        Load(_bench, "_start: MOV A, 7\n ST [0], A\n OUT 50, A\n HLT");
        _bench.Send(client, new ClientMessage { T = "run" });
        _bench.Pass(100);
        Load(_bench, "_start: MOV A, 8\n HLT");
        Leave(_bench);

        // At once, because the clock with the time of day goes on also while the processor stands.
        Assert.Equal(Plain(before), Plain(Snapshot.Save(_bench.Computer)));
        JsonElement status = _bench.StatusAfter(client, 50);
        Assert.Same(disk, _bench.Computer.Disk.Store);
        Assert.Equal(images, _bench.Host.Debug.Images.Select((ProgramImage i) => i.Id));
        Assert.Equal(JsonValueKind.Null, status.GetProperty("bare").ValueKind);
        Assert.Equal("Paused", status.GetProperty("stop").GetProperty("text").GetString());
    }

    [Fact]
    public void ARunningSystemGoesOnRunning()
    {
        ClientSession client = _bench.Connect("status");
        _bench.Run(System);
        _bench.Pass(50);
        Load(_bench, "_start: HLT");
        long instructions = 0;
        Leave(_bench);
        instructions = _bench.Computer.Cpu.Instructions;
        Assert.True(_bench.StatusAfter(client, 100).GetProperty("running").GetBoolean());
        Assert.True(_bench.Computer.Cpu.Instructions > instructions);
    }

    [Fact]
    public void AMachineThatWasOffIsOffAgain()
    {
        ClientSession client = _bench.Connect("status");
        _bench.Run(System);
        _bench.Send(client, new ClientMessage { T = "power", On = false });
        Load(_bench, "_start: HLT");
        Assert.True(_bench.StatusAfter(client, 50).GetProperty("powered").GetBoolean());
        Leave(_bench);
        JsonElement status = _bench.StatusAfter(client, 50);
        Assert.False(status.GetProperty("powered").GetBoolean());
        Assert.Equal("Switched off", status.GetProperty("stop").GetProperty("text").GetString());
    }

    [Theory]
    [InlineData("reset")]
    [InlineData("power")]
    public void ResetAndPowerLoadTheProgramAgain(string button)
    {
        ClientSession client = _bench.Connect("status");
        _bench.Run(System);
        Load(_bench, "_start: MOV A, 7\n ST [500], A\n HLT");
        _bench.Send(client, new ClientMessage { T = "run" });
        _bench.Pass(100);
        Assert.Equal(7, _bench.Computer.Memory.ReadWord(500));
        _bench.Send(client, new ClientMessage { T = button, On = false });
        _bench.Send(client, new ClientMessage { T = button, On = true });
        _bench.Pass(50);
        Assert.Equal((1000, 0), (_bench.Computer.Cpu.Pc, _bench.Computer.Memory.ReadWord(500)));
        Leave(_bench);
        Assert.NotNull(_bench.Computer.Disk.Store);
    }

    [Fact]
    public async Task BreakpointsOfTernDosSleepMeanwhile()
    {
        ClientSession client = _bench.Connect("status");
        _bench.Run(System);
        _bench.Send(client, new ClientMessage { T = "pause" });
        Task<BreakpointDto[]> set = _bench.Host.Ask(() => _bench.Host.SetBreakpoints([new BreakpointDto { Id = 0, Kind = "code", Address = 1002, Enabled = true }]));
        _bench.Host.Tick();
        await set;
        Load(_bench, "_start: MOV A, 7\n MOV B, 7\n HLT");
        _bench.Send(client, new ClientMessage { T = "run" });
        Assert.Equal("halt", _bench.StatusAfter(client, 100).GetProperty("stop").GetProperty("kind").GetString());
        Leave(_bench);
        _bench.Send(client, new ClientMessage { T = "run" });
        Assert.Equal("breakpoint", _bench.StatusAfter(client, 100).GetProperty("stop").GetProperty("kind").GetString());
    }

    [Fact]
    public void StepsBackAndSourceLinesWork()
    {
        ClientSession client = _bench.Connect("status");
        _bench.Send(client, new ClientMessage { T = "record", On = true });
        Load(_bench, "_start: MOV A, 7\n CALL twice\n HLT\ntwice: ADD A, A\n RET");
        _bench.Send(client, new ClientMessage { T = "step", Unit = "instruction", Count = 1 });
        _bench.Send(client, new ClientMessage { T = "step", Unit = "over", Count = 1 });
        JsonElement status = _bench.StatusAfter(client, 100);
        Assert.Equal(14, _bench.Computer.Cpu.Registers[(int)Reg.A + 4]);
        Assert.Equal(("TEST.ASM", 3, "HLT"), (status.GetProperty("where").GetProperty("file").GetString(), status.GetProperty("where").GetProperty("line").GetInt32(),
            status.GetProperty("where").GetProperty("source").GetString()));
        _bench.Send(client, new ClientMessage { T = "step", Unit = "back", Count = 4 });
        _bench.Pass(20);
        Assert.Equal((1000, 0), (_bench.Computer.Cpu.Pc, _bench.Computer.Cpu.Registers[(int)Reg.A + 4]));
    }

    [Theory]
    [InlineData("fast")]
    [InlineData("gates")]
    [InlineData("transistors")]
    public void AllEnginesRunTheSamples(string engine)
    {
        using HostBench bench = new HostBench(withBoard: true);
        ClientSession client = bench.Connect("status");
        bench.Send(client, new ClientMessage { T = "engine", Mode = engine });
        bench.Send(client, new ClientMessage { T = "clock", Hz = 100_000 });
        foreach ((string file, int sum) in ((string, int)[])[("ADD.ASM", 42), ("SUM.ASM", 43)])
        {
            BareProgram program = Load(bench, Sample(file));
            bench.Send(client, new ClientMessage { T = "run" });
            Assert.Equal("halt", EndOf(bench, client));
            Assert.Equal(sum, bench.Computer.Memory.ReadWord(program.Base + program.Symbols.Find("sum")!.Value));
        }

        // Shorter versions of the other two: the whole screen and a tenth of a second are too much for transistors.
        Load(bench, Sample("HELLO.ASM").Replace("80 * 25", "20"));
        bench.Send(client, new ClientMessage { T = "run" });
        Assert.Equal("halt", EndOf(bench, client));
        Assert.Equal('H', bench.Computer.Memory.ReadTryte(MemorySystem.VramCentre + (2 * ((80 * 12) + 27))));

        Load(bench, Sample("BLINK.ASM").Replace("500000", "200"));
        bench.Send(client, new ClientMessage { T = "run" });
        HashSet<int> levels = [];
        for (int i = 0; i < 40 && levels.Count < 3; i++)
        {
            bench.Clock.Pass(0.7);
            bench.Host.Tick();
            levels.Add(bench.Computer.ReadPort(0));
        }
        Assert.Equal([-1, 0, 1], levels.Order());
    }

    private static byte[] Plain(byte[] snapshot)
    {
        byte[] data = new byte[BitConverter.ToInt32(snapshot, 8)];
        Assert.True(global::System.IO.Compression.BrotliDecoder.TryDecompress(snapshot.AsSpan(32), data, out _));
        return data;
    }

    private static string? EndOf(HostBench bench, ClientSession client)
    {
        for (int i = 0; i < 20; i++)
        {
            JsonElement status = bench.StatusAfter(client, 20);
            if (!status.GetProperty("running").GetBoolean())
            {
                return status.GetProperty("stop").GetProperty("kind").GetString();
            }
        }
        return null;
    }

    private static string Sample(string name)
    {
        return File.ReadAllText(Path.Combine(OsFolder(), "bare", name));
    }

    private static string OsFolder()
    {
        string folder = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(folder, "os", "bare")))
        {
            folder = Path.GetDirectoryName(folder.TrimEnd(Path.DirectorySeparatorChar)) ?? throw new DirectoryNotFoundException("os/bare");
        }
        return Path.Combine(folder, "os");
    }

    /// <summary>The way a real computer goes: reset, ROM, boot sector, program. TernDOS and its ROM come back afterwards.</summary>
    [Theory]
    [InlineData(BareStart.Disk, "Before the first instruction of the BIOS")]
    [InlineData(BareStart.Rom, "Before the first instruction of the ROM")]
    public void ItCanStartFromADiskOrARom(BareStart from, string text)
    {
        ClientSession client = _bench.Connect("status");
        string os = OsFolder();
        _bench.Run(System);
        _bench.Computer.Memory.LoadRom(SystemImage.SystemBuilder.BuildRom(os).Program!.Image);
        short[] rom = _bench.Computer.Memory.Rom.ToArray();
        ISectorStore? disk = _bench.Computer.Disk.Store;
        Toolchain.Asm.AssemblyOutput boot = SystemImage.SystemBuilder.BuildBoot(os);
        BareProgram good = Load(_bench, "_start: MOV A, 5\n ST [value], A\n HLT\nvalue: .word 0", from, boot);
        JsonElement status = _bench.StatusAfter(client, 100);
        Assert.Equal(text, status.GetProperty("stop").GetProperty("text").GetString());
        Assert.Equal(from.ToString().ToLowerInvariant(), status.GetProperty("bare").GetProperty("from").GetString());
        Assert.Equal(Computer.ResetAddress, _bench.Computer.Cpu.Pc);
        for (int again = 0; again < 2; again++)
        {
            _bench.Send(client, new ClientMessage { T = "run" });
            Assert.StartsWith("The program has ended", StopOf(client));
            Assert.Equal(5, _bench.Computer.Memory.ReadWord(good.Base + good.Symbols.Find("value")!.Value));
            _bench.Send(client, new ClientMessage { T = "reset" });
            _bench.StatusAfter(client, 100);
            Assert.Equal((Computer.ResetAddress, 0), (_bench.Computer.Cpu.Pc, _bench.Computer.Memory.ReadWord(good.Base)));
        }

        Load(_bench, "_start: MOV A, 5\nbad: DIV A, 0", from, boot);
        _bench.Send(client, new ClientMessage { T = "run" });
        Assert.StartsWith("A division by zero at bad", StopOf(client));

        Load(_bench, "_start: HLT");
        Assert.Equal(rom, _bench.Computer.Memory.Rom);
        Assert.Null(_bench.Computer.Disk.Store);
        Load(_bench, "_start: HLT", from, boot);
        Leave(_bench);
        Assert.Equal(rom, _bench.Computer.Memory.Rom);
        Assert.Same(disk, _bench.Computer.Disk.Store);
    }

    /// <summary>The BIOS tries the whole memory, which takes the machine some seconds.</summary>
    private string StopOf(ClientSession client)
    {
        for (int i = 0; i < 100; i++)
        {
            JsonElement status = _bench.StatusAfter(client, 200);
            if (!status.GetProperty("running").GetBoolean())
            {
                return status.GetProperty("stop").GetProperty("text").GetString()!;
            }
        }
        return "It still runs.";
    }

    private static BareProgram Load(HostBench bench, string assembly, BareStart from = BareStart.Memory, Toolchain.Asm.AssemblyOutput? boot = null)
    {
        BareProgram program = BareReader.FromAssembly("TEST.ASM", assembly);
        bench.Sources.Give(@"BARE\TEST.ASM", "TEST.ASM", assembly);
        Wait(bench, () => bench.Host.LoadBare(program, @"BARE\TEST.ASM", BareMedia.Of(program, from, () => boot!)));
        return program;
    }

    private static void Leave(HostBench bench)
    {
        Wait(bench, () =>
        {
            bench.Host.LeaveBare();
            return true;
        });
    }

    private static void Wait<T>(HostBench bench, Func<T> work)
    {
        Task<T> asked = bench.Host.Ask(work);
        bench.Host.Tick();
        Assert.True(asked.IsCompletedSuccessfully, asked.Exception?.ToString());
    }
}
