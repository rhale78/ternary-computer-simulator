using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Debug;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Tests;

/// <summary>The machine loop itself, driven by hand with a clock that only moves when the test says so.</summary>
public sealed class MachineHostTests : IDisposable
{
    private const int Start = 1000;

    private sealed class HandClock : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => 1_000_000;

        /// <summary>Microseconds that pass with every look at the clock. Loops with a time limit need some.</summary>
        public long Drift { get; set; }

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

    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-host-").FullName;
    private readonly HandClock _clock = new HandClock();
    private readonly Computer _computer;
    private readonly MachineHost _host;
    private readonly ClientSession _client;

    public MachineHostTests()
    {
        _computer = new Computer(new ComputerOptions { Time = _clock });
        TransistorSource transistors = new TransistorSource();
        DemoCircuit demo = new DemoCircuit();
        CircuitSet circuits = new CircuitSet(demo, new CellCatalog(demo.Simulator.Design, transistors.CountOf));
        SourceStore sources = new SourceStore(_folder, new SharedFolder(Path.Combine(_folder, "share")), () => null);
        _host = new MachineHost(new HostParts(
            _computer, new FastEngine(_computer), circuits, transistors, sources, new HostText("", ""), _clock, NullLogger.Instance));
        _client = new ClientSession(null, () => { });
        _host.Connect(_client);
    }

    public void Dispose()
    {
        _host.Dispose();
        Directory.Delete(_folder, true);
    }

    private void Send(ClientMessage message)
    {
        _host.Receive(_client, message);
    }

    /// <summary>Puts a program into the ROM and switches the machine on.</summary>
    private void Run(string assembly, double hz)
    {
        AssemblyOutput output = Assembler.Assemble([new SourceText("test.asm", assembly)], new AssemblerOptions { AbsoluteBase = Start });
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        short[] rom = new short[MemorySystem.RomSize];
        Send(new ClientMessage { T = "clock", Hz = hz });
        SymbolFile none = new SymbolFile([], [], []);
        _host.Install(new InstalledSystem(rom, none, none, "", false, null), new Storage.MemoryDisk());
        _host.Post(() =>
        {
            _computer.Memory.WriteBlock(Start, output.Program!.Image);
            _computer.Cpu.Pc = Start;
        });
        _host.Tick();
    }

    private Frame Next()
    {
        for (int i = 0; i < 200; i++)
        {
            _clock.Pass(5);
            _host.Tick();
            if (_client.TakeFrame() is byte[] frame)
            {
                return Frame.Parse(frame);
            }
        }
        throw new TimeoutException("No frame was built.");
    }

