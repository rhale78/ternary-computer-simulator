using System.Globalization;
using System.Text;
using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Storage;
using TernarySim.SystemImage.Bare;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Cli;

/// <summary>"tern run --bare": one program on a machine without an operating system.</summary>
internal static class BareCommand
{
    public const string Usage =
        """
        tern run --bare file [--address n] [--start n] [--trace] [--engine fast|gates|transistors] [--every-gate]
                        [--small-cache] [--large-guard] [--seconds n]

          Runs machine code without TernDOS: memory is empty apart from the program, no interrupts, SP below the program.
          file       assembly, numbers (trytes, with "address:" where a new place begins) or an .exe
          --address  where the program goes, default 1000 or what a leading .org says
          --start    label or address of the first instruction, default _start or the first address
          --trace    print each instruction and what it changed
          --engine   default fast; the other two compute every gate or every transistor
          --every-gate  with one of these two: video and the chips around the memory cells are made of gates too
          --small-cache caches of 729 trytes each, for the RAM only, instead of 2,187
          --large-guard the page guard with 81 entries instead of 27
          --seconds  give up after this much time on the machine's 5 MHz clock, default 20, on the circuits 0.02
          HLT with interrupts held off ends the program. Then the registers are printed, and the screen if anything is on it.
        """;

    private const double CyclesPerSecond = 5_000_000;
    private const long Slice = 100_000;
    private static readonly string[] Registers = ["A", "B", "C", "D", "E", "X", "Y", "FP", "SP"];
    private static readonly Reg[] Fields = [Reg.A, Reg.B, Reg.C, Reg.D, Reg.E, Reg.X, Reg.Y, Reg.FP, Reg.SP];

