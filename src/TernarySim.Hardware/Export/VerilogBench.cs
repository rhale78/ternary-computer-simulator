using System.Globalization;
using System.Text;
using TernarySim.Circuits;
using TernarySim.Circuits.Export;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;

namespace TernarySim.Hardware.Export;

/// <summary>
/// The processor with just enough around it to run a program in a Verilog simulator: the memory controller of the board, RAM and
/// ROM. The devices, the clock chip and the reset button stay behind. <see cref="Reference"/> runs the same program on the real board.
/// </summary>
public static class VerilogBench
{
    /// <summary>Where the processor starts after a reset, and so where a program for the test bench is assembled to.</summary>
    public const int ProgramBase = MemorySystem.RomCentre;

    /// <summary>
    /// HLT stops the processor in Execute, while older instructions may still be on their way to memory. After this many more cycles
    /// they have all finished, even with the slowest memory.
    /// </summary>
    private const int CyclesAfterHalt = 40;

    /// <summary>What <see cref="Reference"/> allows a program before it gives up.</summary>
    private const int LongestRun = 2_000_000;

    private static readonly string[] BankNames = ["u4", "u5", "u6"];
    private static readonly string[] UpperNames = ["u20", "u21", "u22"];

    /// <summary>U1, U3 to U7 and U20 to U22 wired as on the board. Inputs CLK, RST, CFG(5), WAITS(2); outputs HALTED, RETIRE.</summary>
    public static ModuleDef Build(CpuOptions options)
    {
        ModuleBuilder b = new ModuleBuilder("T18Computer")
        {
            Title = "T18 with memory",
            Summary = "The processor, the memory controller, RAM and ROM of the TERN-1, without devices.",
            Doc = "The parts have the numbers they have on the board. No device means no interrupts, and ports read as 0. Nor is there video memory.",
        };
        Sig features = b.Input("CFG", 5, NetRole.Control);
        Sig waits = b.Input("WAITS", 2, NetRole.Control);
        Sig data = b.Wire("data_bus", 27);
        Sig ready = b.Wire("ready", 1, NetRole.Control, true);
        Sig never = b.Const(-1, 1);
        ModuleInstance u1 = b.Add(T18.Build(options), "u1",
            ("READY", ready), ("IRQ", never), ("VEC", b.Const(0, 4)), ("HOLD", never), ("STOP", never), ("CFLUSH", never), ("CDROP", never), ("CFG", features), ("D", data));
        Sig fromBanks = b.Wire("from_banks", 27);
        ModuleInstance u3 = b.Add(MemoryController.Module.Value, "u3",
            ("A", u1["A"]), ("RW", u1["RW"]), ("SIZE", u1["SIZE"]), ("SPACE", u1["SPACE"]), ("WAITS", waits), ("FROM_BANKS", fromBanks), ("D", data));
        b.Drive(ready, u3["READY"]);
        Sig Lane(Sig bus, int bank)
        {
            return bus[(9 * bank)..((9 * bank) + 9)];
        }
        for (int bank = 0; bank < 3; bank++)
        {
            b.Add(MacroChips.Ram, BankNames[bank],
                ("ROW", u3["ROW" + bank][0..12]), ("SELECT", u3["RAM"][bank]), ("READ", u3["READ"]), ("WRITE", u3["WRITE"]),
                ("D", Lane(u3["TO_BANKS"], bank)), ("Q", Lane(fromBanks, bank)));
            b.Add(MacroChips.UpperRam, UpperNames[bank],
                ("ROW", u3["ROW" + bank]), ("SELECT", u3["UPPER"][bank]), ("READ", u3["READ"]), ("WRITE", u3["WRITE"]),
                ("D", Lane(u3["TO_BANKS"], bank)), ("Q", Lane(fromBanks, bank)));
        }
        b.Add(MacroChips.Rom, "u7",
            ("ROW0", u3["ROW0"][0..8]), ("ROW1", u3["ROW1"][0..8]), ("ROW2", u3["ROW2"][0..8]), ("SELECT", u3["ROM"]), ("READ", u3["READ"]),
            ("Q0", Lane(fromBanks, 0)), ("Q1", Lane(fromBanks, 1)), ("Q2", Lane(fromBanks, 2)));
        b.Output("HALTED", u1["HALTED"], NetRole.Control, true);
        b.Output("RETIRE", u1["RETIRE"], NetRole.Control, true);
        return b.Build();
    }

    public static VerilogExport ExportComputer(CpuOptions options)
    {
        return VerilogWriter.Write(Build(options), VerilogMemories.BodyOf);
    }

    /// <summary>Verilog for the memory arrays of the processor and its computer, null for every other macro.</summary>
    public static VerilogMacro? BodyOf(MacroDef macro)
    {
        return VerilogMemories.BodyOf(macro);
    }

    /// <param name="cell">The name of a module, such as "Alu" (also with fast adders, where it is "AluFast"), or a path on the board, such as "u1/core/execute/alu".</param>
    /// <param name="options">How the processor is built.</param>
    public static VerilogExport ExportCell(string cell, CpuOptions options)
    {
        Design board = Board.Elaborate(options);
        InstanceNode? found = board.TryFind(cell);
        // With fast adders every module that contains one is called AluFast instead of Alu. The processor can be T18FastSmallGuard.
        string[] names =
        [
            cell, cell + "Large",
            .. from fast in new[] { "", "Fast" } from small in new[] { "", "Small" } from guard in new[] { "", "Guard" } from every in new[] { "", "EveryGate" }
               select cell + fast + small + guard + every,
        ];
        Queue<InstanceNode> pending = new Queue<InstanceNode>([board.Root]);
        while (found is null && pending.TryDequeue(out InstanceNode? node))
        {
            if (names.Contains(node.Cell.Name, StringComparer.OrdinalIgnoreCase))
            {
                found = node;
            }
            foreach (InstanceNode child in node.Children)
            {
                pending.Enqueue(child);
            }
        }
        return found?.Cell is ModuleDef module
            ? VerilogWriter.Write(module, VerilogMemories.BodyOf)
            : throw new ArgumentException(found is null
                ? $"The board has no module and no part called '{cell}'."
                : $"'{cell}' is a single cell. Export the module around it.");
    }

