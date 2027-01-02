using TernarySim.Circuits;
using TernarySim.Circuits.Export;
using TernarySim.Core;
using TernarySim.Hardware.Export;
using TernarySim.Machine;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.Hardware.Tests.Export;

public sealed class VerilogBenchTests
{
    [Fact]
    public void TheProcessorAndItsMemory_AreExported_WithNothingLeftOut()
    {
        VerilogExport export = VerilogBench.ExportComputer(new CpuOptions());
        Assert.DoesNotContain("black box", export.AllText);
        Assert.Contains(export.Files, (VerilogFile f) => f.Name == "T18.v");
        Assert.Contains(export.Files, (VerilogFile f) => f.Name == "MemoryController.v");
        Assert.Contains("tri0 [53:0] data_bus;", export.AllText);
        Assert.Equal("u1.core.registers.sp", export.PathOf("u1/core/registers/sp"));
    }

    [Fact]
    public void BothCaches_HaveMemoriesOfTheirSize()
    {
        VerilogExport export = VerilogBench.ExportComputer(new CpuOptions());
        string memory = export.Files.Single((VerilogFile f) => f.Name == "CacheSram.v").Text;
        Assert.Contains("input [11:0] INDEX", memory.Replace("wire ", ""));
        Assert.Contains("reg [728:0] in_use;", memory);
        Assert.Contains("wire [9:0] entry = position(INDEX);", memory);
        export = VerilogBench.ExportComputer(new CpuOptions(LargeCache: false));
        Assert.DoesNotContain("black box", export.AllText);
        Assert.Contains(export.Files, (VerilogFile f) => f.Name == "T18Small.v");
        Assert.DoesNotContain(export.Files, (VerilogFile f) => f.Name is "CacheSram.v" or "CacheBank.v");
        Assert.Contains("reg [242:0] in_use;", export.AllText);
        Assert.StartsWith("CacheBankSmall", VerilogBench.ExportCell("CacheBank", new CpuOptions(LargeCache: false)).Top);
    }

    [Fact]
    public void AnyPartOfTheBoard_CanBeExported()
    {
        foreach (string cell in new[] { "TERN1", "T18", "Alu", "u1/core/execute", "InterruptController", "Counters", "GeneralPins" })
        {
            Assert.NotEmpty(VerilogBench.ExportCell(cell, new CpuOptions()).Files);
        }
        Assert.Throws<ArgumentException>(() => VerilogBench.ExportCell("Nonsense", new CpuOptions()));
    }

    /// <summary>The plain name finds a module, whatever the processor was built with.</summary>
    [Theory]
    [InlineData("TERN1", "TERN1FastGuard")]
    [InlineData("T18", "T18FastGuard")]
    [InlineData("Core", "CoreFastGuard")]
    [InlineData("PageGuard", "PageGuardLarge")]
    [InlineData("PageCheck", "PageCheckLarge")]
    public void PartsWithTheLargePageGuard_CanBeExported(string cell, string name)
    {
        VerilogExport export = VerilogBench.ExportCell(cell, new CpuOptions(FastAdder: true, LargeGuard: true));
        Assert.Equal(name, export.Top);
        Assert.NotEmpty(VerilogBench.ExportCell(cell, new CpuOptions(true, false, true, true)).Files);
    }

    [Fact]
    public void ThePins_CarryTheirExplanation()
    {
        string text = VerilogBench.ExportCell("InterruptController", new CpuOptions()).AllText;
        Assert.Contains("LINE, // 9 trits, only - and +. Nine interrupt lines, the most important one first.", text);
    }

    [Theory]
    [InlineData("TERN1")]
    [InlineData("VideoChip")]
    [InlineData("BeamCounters")]
    [InlineData("RamChip")]
    [InlineData("u4/select")]
    public void TheChipsOfEveryGate_CanBeExported(string cell)
    {
        VerilogExport export = VerilogBench.ExportCell(cell, new CpuOptions(true, EveryGate: true));
        Assert.NotEmpty(export.Files);
        // The arrays have no text of their own yet, and the file says so.
        Assert.Equal(cell is "TERN1" or "VideoChip" or "RamChip", export.AllText.Contains("black box"));
    }

    [Theory]
    [InlineData("Alu")]
    [InlineData("T18")]
    [InlineData("TERN1")]
    [InlineData("InterruptController")]
    public void AModule_IsFoundByItsPlainName_AlsoWithFastAdders(string cell)
    {
        Assert.StartsWith(cell, VerilogBench.ExportCell(cell, new CpuOptions(true)).Top);
    }