    public static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter errors)
    {
        CommandArguments parsed = CommandArguments.Parse(arguments, ["--bare", "--trace", "--every-gate", "--small-cache", "--large-guard"], ["--address", "--start", "--engine", "--seconds"]).Expect(1, 1);
        string engineName = parsed.Value("--engine") ?? "fast";
        if (engineName is not ("fast" or "gates" or "transistors"))
        {
            throw new UsageException($"--engine takes fast, gates or transistors, not '{engineName}'.");
        }
        if (parsed.Has("--every-gate") && engineName == "fast")
        {
            throw new UsageException("--every-gate needs --engine gates or --engine transistors. The fast engine computes no gates.");
        }
        double seconds = engineName == "fast" ? 20 : 0.02;
        if (parsed.Value("--seconds") is string text
            && (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) || seconds is not (> 0 and < 1e9)))
        {
            throw new UsageException($"--seconds needs a positive number, not '{text}'.");
        }
        int? address = null;
        if (parsed.Value("--address") is string place)
        {
            address = T3.TryParse(place, out int number) ? number : throw new UsageException($"--address needs a number, not '{place}'.");
        }
        BareProgram program;
        try
        {
            program = Read(parsed.At(0)!, address, parsed.Value("--start"));
        }
        catch (BareProgramException e)
        {
            return Refuse(e, errors);
        }

        Computer computer = new Computer(new ComputerOptions { LargeCache = !parsed.Has("--small-cache"), LargeGuard = parsed.Has("--large-guard") });
        BareMachine.Load(computer, program);
        GateEngine? circuit = engineName == "fast"
            ? null : new GateEngine(computer, new CpuOptions(LargeCache: computer.LargeCache, EveryGate: parsed.Has("--every-gate"), LargeGuard: computer.LargeGuard), engineName == "gates" ? CircuitLevel.Gates : CircuitLevel.Transistors);
        FastEngine fast = new FastEngine(computer);
        for (int vector = 1; vector <= BareMachine.TrapVectors; vector++)
        {
            fast.Breakpoints.AddCode(-9 * vector);
        }
        CpuState now = new CpuState();
        void Look()
        {
            if (circuit is null)
            {
                computer.Cpu.CopyTo(now);
            }
            else
            {
                circuit.ObserveOldest(now);
            }
        }

        string NameOf(int at)
        {
            return program.Symbols.SymbolAt(at - program.Base) is (string name, int offset) && at >= program.Base && at < program.Base + program.Size
                ? at - program.Base == offset ? name : $"{name}+{at - program.Base - offset}"
                : at.ToString(CultureInfo.InvariantCulture);
        }

        long limit = (long)(seconds * CyclesPerSecond);
        bool isTraced = parsed.Has("--trace");
        string? end = null;
        bool good = false;
        Look();
        while (end is null)
        {
            CpuState before = new CpuState();
            now.CopyTo(before);
            StopReason reason;
            if (isTraced || circuit is not null)
            {
                reason = circuit is null ? fast.Step() : circuit.StepInstruction();
            }
            else
            {
                reason = fast.Run(Math.Min(Slice, limit - computer.Cpu.Cycles));
            }
            Look();
            if (isTraced && now.Instructions != before.Instructions)
            {
                Print(output, computer, before, now, NameOf);
            }
            if (now.Ivec == 0 && BareMachine.IsTrapVector(now.Pc) && now.Mode < 0 && computer.Memory.ReadTryte(now.Pc) == 0)
            {
                end = BareMachine.ExplainTrap(now.Cause, NameOf(now.Epc));
            }
            else if (now.Halted && now.I <= 0)
            {
                good = true;
                end = $"The program has ended after {now.Instructions:N0} instructions and {computer.Cpu.Cycles:N0} cycles.";
            }
            else if (reason is StopReason.PowerOff or StopReason.Reset)
            {
                good = true;
                end = $"The program has switched the machine {(reason == StopReason.PowerOff ? "off" : "on again")} after {now.Instructions:N0} instructions.";
            }
            else if (computer.Cpu.Cycles >= limit || (reason == StopReason.Halted && computer.CyclesUntilNextEvent == long.MaxValue))
            {
                end = now.Halted && computer.CyclesUntilNextEvent == long.MaxValue
                    ? "The processor sleeps, and nothing will wake it."
                    : string.Create(CultureInfo.InvariantCulture, $"The program still runs after {seconds} seconds of machine time. --seconds gives it more.");
            }
            else if (reason == StopReason.Halted)
            {
                fast.Run(Math.Max(1, Math.Min(limit - computer.Cpu.Cycles, computer.CyclesUntilNextEvent)));
                Look();
            }
        }
        output.WriteLine(end);
        output.WriteLine();
        PrintRegisters(output, now, computer);
        return good ? 0 : 1;
    }

    /// <exception cref="BareProgramException">It has mistakes or does not fit.</exception>
    internal static BareProgram Read(string path, int? address, string? start)
    {
        string name = Path.GetFileName(path);
        if (Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            short[] trytes = TryteFile.Read(path);
            return BareReader.FromExecutable(name, ExecutableFile.Parse(trytes), SourceFolders.SymbolsOf(path, trytes), address, start);
        }
        string text = File.ReadAllText(path);
        return BareReader.LooksLikeNumbers(text) ? BareReader.FromNumbers(name, text, address, start) : BareReader.FromAssembly(name, text, address, start);
    }

    internal static int Refuse(BareProgramException problem, TextWriter errors)
    {
        foreach (Diagnostic message in problem.Messages)
        {
            errors.WriteLine(message.Line > 0 ? message.ToString() : "tern: " + message.Message);
        }
        return 1;
    }

    private static void Print(TextWriter output, Computer computer, CpuState before, CpuState now, Func<int, string> nameOf)
    {
        MemorySystem memory = computer.Memory;
        Instruction instruction = Instruction.Decode(
            (short)memory.ReadTryte(before.Pc), (short)memory.ReadTryte(before.Pc + 1), (short)memory.ReadTryte(before.Pc + 2));
        List<string> changes = [];
        for (int i = 0; i < Registers.Length; i++)
        {
            int field = (int)Fields[i] + 4;
            if (before.Registers[field] != now.Registers[field])
            {
                changes.Add($"{Registers[i]} {before.Registers[field]} to {now.Registers[field]}");
            }
        }
        foreach (Place place in Effects.WritesNow(instruction, before.Registers, before.S, before.C).Where((Place p) => p.Kind is PlaceKind.Memory or PlaceKind.Port))
        {
            // Read from the register and not from memory, because the circuits may have written the next value already.
            int sent = instruction.Op == Op.Call ? T3.Wrap18((long)before.Pc + instruction.Length) : before.Registers[instruction.Rd + 4];
            int at = place.AddressWith(before.Registers);
            changes.Add(place.Kind == PlaceKind.Port ? $"port {at} = {sent}" : $"[{at}] = {(place.IsTryte ? T3.Lo(sent) : sent)}");
        }
        if (before.S != now.S)
        {
            changes.Add($"S {Sign(before.S)} to {Sign(now.S)}");
        }
        if (before.C != now.C)
        {
            changes.Add($"C {Sign(before.C)} to {Sign(now.C)}");
        }
        string text = Disassembler.Format(instruction, before.Pc, (int at) => nameOf(at) is string name && !char.IsAsciiDigit(name[0]) && name[0] != '-' ? name : null);
        output.WriteLine($"{before.Pc,8}  {nameOf(before.Pc),-13} {text,-24} {string.Join(", ", changes)}".TrimEnd());
    }

    private static void PrintRegisters(TextWriter output, CpuState cpu, Computer computer)
    {
        for (int i = 0; i < Registers.Length; i++)
        {
            PrintValue(output, Registers[i], cpu.Registers[(int)Fields[i] + 4]);
        }
        PrintValue(output, "PC", cpu.Pc);
        output.WriteLine($"S {Sign(cpu.S)}  C {Sign(cpu.C)}");
        string screen = ReadScreen(computer);
        if (screen.Length > 0)
        {
            output.WriteLine();
            output.WriteLine("Screen:");
            output.WriteLine(screen);
        }
    }

    private static void PrintValue(TextWriter output, string name, int value)
    {
        string trits = T3.ToTernary(value, 18).Replace('T', '-').Replace('1', '+');
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture, $"{name,-4}{value,15:N0}  {string.Join(' ', trits.Chunk(3).Select((char[] c) => new string(c)))}  {T3.ToBase27(value, 6)}"));
    }

    private static string ReadScreen(Computer computer)
    {
        if (computer.Video.Mode != 0)
        {
            return "(graphics)";
        }
        StringBuilder text = new StringBuilder();
        for (int row = 0; row < VideoDevice.Rows; row++)
        {
            StringBuilder line = new StringBuilder();
            for (int column = 0; column < VideoDevice.Columns; column++)
            {
                int character = computer.Memory.ReadTryte(MemorySystem.VramCentre + computer.Video.Start + (2 * ((row * VideoDevice.Columns) + column)));
                line.Append(character >= 32 ? (char)character : ' ');
            }
            text.AppendLine(line.ToString().TrimEnd());
        }
        return text.ToString().Trim('\r', '\n');
    }

    private static string Sign(int trit)
    {
        return trit < 0 ? "-" : trit > 0 ? "+" : "0";
    }
}
