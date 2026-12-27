using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;
using Xunit.Abstractions;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The video controller made of gates against VideoBeam, dot for dot.</summary>
public sealed class VideoChipTests
{
    private const int FrameCycles = VideoBeam.CyclesPerFrame;

    private readonly ITestOutputHelper _output;

    public VideoChipTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>The counters have a period of 32 pictures. Following them step by step takes no circuit for the model, but the model has to fit the circuit.</summary>
    [Fact]
    public void The_counters_follow_the_cycle_count_through_a_whole_picture()
    {
        CircuitSimulator chip = new CircuitSimulator(Design.Elaborate(VideoCounters.Module.Value));
        chip.PowerOn();
        chip.Set("RST", 1);
        chip.Step();
        chip.Set("RST", -1);
        chip.Settle();
        int Read(string module, string port)
        {
            return chip.Read(chip.Design.Find(module).PortNets(port));
        }
        // Over the end of the first picture, where all counters begin again.
        for (long cycle = VideoCounters.Lead; cycle < FrameCycles + 2000; cycle++)
        {
            BeamPlace seen = new BeamPlace(Read("text", "DOT"), Read("text", "REST"), Read("fine", "DOT"), Read("fine", "REST"), Read("block", "DOT"), Read("block", "REST"),
                Read("lines", "LINE"), Read("lines", "FRACTION"), Read("lines", "GLYPH_ROW"), Read("lines", "CELL_ROW"), Read("new_line", "Q") > 0, Read("sync", "WAS_BELOW") > 0,
                Read("blink", "COUNT"), Read("blink", "ON") > 0);
            BeamPlace wanted = BeamPlace.At(cycle);
            // The flip-flop learns it with the clock edge that follows; it only counts in the pause.
            wanted = chip.Get("SYNC") == 0 || wanted.Line > 121 ? wanted with { WasBelow = seen.WasBelow } : wanted;
            Assert.True(wanted == seen, $"cycle {cycle}:\n{wanted}\n{seen}");
            chip.Step();
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Whole_lines_are_the_same_dot_for_dot(int mode)
    {
        // The first and the last lines, the end of the picture, one line in the middle, and pictures with the cursor lit and hidden.
        int[] starts = [0, 28, 243, 484, 523];
        long[] pictures = [0, 15, 16, 31];
        int dots = 0;
        Parallel.ForEach(starts.SelectMany((int line) => pictures.Select((long picture) => (line, picture))), new ParallelOptions { MaxDegreeOfParallelism = 4 }, ((int Line, long Picture) at) =>
        {
            Random random = new Random((100 * at.Line) + (int)at.Picture + mode);
            VideoBench bench = new VideoBench(random, mode, at.Line);
            bench.Start((at.Picture * FrameCycles) + ((long)at.Line * 3969 / 25) - 40);
            Interlocked.Add(ref dots, bench.CompareLines(560));
        });
        _output.WriteLine($"{dots} dots");
        Assert.True(dots > 10_000, $"Only {dots} dots.");
    }

    /// <summary>The computer object fills the registers behind the memory by calculation. It must be what the chip would have fetched.</summary>
    [Fact]
    public void It_can_be_loaded_in_any_cycle()
    {
        Random random = new Random(3);
        for (int mode = 0; mode <= 2; mode++)
        {
            VideoBench walks = new VideoBench(random, mode, 100);
            VideoBench jumps = new VideoBench(walks.Computer);
            long start = (17 * FrameCycles) + (100 * 3969 / 25) - 30;
            walks.Start(start);
            for (int i = 0; i < 400; i++)
            {
                jumps.Start(start + i);
                walks.CompareDots($"walk, mode {mode}, {i}");
                jumps.CompareDots($"jump, mode {mode}, {i}");
                for (int n = 0; n < 3; n++)
                {
                    jumps.Step();
                    jumps.CompareDots($"{n} after the jump, mode {mode}, {i}");
                }
                walks.Step();
            }
        }
    }

    [Fact]
    public void The_switches_in_the_circuit_do_the_same_as_the_gates()
    {
        for (int mode = 0; mode <= 2; mode++)
        {
            VideoBench bench = new VideoBench(new Random(mode), mode, 30, transistors: true);
            bench.Start((30 * 3969 / 25) - 20);
            Assert.True(bench.CompareLines(170) > 200);
        }
    }

    [Fact]
    public void Half_of_a_sum_is_rounded_down()
    {
        CircuitSimulator chip = new CircuitSimulator(Design.Elaborate(VideoDots.HalfwayModule.Value));
        for (int one = -13; one <= 13; one++)
        {
            for (int other = -13; other <= 13; other++)
            {
                chip.Set("A", (729 * one) + (27 * other) + one);
                chip.Set("B", (729 * other) + (27 * one) - other);
                chip.Settle();
                int half = (one + other) >> 1;
                Assert.Equal((729 * half) + (27 * half) + ((one - other) >> 1), chip.Get("MIDDLE"));
            }
        }
    }

    /// <summary>Registers and memory are read and written as with the part of the usual board.</summary>
    [Fact]
    public void Ports_and_memory_do_the_same_as_the_part()
    {
        Random random = new Random(11);
        VideoBench bench = new VideoBench(random, 0, 0);
        Computer model = new Computer(new ComputerOptions { Time = new FixedTime() });
        Snapshot.Copy(bench.Computer, model);
        bench.Start(0);
        int[] words = [0, 1, 2, -1, 3, -2, 5, 1 + 243, 2 - 6561, 13, -13, 40];
        for (int i = 0; i < 4000; i++)
        {
            int register = random.Next(-4, 5);
            int value = random.Next(3) == 0 ? random.Next(-T3.WordMax, T3.WordMax) : words[random.Next(words.Length)];
            if (random.Next(2) == 0)
            {
                bench.WritePort(register, value);
                model.Video.Write(register, value);
            }
            else
            {
                Assert.Equal(model.Video.Read(register), bench.ReadPort(register));
            }
            int row = random.Next(-29_524, 29_525);
            int bank = random.Next(3);
            if (random.Next(2) == 0)
            {
                int tryte = random.Next(-T3.TryteMax, T3.TryteMax + 1);
                bench.WriteMemory(row, bank, tryte);
                model.Memory.WriteTryte(MemorySystem.VramCentre + (3 * row) + bank - 1, tryte);
            }
            Assert.Equal(model.Memory.ReadTryte(MemorySystem.VramCentre + (3 * row) + bank - 1), bench.ReadMemory(row, bank));
        }
        for (int register = -3; register <= 4; register++)
        {
            Assert.Equal(model.Video.Read(register), bench.ReadPort(register));
            Assert.Equal(model.Video.Read(register), bench.Computer.Video.Read(register));
        }
        Assert.Equal(model.Memory.Vram, bench.Computer.Memory.Vram);
    }

    /// <summary>Only the arrays and the count of real time are parts.</summary>
    [Fact]
    public void Everything_but_the_arrays_is_made_of_gates()
    {
        Queue<ModuleDef> pending = new Queue<ModuleDef>([VideoChip.Module.Value, MemoryGates.Ram.Value, MemoryGates.UpperRam.Value, MemoryGates.Rom.Value]);
        HashSet<string> seen = new HashSet<string>();
        SortedSet<string> macros = new SortedSet<string>(StringComparer.Ordinal);
        while (pending.TryDequeue(out ModuleDef? module))
        {
            if (module.VectorOf is not null || !seen.Add(module.Name))
            {
                continue;
            }
            Assert.True(module.Instances.Count <= 40, $"{module.Name} has {module.Instances.Count} parts.");
            Assert.True(module.Doc.Length > 100, $"{module.Name} explains too little.");
            macros.UnionWith(module.Instances.Select((InstanceDef i) => i.Cell).OfType<MacroDef>().Select((MacroDef m) => m.Name));
            foreach (ModuleDef part in module.Instances.Select((InstanceDef i) => i.Cell).OfType<ModuleDef>())
            {
                pending.Enqueue(part);
            }
        }
        Assert.Equal(["CharacterRom", "MEMCELL", "PaletteMemory", "PictureCount", "RamArray", "RomArray", "UpperRamArray", "VideoArray"], macros);
        Design design = Design.Elaborate(VideoChip.Module.Value);
        _output.WriteLine($"{design.GateCount} gates, {design.FlopCount} flip-flops, {TransistorTotals.Under(design.Root).Devices} transistors");
        TimingReport timing = TimingAnalysis.Run(design);
        _output.WriteLine($"{timing.MinimumPeriodNs:F1} ns");
    }
}

/// <summary>U8 by itself, with a hand on every pin, and a computer object that holds memory, palette and the time.</summary>
internal sealed class VideoBench
{
    private static readonly Lazy<Design> Circuit = new(CreateCircuit);

    private readonly ICircuitSimulator _chip;
    private readonly VideoTransfer _transfer;

    /// <summary>A picture out of random numbers. The cursor is in the row of characters that the line crosses.</summary>
    public VideoBench(Random random, int mode, int line, bool transistors = false)
        : this(CreateComputer(random, mode, line), transistors)
    {
    }

    public VideoBench(Computer computer, bool transistors = false)
    {
        Computer = computer;
        PictureCountBehavior? frames = null;
        IMacroBehavior Macro(InstanceNode node)
        {
            IMacroBehavior behavior = Board.CreateMacro(node, computer);
            frames = behavior as PictureCountBehavior ?? frames;
            return behavior;
        }
        _chip = transistors ? new TransistorSimulator(Circuit.Value, Macro) : new CircuitSimulator(Circuit.Value, Macro);
        _transfer = new VideoTransfer(_chip, computer, frames, "video");
        foreach (string pin in new[] { "REG", "RW", "SLOT", "VALUE", "ROW", "BANK_D" })
        {
            _chip.Set(pin, 0);
        }
        foreach (string pin in new[] { "READY", "SELECT", "DRIVE", "READ", "WRITE", "RST" })
        {
            _chip.Set(pin, -1);
        }
        _chip.Set("BANK_SELECT", -13);
    }

    public Computer Computer { get; }

    /// <summary>Puts the beam to the start of this cycle.</summary>
    public void Start(long cycle)
    {
        Computer.Cpu.Cycles = Math.Max(0, cycle);
        _transfer.Load();
        _chip.Settle();
    }

    public void Step()
    {
        _transfer.NoteWrite();
        _chip.Step();
        _transfer.PassOn();
        Computer.Cpu.Cycles++;
    }

    /// <summary>Runs on and compares every dot. Returns how many dots of the picture were drawn.</summary>
    public int CompareLines(int cycles)
    {
        int dots = 0;
        for (int i = 0; i < cycles; i++)
        {
            dots += CompareDots($"mode {Computer.Video.Mode}, step {i}");
            Step();
        }
        return dots;
    }

    /// <summary>All dots of the present cycle, one after the other, as a dot clock would show them.</summary>
    public int CompareDots(string when)
    {
        long cycle = Computer.Cpu.Cycles;
        VideoDevice video = Computer.Video;
        BeamPlace place = BeamPlace.At(cycle);
        int count = VideoBeam.DotsPerLine(video.Mode);
        int First(BeamPlace p)
        {
            return video.Mode switch { 0 => p.Text + 355, 1 => p.Block + 121, _ => p.Fine + 364 };
        }
        int x = First(place);
        int inCycle = First(BeamPlace.At(cycle + 1)) - x;
        int seen = 0;
        for (int slot = 0; slot < (video.Mode == 1 ? 2 : 6); slot++)
        {
            _chip.Set("SLOT", slot);
            _chip.Settle();
            int line = place.Line + 364;
            bool isInside = x + slot >= 0 && x + slot < count && line < VideoBeam.PictureLines;
            int wanted = isInside ? VideoBeam.Dot(video, Computer.Memory, line, x + slot, place.BlinkOn) : -T3.TryteMax;
            int colour = (729 * _chip.Get("RED")) + (27 * _chip.Get("GREEN")) + _chip.Get("BLUE");
            Assert.True(wanted == colour, $"{when}: cycle {cycle}, line {line}, dot {x + slot}: {wanted} wanted, {colour} on the wires");
            if (slot == 0)
            {
                BeamMoment beam = VideoBeam.At(video, Computer.Memory, cycle);
                Assert.True((beam.Colour, beam.Sync) == (colour, _chip.Get("SYNC")), $"{when}: cycle {cycle}: {beam}, on the wires {colour} and {_chip.Get("SYNC")}");
            }
            seen += isInside && slot < inCycle ? 1 : 0;
        }
        _chip.Set("SLOT", 0);
        _chip.Settle();
        return seen;
    }

    public void WritePort(int register, int value)
    {
        Port(register, -1, value);
        Step();
        Port(0, 0, 0);
    }

    public int ReadPort(int register)
    {
        Port(register, 1, 0);
        int answer = _chip.Get("BUS");
        Step();
        Port(0, 0, 0);
        return answer;
    }

    public void WriteMemory(int row, int bank, int tryte)
    {
        Memory(row, bank, "WRITE", tryte);
        Step();
        _chip.Set("WRITE", -1);
    }

    public int ReadMemory(int row, int bank)
    {
        Memory(row, bank, "READ", 0);
        int answer = _chip.Get("Q" + bank);
        _chip.Set("READ", -1);
        return answer;
    }

    private void Memory(int row, int bank, string order, int tryte)
    {
        _chip.Set("ROW", row);
        _chip.Set("BANK_SELECT", -13 + (2 * T3.Pow3(bank)));
        _chip.Set("BANK_D", tryte);
        _chip.Set(order, 1);
        _chip.Settle();
    }

    private void Port(int register, int direction, int value)
    {
        _chip.Set("REG", register);
        _chip.Set("RW", direction);
        _chip.Set("SELECT", direction == 0 ? -1 : 1);
        _chip.Set("READY", direction == 0 ? -1 : 1);
        _chip.Set("DRIVE", direction < 0 ? 1 : -1);
        _chip.Set("VALUE", value);
        _chip.Settle();
    }

    private static Computer CreateComputer(Random random, int mode, int line)
    {
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime() });
        for (int i = 0; i < computer.Memory.Vram.Length; i++)
        {
            computer.Memory.Vram[i] = (short)random.Next(-T3.TryteMax, T3.TryteMax + 1);
        }
        for (int i = 0; i < 60_000; i += 2)
        {
            // Mostly characters that have a drawing.
            computer.Memory.Vram[MemorySystem.VramMax + i] = (short)random.Next(random.Next(5) == 0 ? -T3.TryteMax : 32, random.Next(5) == 0 ? T3.TryteMax : 0x180);
        }
        computer.Video.Write(0, mode);
        // The fine picture ends just inside the memory when it begins at its lowest address.
        computer.Video.Write(1, mode switch { 0 => random.Next(0, 5000), 1 => random.Next(-5000, 5000), _ => random.Next(-MemorySystem.VramMax, -MemorySystem.VramMax + 5000) });
        int row = Math.Min(line, 485) * 200 / 243 / 16;
        computer.Video.Write(2, (80 * row) + random.Next(0, 80));
        computer.Video.Write(3, random.Next(-1, 2));
        for (int i = -13; i <= 13; i++)
        {
            computer.Video.Write(-1, i);
            computer.Video.Write(-2, random.Next(-T3.TryteMax, T3.TryteMax + 1));
        }
        return computer;
    }