    [Fact]
    public void TheTestBench_ReadsEveryRegisterOfTheProcessor()
    {
        VerilogExport export = VerilogBench.ExportComputer(new CpuOptions());
        string bench = VerilogBench.TestBench(export);
        foreach (KeyValuePair<string, string> register in T18.Registers.Where((KeyValuePair<string, string> r) => r.Key is not ("FLAGS" or "HALTED")))
        {
            Assert.Contains($"\"{register.Key} %0d\", number(dut.{export.PathOf("u1/" + register.Value)}.Q)", bench);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 121)]
    public void TheExportedCircuit_TakesTheSameCyclesAsTheBoard(int waits, int switches)
    {
        // The board has a clock chip, devices and a reset circuit that the export leaves out. Here both run in our own simulator.
        const string source =
            """
            _start: MOV   SP, 900
                    MOV   A, 1234
                    MOV   C, 5
            .again: MUL   A, A, -7
                    CALL  keep
                    DJNZ  C, .again
                    DIV   A, A, 25
                    STA   [300], A
                    HLT
            keep:   PUSH  A
                    POP   B
                    RET
            """;
        AssemblyOutput output = Assembler.Assemble([new SourceText("test.asm", source)], new AssemblerOptions { AbsoluteBase = VerilogBench.ProgramBase });
        Assert.True(output.Success, string.Join("\n", output.Diagnostics));
        short[] rom = VerilogBench.Rom(output.Program!.Image);
        string expected = VerilogBench.Reference(rom, waits, switches, new CpuOptions());

        Computer computer = new Computer(new ComputerOptions { Rom = rom });
        ModuleDef module = VerilogBench.Build(new CpuOptions());
        CircuitSimulator simulator = new CircuitSimulator(Design.Elaborate(module), (InstanceNode n) => Board.CreateMacro(n, computer));
        simulator.Set("WAITS", waits - 4);
        simulator.Set("CFG", switches);
        simulator.Set("RST", 1);
        simulator.Step();
        simulator.Set("RST", -1);
        simulator.Settle();
        int cycles = 0;
        while (simulator.Get("HALTED") < 0)
        {
            simulator.Step();
            cycles++;
            Assert.True(cycles < 20000);
        }
        Assert.Contains($"CYCLES {cycles}\n", expected);
        Assert.Contains("MEM 300 ", expected);
    }

    [Theory]
    [InlineData("arithmetic", true)]
    [InlineData("sorting", true)]
    [InlineData("caches", false)]
    [InlineData("caches", true)]
    public void TheCheckPrograms_EndLikeOnTheFastEngine(string program, bool largeCache)
    {
        DirectoryInfo? root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "TernarySim.slnx")))
        {
            root = root.Parent;
        }
        Assert.NotNull(root);
        string path = Path.Combine(root.FullName, "src", "TernarySim.Hardware", "Export", "Programs", program + ".asm");
        AssemblyOutput output = Assembler.Assemble([new SourceText(path, File.ReadAllText(path))], new AssemblerOptions { AbsoluteBase = VerilogBench.ProgramBase });
        Assert.True(output.Success, string.Join("\n", output.Diagnostics));
        Assert.Equal(0, output.Program!.EntryOffset);
        short[] rom = VerilogBench.Rom(output.Program.Image);
        string[] board = VerilogBench.Reference(rom, 2, 0, new CpuOptions(LargeCache: largeCache)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Computer computer = new Computer(new ComputerOptions { Rom = rom, Switches = 0 });
        Assert.Equal(StopReason.Halted, new FastEngine(computer).Run(1_000_000));
        CpuState cpu = computer.Cpu;
        string[] names = ["SP", "FP", "Y", "X", "A", "B", "C", "D", "E"];
        List<string> expected = names.Select((string n, int i) => $"{n} {cpu.Registers[i]}").ToList();
        expected.AddRange([$"PC {cpu.Pc}", $"S {cpu.S}", $"CARRY {cpu.C}", $"SCR0 {cpu.Scratch0}", $"CFG {cpu.Cfg}"]);
        Assert.Empty(expected.Except(board));
        short[] ram = computer.Memory.Ram;
        IEnumerable<string> memory = Enumerable.Range(0, ram.Length).Where((int i) => ram[i] != 0).Select((int i) => $"MEM {i - MemorySystem.RamMax} {ram[i]}");
        Assert.Equal(memory, board.Where((string line) => line.StartsWith("MEM ", StringComparison.Ordinal)));
    }

    [Fact]
    public void TheRomFile_NamesTheAddressAndThenTheTrytes()
    {
        string hex = VerilogBench.RomHex(VerilogBench.Rom([1, -1, 9841]));
        Assert.Equal("@2671\n00001\n00002\n15555\n", hex);
    }
}