    [Theory]
    [InlineData(100)]
    [InlineData(10_000)]
    [InlineData(5_000_000)]
    public void KeepsTheClock(double hz)
    {
        Run("_start:\nloop:\n    ADD A, 1\n    JMP loop\n", hz);
        long before = _computer.Cpu.Cycles;
        for (int i = 0; i < 200; i++)
        {
            _clock.Pass(10);
            _host.Tick();
        }
        Assert.InRange(_computer.Cpu.Cycles - before, (hz * 2 * 0.99) - 30, (hz * 2 * 1.01) + 30);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyThisComputerGivesOrders(bool isViewer)
    {
        Run("_start:\nloop:\n    ADD A, 1\n    JMP loop\n", 1_000_000);
        ClientSession other = new ClientSession(null, () => { }) { IsViewer = isViewer };
        _host.Connect(other);
        _host.Receive(other, new ClientMessage { T = "pause" });
        _host.Receive(other, new ClientMessage { T = "setMemory", Address = 200_000, Values = [42] });
        _host.Receive(other, new ClientMessage { T = "subscribe", Blocks = ["status"], Fps = 60 });
        long before = _computer.Cpu.Cycles;
        for (int i = 0; i < 20; i++)
        {
            _clock.Pass(10);
            _host.Tick();
        }
        Assert.Equal(isViewer, _computer.Cpu.Cycles > before + 100_000);
        Assert.Equal(isViewer ? 0 : 42, _computer.Memory.ReadTryte(200_000));
        // Both see the machine.
        Assert.NotNull(other.TakeFrame());
    }

    [Fact]
    public void NamesOfFilesAndMessagesStayOnThisComputer()
    {
        ClientSession other = new ClientSession(null, () => { }) { IsViewer = true };
        _host.Announce("error", @"Cannot read C:\Users\someone\disk.tfs");
        _host.Connect(other);
        _host.Broadcast(new FilesChangedEvent("filesChanged", @"H:\TAXES.TXT"), WireJson.Default.FilesChangedEvent);
        _host.BroadcastNotice("error", @"C:\Users\someone is full");
        _host.Tick();
        string own = string.Concat(_client.TakeEvents());
        string seen = string.Concat(other.TakeEvents());
        Assert.Contains("TAXES", own);
        Assert.Contains("is full", own);
        Assert.Contains("\"viewer\":true", seen);
        Assert.Contains("breakpoints", seen);
        Assert.DoesNotContain("TAXES", seen);
        Assert.DoesNotContain("someone", seen);
    }

    [Fact]
    public void DoesNotRaceAfterAPause()
    {
        Run("_start:\nloop:\n    ADD A, 1\n    JMP loop\n", 1_000_000);
        long before = _computer.Cpu.Cycles;
        // The real computer slept for ten seconds.
        _clock.Pass(10_000);
        _host.Tick();
        _host.Tick();
        Assert.InRange(_computer.Cpu.Cycles - before, 1, 60_000);
    }

    [Fact]
    public void ASleepingMachineLetsTimePass()
    {
        Run("_start:\n    LD.W X, 0\n    EI\nloop:\n    HLT\n    JMP loop\n".Replace("LD.W X, 0", "MOV X, 0"), 1_000_000);
        long before = _computer.Cpu.Cycles;
        for (int i = 0; i < 100; i++)
        {
            _clock.Pass(10);
            _host.Tick();
        }
        Assert.InRange(_computer.Cpu.Cycles - before, 980_000, 1_020_000);
        Assert.True(_computer.Cpu.Halted);
    }

    [Fact]
    public void SleepingWithInterruptsOffStops()
    {
        Send(new ClientMessage { T = "subscribe", Blocks = ["status"], Fps = 60 });
        Run("_start:\n    DI\n    HLT\n", 1_000_000);
        for (int i = 0; i < 50; i++)
        {
            JsonElement status = JsonDocument.Parse(Next().Find(Block.Status) ?? "{\"running\":true}"u8.ToArray()).RootElement;
            if (!status.GetProperty("running").GetBoolean())
            {
                Assert.Equal("halt", status.GetProperty("stop").GetProperty("kind").GetString());
                return;
            }
        }
        Assert.Fail("The machine did not stop.");
    }

    [Fact]
    public void ScreenBlockHasTheDocumentedLayout()
    {
        Run("_start:\nloop:\n    JMP loop\n", 1000);
        _host.Post(() =>
        {
            _computer.WritePort(47, 81);
            _computer.WritePort(48, 1);
            _computer.WritePort(42, -5);
            _computer.Memory.WriteTryte(MemorySystem.VramCentre, 'T');
            _computer.Memory.WriteTryte(MemorySystem.VramCentre + 1, 14);
            _computer.Memory.WriteTryte(MemorySystem.VramCentre + 3999, -7);
        });
        Send(new ClientMessage { T = "subscribe", Blocks = ["screen"], Fps = 60 });
        byte[] screen = Next().Find(Block.Screen)!;
        short At(int index)
        {
            return BitConverter.ToInt16(screen, 2 * index);
        }
        Assert.Equal(2 * (36 + 4000), screen.Length);
        Assert.Equal((0, 81, 1, -5), (At(0), At(1), At(2), At(3)));
        Assert.Equal(new short[] { 0, 0, 0, 0 }, new[] { At(4), At(5), At(6), At(7) });
        Assert.Equal(_computer.Video.Palette, Enumerable.Range(8, 27).Select(At).ToArray());
        Assert.Equal(('T', 14, -7), ((char)At(36), At(37), At(36 + 3999)));

        _host.Post(() =>
        {
            _computer.WritePort(45, 1);
            _computer.Memory.WriteTryte(MemorySystem.VramCentre + 243, 13);
        });
        screen = Next().Find(Block.Screen)!;
        Assert.Equal(2 * (36 + (243 * 162)), screen.Length);
        Assert.Equal((1, 13), (At(0), At(36 + 243)));
    }

    /// <summary>A fine picture is 210 KB, so after the first one only rows with changes travel.</summary>
    [Fact]
    public void FinePicturesTravelAsChangedRows()
    {
        const int picture = MemorySystem.VramCentre - MemorySystem.VramMax;
        const int whole = 2 * (36 + 104_976);
        Run("_start:\nloop:\n    JMP loop\n", 1000);
        _host.Post(() =>
        {
            _computer.WritePort(45, 2);
            _computer.WritePort(46, -MemorySystem.VramMax);
            _computer.Memory.WriteTryte(picture + 216, 13);
        });
        Send(new ClientMessage { T = "subscribe", Blocks = ["screen"], Fps = 60 });
        byte[] screen = Next().Find(Block.Screen)!;
        short At(int index)
        {
            return BitConverter.ToInt16(screen, 2 * index);
        }
        Assert.Equal(whole, screen.Length);
        Assert.Equal((2, 0, 0, 13), (At(0), At(4), At(5), At(36 + 216)));

        void Change(Action change)
        {
            _host.Post(change);
            screen = Next().Find(Block.Screen)!;
        }
        // Rows 1 and 2 belong together, row 485 is the last one.
        Change(() =>
        {
            _computer.Memory.WriteTryte(picture + 216, 14);
            _computer.Memory.WriteTryte(picture + (3 * 216) - 1, -5);
            _computer.Memory.WriteTryte(picture + 104_975, 9);
        });
        Assert.Equal(2 * (36 + 2 + (2 * 216) + 2 + 216), screen.Length);
        Assert.Equal((2, 1, 2), (At(0), At(4), At(5)));
        Assert.Equal((1, 2, 14, -5), (At(36), At(37), At(38), At(38 + 431)));
        Assert.Equal((485, 1, 9), (At(38 + 432), At(39 + 432), At(40 + 432 + 215)));

        // Only a colour of the palette: no rows at all.
        Change(() => _computer.WritePort(43, 77));
        Assert.Equal(2 * 36, screen.Length);
        Assert.Equal((1, 0, 77), (At(4), At(5), At(8 + 13)));

        // All rows are cheaper as a whole picture.
        Change(() => _computer.Memory.Vram.AsSpan().Fill(3));
        Assert.Equal((whole, 0, 3), (screen.Length, At(4), At(36 + 104_975)));

        // Another mode and back, and a browser that asks anew: nobody has to remember an old picture.
        Change(() => _computer.WritePort(45, 0));
        Assert.Equal((2 * 4036, 0), (screen.Length, At(4)));
        Change(() => _computer.WritePort(45, 2));
        Assert.Equal((whole, 0), (screen.Length, At(4)));
        Send(new ClientMessage { T = "subscribe", Blocks = ["screen"], Fps = 60 });
        screen = Next().Find(Block.Screen)!;
        Assert.Equal((whole, 0), (screen.Length, At(4)));
    }

    /// <summary>A frame for the browser is one moment of the machine: START and the picture it points to belong together.</summary>
    [Fact]
    public void AProgramThatDrawsOutOfSightNeverShowsAHalfDrawnPicture()
    {
        Run("""
            _start:
                MOV  A, 1
                OUT  45, A
                MOV  X, 0
                MOV  D, 19683           ; the picture to draw in; the other one is at -88573
                MOV  A, -88573
                OUT  46, A
            next:
                ADD  X, 19684           ; the next number, in both halves of a word
                MOV  Y, 1594323
                ADD  Y, D
                MOV  B, 19683
            fill:
                ST   [Y]+, X
                SUB  B, 1
                JGT  fill
                OUT  46, D
                MOV  A, -68890
                SUB  A, D
                MOV  D, A
                JMP  next
            """, 5_000_000);
        Send(new ClientMessage { T = "subscribe", Blocks = ["screen"], Fps = 60 });
        HashSet<short> seen = [];
        for (int i = 0; i < 150; i++)
        {
            byte[] screen = Next().Find(Block.Screen)!;
            ReadOnlySpan<short> picture = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(screen)[Block.ScreenHeader..];
            Assert.Equal(243 * 162, picture.Length);
            Assert.False(picture.ContainsAnyExcept(picture[0]), $"Frame {i} begins with {picture[0]}, and other numbers follow.");
            seen.Add(picture[0]);
        }
        Assert.True(seen.Count > 30, $"only {seen.Count} pictures");
    }

    [Fact]
    public void MouseMovesInThePixelsOfTheMode()
    {
        Run("_start:\nloop:\n    JMP loop\n", 1000);
        Send(new ClientMessage { T = "mouse", Px = 600, Py = 400 });
        _clock.Pass(5);
        _host.Tick();
        Assert.Equal((242, 161), (_computer.Mouse.PixelX, _computer.Mouse.PixelY));
        _host.Post(() => _computer.WritePort(45, 2));
        Send(new ClientMessage { T = "mouse", Px = 600, Py = 400 });
        _clock.Pass(5);
        _host.Tick();
        Assert.Equal((600, 400), (_computer.Mouse.PixelX, _computer.Mouse.PixelY));
    }

    /// <summary>A tap sends press and release at once. The mouse port only knows how things are now, so each has to stand there until the machine has seen it.</summary>
    [Theory]
    [InlineData(5_000_000, true)]
    [InlineData(100_000, true)]
    [InlineData(5_000_000, false)]
    public void EveryPressOfAButtonReachesTheMachineHoweverQuickItWas(double hz, bool reads)
    {
        _clock.Drift = 20;
        Run("_start:\nloop:\n    ADD A, 1\n    JMP loop\n", hz);
        _computer.Mouse.Read(4);
        Send(Mouse(10, 0));
        _host.Tick();
        List<(int, int)> seen = [(0, _computer.Mouse.PixelX)];
        for (int i = 0; i < 2; i++)
        {
            Send(Mouse(10, 1));
            Send(Mouse(10, 0));
        }
        Send(Mouse(11, 0));
        Send(Mouse(30, 0, 1));
        Send(Mouse(31, 0, 1));
        for (int i = 0; i < 100 && seen[^1] != (0, 31); i++)
        {
            _host.Tick();
            (int, int) now = (_computer.Mouse.Buttons, _computer.Mouse.PixelX);
            if (seen[^1] != now)
            {
                seen.Add(now);
            }
            if (reads)
            {
                _computer.Mouse.Read(4);
            }
            _clock.Pass(5);
        }
        Assert.Equal([(0, 10), (1, 10), (0, 10), (1, 10), (0, 10), (0, 31)], seen);
        Assert.Equal(2, _computer.Mouse.Read(3));
    }

    [Fact]
    public void ThePressesThatWaitedAreGoneAfterAReset()
    {
        Run("_start:\nloop:\n    JMP loop\n", 1000);
        Send(Mouse(10, 1));
        Send(Mouse(10, 0));
        Send(Mouse(10, 1));
        Send(Mouse(10, 0));
        Send(new ClientMessage { T = "reset" });
        _host.Tick();
        for (int i = 0; i < 100; i++)
        {
            _computer.Mouse.Read(4);
            _clock.Pass(100);
            _host.Tick();
            Assert.Equal(0, _computer.Mouse.Buttons);
        }
    }

    private static ClientMessage Mouse(int x, int buttons, int wheel = 0)
    {
        return new ClientMessage { T = "mouse", Px = x, Buttons = buttons, Wheel = wheel };
    }

    [Fact]
    public void MemoryWindowsFollowTheirAddresses()
    {
        Run("_start:\nloop:\n    JMP loop\n", 1000);
        Send(new ClientMessage { T = "setMemory", Address = 5000, Values = [1, -2, 9841] });
        Send(new ClientMessage { T = "memory", Windows = [new MemoryWindow(4, 4999, 5), new MemoryWindow(5, Start, 1)] });
        Frame frame = Next();
        byte[] window = frame.Find(Block.Memory, 4)!;
        Assert.Equal(new short[] { 0, 1, -2, 9841, 0 }, Enumerable.Range(0, 5).Select((int i) => BitConverter.ToInt16(window, 2 * i)).ToArray());
        Assert.Equal(2, frame.Find(Block.Memory, 5)!.Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5_000_000)]
    public void TypedTextReachesASleepingCircuit(double hz)
    {
        _clock.Drift = 20;
        CpuOptions cpu = new CpuOptions(false);
        FastEngine fast = new FastEngine(_computer);
        TransistorSource transistors = new TransistorSource();
        CircuitSet board = new CircuitSet(new GateCircuit(_computer, cpu, fast.Breakpoints), new CellCatalog(Board.Elaborate(cpu), transistors.CountOf));
        using MachineHost host = new MachineHost(new HostParts(
            _computer, fast, board, transistors, new SourceStore(_folder, new SharedFolder(Path.Combine(_folder, "share")), () => null),
            new HostText("", ""), _clock, NullLogger.Instance));
        ClientSession client = new ClientSession(null, () => { });
        host.Connect(client);
        // All interrupts are masked and there is no timer, so nothing but the host can put a key into the queue.
        AssemblyOutput output = Assembler.Assemble([new SourceText("test.asm", "_start:\n    EI\nloop:\n    HLT\n    JMP loop\n")], new AssemblerOptions { AbsoluteBase = Start });
        SymbolFile none = new SymbolFile([], [], []);
        host.Receive(client, new ClientMessage { T = "clock", Hz = hz });
        host.Receive(client, new ClientMessage { T = "engine", Mode = "gates" });
        host.Install(new InstalledSystem(new short[MemorySystem.RomSize], none, none, "", false, null), new Storage.MemoryDisk());
        host.Post(() =>
        {
            _computer.Memory.WriteBlock(Start, output.Program!.Image);
            _computer.Cpu.Pc = Start;
        });
        void Pass(int times)
        {
            for (int i = 0; i < times; i++)
            {
                _clock.Pass(5);
                host.Tick();
            }
        }
        Pass(20);
        Assert.Equal(0, _computer.Keyboard.Count);
        host.Receive(client, new ClientMessage { T = "text", Text = "R" });
        Pass(20);
        Assert.NotEqual(0, _computer.Keyboard.Count);
    }

    [Fact]
    public void AProblemInTheMachineStopsItAndLeavesTheServerAlive()
    {
        _computer.System.DebugText += (string _) => throw new InvalidOperationException("broken on purpose");
        Send(new ClientMessage { T = "subscribe", Blocks = ["status"], Fps = 60 });
        Run("_start:\n    MOV A, 65\n    OUT (99), A\nloop:\n    JMP loop\n", 1_000_000);
        string last = "";
        for (int i = 0; i < 20; i++)
        {
            byte[]? status = Next().Find(Block.Status);
            last = status is null ? last : System.Text.Encoding.UTF8.GetString(status);
            if (status is not null && System.Text.Encoding.UTF8.GetString(status).Contains("broken on purpose"))
            {
                Send(new ClientMessage { T = "step", Unit = "instruction" });
                Assert.NotNull(Next().Find(Block.Status));
                return;
            }
        }
        Assert.Fail("The problem was not reported: " + last);
    }
}