    private static Design CreateCircuit()
    {
        ModuleBuilder b = new ModuleBuilder("VideoBench");
        Sig bus = b.Wire("bus", 18);
        Sig row = b.Input("ROW", 10, NetRole.Address);
        ModuleInstance chip = b.Add(VideoChip.Module.Value, "video",
            ("ROW0", row), ("ROW1", row), ("ROW2", row), ("BANK_SELECT", b.Input("BANK_SELECT", 3, NetRole.Control, true)), ("READ", b.Input("READ", 1, NetRole.Control, true)),
            ("WRITE", b.Input("WRITE", 1, NetRole.Control, true)), ("BANK_D", Sig.Repeat(b.Input("BANK_D", 9), 3)), ("SLOT", b.Input("SLOT", 3)),
            ("REG", b.Input("REG", 2)), ("RW", b.Input("RW")), ("READY", b.Input("READY", 1, NetRole.Control, true)), ("SELECT", b.Input("SELECT", 1, NetRole.Control, true)), ("D", bus));
        b.DriveBus("driver", bus, b.Input("DRIVE", 1, NetRole.Control, true), b.Input("VALUE", 18));
        b.Output("BUS", bus);
        foreach (string port in new[] { "Q0", "Q1", "Q2", "RED", "GREEN", "BLUE", "SYNC" })
        {
            b.Output(port, chip[port]);
        }
        return Design.Elaborate(b.Build());
    }
}