    /// <summary>A ROM with a program at the address where the processor starts.</summary>
    public static short[] Rom(ReadOnlySpan<short> program)
    {
        if (program.Length > MemorySystem.RomMax + 1)
        {
            throw new ArgumentException($"The program has {program.Length} trytes. From the reset address to the end of the ROM there are {MemorySystem.RomMax + 1}.");
        }
        short[] rom = new short[(2 * MemorySystem.RomMax) + 1];
        program.CopyTo(rom.AsSpan(MemorySystem.RomMax));
        return rom;
    }

    /// <summary>The used part of the ROM as a file for $readmemh.</summary>
    public static string RomHex(ReadOnlySpan<short> rom)
    {
        int first = 0;
        int end = rom.Length;
        while (first < end && rom[first] == 0)
        {
            first++;
        }
        while (end > first && rom[end - 1] == 0)
        {
            end--;
        }
        StringBuilder text = new StringBuilder($"@{first:x}\n");
        foreach (short tryte in rom[first..end])
        {
            text.Append(VerilogTrits.Hex(tryte, 9)).Append('\n');
        }
        return text.ToString();
    }

    /// <summary>
    /// Runs the program on the complete board, gate by gate in our own simulator, and describes the end in the words of the test bench.
    /// </summary>
    public static string Reference(short[] rom, int waits, int switches, CpuOptions options)
    {
        Computer computer = new Computer(new ComputerOptions { Rom = rom, WaitStates = waits, Switches = switches, LargeCache = options.LargeCache, LargeGuard = options.LargeGuard });
        GateEngine engine = new GateEngine(computer, options);
        engine.Reset();
        int cycles = 0;
        long instructions = 0;
        void Step()
        {
            instructions += engine.Simulator.Get("RETIRE") > 0 ? 1 : 0;
            engine.StepCycle();
        }
        for (; engine.Simulator.Get("HALTED") <= 0; cycles++)
        {
            if (cycles == LongestRun)
            {
                throw new InvalidDataException($"The program did not reach HLT within {LongestRun} cycles.");
            }
            Step();
        }
        for (int i = 0; i < CyclesAfterHalt; i++)
        {
            Step();
        }
        StringBuilder text = new StringBuilder();
        void Line(string name, long value)
        {
            text.Append(CultureInfo.InvariantCulture, $"{name} {value}\n");
        }
        Line("CYCLES", cycles);
        Line("INSTRUCTIONS", instructions);
        foreach ((string name, string path) in Shown())
        {
            Line(name, engine.Simulator.ReadRegister(Board.CpuPath + "/" + path));
        }
        short[] ram = computer.Memory.Ram;
        for (int i = 0; i < ram.Length; i++)
        {
            if (ram[i] != 0)
            {
                Line($"MEM {i - MemorySystem.RamMax}", ram[i]);
            }
        }
        ReadOnlySpan<short> upper = computer.Memory.Upper;
        for (int i = 0; i < upper.Length; i++)
        {
            if (upper[i] != 0)
            {
                Line($"MEM {i + MemorySystem.UpperMin}", upper[i]);
            }
        }
        return text.ToString();
    }

    /// <summary>The test bench for <see cref="ExportComputer"/>: resets, counts clock cycles up to HLT, prints registers and memory.</summary>
    public static string TestBench(VerilogExport computer)
    {
        StringBuilder registers = new StringBuilder();
        foreach ((string name, string path) in Shown())
        {
            registers.Append($"        $display(\"{name} %0d\", number(dut.{computer.PathOf("u1/" + path)}.Q));\n");
        }
        string Shows(string[] banks, int first)
        {
            StringBuilder memory = new StringBuilder();
            for (int bank = 0; bank < 3; bank++)
            {
                string cells = $"dut.{computer.PathOf(banks[bank])}.cells[i]";
                memory.Append($"            if ({cells} !== 18'b0) $display(\"MEM %0d %0d\", 3 * i + {first + bank}, number({cells}));\n".Replace("+ -", "- "));
            }
            return memory.ToString().TrimEnd('\n');
        }
        return VerilogMemories.BenchTemplate
            .Replace("@TOP@", computer.Top)
            .Replace("@AFTER@", CyclesAfterHalt.ToString(CultureInfo.InvariantCulture))
            .Replace("@REGISTERS@", registers.ToString().TrimEnd('\n'))
            .Replace("@MEMORY@", Shows(BankNames, -MemorySystem.RamMax))
            .Replace("@UPPER@", Shows(UpperNames, MemorySystem.UpperMin));
    }

    /// <summary>FLAGS is shown as its three parts, HALTED is always + at the end.</summary>
    private static IEnumerable<(string Name, string Path)> Shown()
    {
        return T18.Registers.Where((KeyValuePair<string, string> r) => r.Key is not ("FLAGS" or "HALTED"))
            .Select((KeyValuePair<string, string> r) => (r.Key, r.Value));
    }
}
