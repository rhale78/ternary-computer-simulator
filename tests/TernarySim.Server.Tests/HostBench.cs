using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Debug;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.SystemImage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Tests;

/// <summary>A machine host without a thread, a network or real time: the test turns the clock and calls Tick.</summary>
internal sealed class HostBench : IDisposable
{
    public const int Start = 1000;

    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-bench-").FullName;

    /// <param name="withBoard">True: the real circuit. False: only the fast engine.</param>
    /// <param name="closeFiles">Called when open files of the shared folder must be closed.</param>
    /// <param name="disk">Where symbols and sources of programs on drive C are read. Null: there is no such drive.</param>
    /// <param name="log">Where the host reports problems. Null: nowhere.</param>
    /// <param name="wall">What the clock on the wall shows at the start. Null: any time.</param>
    /// <param name="keptClock">What the battery of U23 has kept.</param>
    /// <param name="keepClock">Called with what it is to keep.</param>
    public HostBench(bool withBoard = false, Action? closeFiles = null, Func<Core.ISectorStore?>? disk = null, ILogger? log = null,
        DateTime? wall = null, KeptClock? keptClock = null, Action<KeptClock>? keepClock = null)
    {
        if (wall is DateTime start)
        {
            Clock.Wall = new DateTimeOffset(start, TimeSpan.Zero);
        }
        Computer = new Computer(new ComputerOptions { Time = Clock });
        FastEngine fast = new FastEngine(Computer);
        TransistorSource transistors = new TransistorSource();
        DemoCircuit demo = new DemoCircuit();
        CircuitSet Prepare(CpuOptions cpu)
        {
            Circuit = new GateCircuit(Computer, cpu, fast.Breakpoints);
            return new CircuitSet(Circuit, new CellCatalog(Board.Elaborate(cpu), transistors.CountOf));
        }
        CircuitSet circuits = withBoard ? Prepare(new CpuOptions()) : new CircuitSet(demo, new CellCatalog(demo.Simulator.Design, transistors.CountOf));
        Sources = new SourceStore(_folder, new SharedFolder(Path.Combine(_folder, "share")), disk ?? (() => null));
        Host = new MachineHost(new HostParts(Computer, fast, circuits, transistors, Sources, new HostText("", ""), Clock, log ?? NullLogger.Instance)
        {
            PrepareCircuits = withBoard ? (CpuOptions cpu) => () => Prepare(cpu) : null,
            CloseFiles = closeFiles,
            Clock = keptClock,
            KeepClock = keepClock,
        });
    }

    public HandClock Clock { get; } = new HandClock();

    public Computer Computer { get; }

    public SourceStore Sources { get; }

    public MachineHost Host { get; }

    /// <summary>The circuit that was prepared last, for a look at its wires.</summary>
    public GateCircuit? Circuit { get; private set; }

    public ClientSession Connect(params string[] blocks)
    {
        return Connect(30, blocks);
    }

    public ClientSession Connect(double fps, string[] blocks)
    {
        ClientSession client = new ClientSession(null, () => { });
        Host.Connect(client);
        Send(client, new ClientMessage { T = "subscribe", Blocks = blocks, Fps = fps });
        return client;
    }

    public void Send(ClientSession client, ClientMessage message)
    {
        Host.Receive(client, message);
    }

    /// <summary>Puts a program into the RAM and switches the machine on.</summary>
    public void Run(string assembly)
    {
        short[] image = Assemble(assembly);
        SymbolFile none = new SymbolFile([], [], []);
        Host.Install(new InstalledSystem(new short[MemorySystem.RomSize], none, none, "", false, null), new Storage.MemoryDisk());
        Host.Post(() =>
        {
            Computer.Memory.WriteBlock(Start, image);
            Computer.Cpu.Pc = Start;
        });
        Host.Tick();
    }

    public static short[] Assemble(string assembly)
    {
        AssemblyOutput output = Assembler.Assemble([new SourceText("test.asm", assembly)], new AssemblerOptions { AbsoluteBase = Start });
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        return output.Program!.Image;
    }

    /// <summary>Lets time pass in portions of some milliseconds.</summary>
    public void Pass(double milliseconds, double portion = 5)
    {
        double end = Clock.Milliseconds + milliseconds;
        while (Clock.Milliseconds < end)
        {
            Clock.Pass(portion);
            Host.Tick();
        }
    }

    public static JsonElement? Json(Frame? frame, byte type)
    {
        byte[]? payload = frame?.Find(type);
        return payload is null ? null : JsonDocument.Parse(payload).RootElement;
    }

    /// <summary>Lets time pass and returns the last status that arrived.</summary>
    public JsonElement StatusAfter(ClientSession client, double milliseconds)
    {
        JsonElement? last = null;
        double end = Clock.Milliseconds + milliseconds;
        while (Clock.Milliseconds < end)
        {
            Clock.Pass(5);
            Host.Tick();
            if (client.TakeFrame() is byte[] frame && Json(Frame.Parse(frame), Block.Status) is JsonElement status)
            {
                last = status;
            }
        }
        return last ?? throw new TimeoutException("No status arrived.");
    }

    public void Dispose()
    {
        Host.Dispose();
        Directory.Delete(_folder, true);
    }

    internal sealed class HandClock : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => 1_000_000;

        /// <summary>Microseconds that pass with every look at the clock. Loops with a time limit need some.</summary>
        public long Drift { get; set; }

        public double Milliseconds => _now / 1000.0;

        /// <summary>Date and time when <see cref="Milliseconds"/> was 0. Never the real time: a second that begins changes the registers of U23.</summary>
        public DateTimeOffset Wall { get; set; } = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            return Wall.AddTicks(_now * 10);
        }

        public override long GetTimestamp()
        {
            _now += Drift;
            return _now;
        }

        public void Pass(double milliseconds)
        {
            _now += (long)(milliseconds * 1000);
        }
    }
}
