using System.Globalization;
using TernarySim.Circuits;
using TernarySim.Circuits.Export;
using TernarySim.Hardware;
using TernarySim.Hardware.Export;
using TernarySim.Machine;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.Cli;

/// <summary>tern export: the circuit in a language that other tools understand.</summary>
internal static class ExportCommands
{
    public const string Usage =
        """
        tern export transistors [cell] [-o folder]
          One JSON file per library cell (or the named one) with its transistor drawing as the web page places it:
          devices, wires, pins, and for gates the levels and the conducting devices for every input.

        tern export verilog [cell] [-o folder] [--fast-adder] [--small-cache] [--large-guard] [--every-gate]
                            [--program file.asm ...] [--waits n] [--cfg n]

          Without a cell: the processor with its memory controller, RAM and ROM, and a test bench.
          cell          one module of the board and all it contains, by name (Alu) or by path (u1/core/execute)
          -o            the folder for the files, default verilog
          --fast-adder  the processor with carry-select adders
          --small-cache the processor with caches of 243 entries for each bank instead of 729
          --large-guard the processor whose page guard has 81 entries in memory cells instead of 27 in flip-flops
          --every-gate  with a cell: from the board whose video and memory chips are made of gates
          --program     also assemble this program for the test bench, as name.rom.hex, and run it on our own
                        gate-level board to get name.expected.txt. It must end with HLT. May be repeated
          --waits       wait states of that run, 0 to 8, default 2
          --cfg         the CFG register after the reset of that run, 0 to 121, default 0

          Files: cells.v holds the gates, rows.v gates repeated per trit, every other module has a file of its own,
          files.f lists them all. tools/verilog-check.sh compiles and compares everything with Icarus Verilog.
        """;

    public static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter errors)
    {
        CommandArguments parsed = CommandArguments.Parse(arguments, ["--fast-adder", "--small-cache", "--every-gate", "--large-guard"], ["-o", "--program", "--waits", "--cfg"]).Expect(1, 2);
        if (parsed.At(0) == "transistors")
        {
            return Transistors(parsed, output);
        }
        if (parsed.At(0) != "verilog")
        {
            throw new UsageException($"Cannot export '{parsed.At(0)}', only verilog and transistors.");
        }
        int waits = Number(parsed, "--waits", 2, 8);
        int switches = Number(parsed, "--cfg", 0, Computer.AllFeatures);
        IReadOnlyList<string> programs = parsed.Values("--program");
        CpuOptions options = new(parsed.Has("--fast-adder"), !parsed.Has("--small-cache"), parsed.Has("--every-gate"), parsed.Has("--large-guard"));
        string folder = parsed.Value("-o") ?? "verilog";
        if (parsed.At(1) is string cell)
        {
            if (programs.Count > 0)
            {
                throw new UsageException("--program needs the whole processor, so it does not go with a cell.");
            }
            Save(VerilogBench.ExportCell(cell, options), folder, null, output);
            return 0;
        }
        if (options.EveryGate)
        {
            throw new UsageException("--every-gate needs a cell, such as VideoChip. The files for the whole processor use plain memories.");
        }

        List<(string Name, short[] Rom)> roms = [];
        foreach (string program in programs)
        {
            AssemblyOutput assembled = Assembler.Assemble([SourceFolders.Read(program)], new AssemblerOptions { AbsoluteBase = VerilogBench.ProgramBase });
            SourceFolders.Print(assembled.Diagnostics, errors);
            if (!assembled.Success || assembled.Program is null)
            {
                return 1;
            }
            if (assembled.Program.EntryOffset != 0)
            {
                throw new InvalidDataException($"{program}: the processor starts at the first instruction, so _start must stand there.");
            }
            roms.Add((Path.GetFileNameWithoutExtension(program), VerilogBench.Rom(assembled.Program.Image)));
        }
        VerilogExport computer = VerilogBench.ExportComputer(options);
        Save(computer, folder, VerilogBench.TestBench(computer), output);
        foreach ((string name, short[] rom) in roms)
        {
            File.WriteAllText(Path.Combine(folder, name + ".rom.hex"), VerilogBench.RomHex(rom));
            File.WriteAllText(Path.Combine(folder, name + ".expected.txt"), VerilogBench.Reference(rom, waits, switches, options));
            output.WriteLine($"{name}: {name}.rom.hex and {name}.expected.txt ({waits} wait states, CFG {switches})");
        }
        return 0;
    }

    private static int Transistors(CommandArguments parsed, TextWriter output)
    {
        List<CellDef> cells = [.. Gates.All, Gates.TriState, Flops.Get(false, null), Flops.Get(true, 0)];
        if (parsed.At(1) is string name)
        {
            cells = cells.Where((CellDef c) => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (cells.Count == 0)
            {
                throw new UsageException($"There is no library cell named {name}.");
            }
        }
        string folder = parsed.Value("-o") ?? "transistors";
        Directory.CreateDirectory(folder);
        foreach (CellDef cell in cells)
        {
            File.WriteAllText(Path.Combine(folder, cell.Name + ".json"), TransistorDrawingJson.Write(cell));
        }
        output.WriteLine($"{folder}: {cells.Count} drawings");
        return 0;
    }

    private static int Number(CommandArguments parsed, string option, int standard, int most)
    {
        if (parsed.Value(option) is not string text)
        {
            return standard;
        }
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value <= most
            ? value
            : throw new UsageException($"{option} must be a number from 0 to {most}.");
    }

    private static void Save(VerilogExport export, string folder, string? testBench, TextWriter output)
    {
        Directory.CreateDirectory(folder);
        foreach (VerilogFile file in export.Files)
        {
            File.WriteAllText(Path.Combine(folder, file.Name), file.Text);
        }
        File.WriteAllText(Path.Combine(folder, "files.f"), string.Concat(export.Files.Select(file => file.Name + "\n")));
        if (testBench is not null)
        {
            File.WriteAllText(Path.Combine(folder, "testbench.v"), testBench);
        }
        output.WriteLine($"{folder}: {export.Files.Count} Verilog files, top module {export.Top}{(testBench is null ? "" : ", test bench testbench.v")}");
    }
}
