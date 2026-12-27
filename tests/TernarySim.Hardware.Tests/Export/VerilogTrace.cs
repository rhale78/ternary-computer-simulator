using System.Globalization;
using System.Text;
using TernarySim.Circuits;
using TernarySim.Circuits.Export;
using TernarySim.Hardware.Export;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Export;

/// <param name="Memory">The program and its data.</param>
/// <param name="Cycles">How long it runs, whether or not the processor halts.</param>
/// <param name="Waits">0 to 8 wait states.</param>
/// <param name="Switches">The CFG pins at the first reset.</param>
/// <param name="ResetAt">The cycle in which the reset line is + once more, or -1.</param>
/// <param name="SwitchesAfter">The CFG pins from that moment on.</param>
public sealed record TraceCase(TestMemory Memory, int Cycles, int Waits, int Switches, int ResetAt, int SwitchesAfter);

/// <summary>
/// A stricter comparison than the test bench of the product: every bus wire in every cycle, and at the end (and before a reset in the
/// middle) every output of every gate, flip-flop and module in the computer. A wire that is x or z shows up as an impossible number.
/// </summary>
public sealed class VerilogTrace
{
    private static readonly string[] Banks = ["u4", "u5", "u6"];
    private readonly ModuleDef _module;
    private readonly Design _design;
    private readonly List<(string Name, int[] Nets, string Bits)> _signals = [];

    public VerilogTrace(CpuOptions options)
    {
        _module = VerilogBench.Build(options);
        _design = Design.Elaborate(_module);
        Export = VerilogBench.ExportComputer(options);
        Queue<InstanceNode> pending = new Queue<InstanceNode>(_design.Root.Children);
        while (pending.TryDequeue(out InstanceNode? node))
        {
            if (node.Cell is ConstDef or PassiveDef)
            {
                continue;
            }
            VerilogNames ports = new VerilogNames();
            foreach (PortDef port in node.Cell.Ports)
            {
                string name = ports.Claim(port.Name);
                if (port.TriState && port.Direction == PortDirection.Out)
                {
                    // Seen from inside, a driver that is off shows z here and the bus there. The bus itself is compared.
                    continue;
                }
                int[] nets = node.PortNets(port.Name).ToArray();
                for (int from = 0; from < port.Width && port.Direction != PortDirection.In; from += 18)
                {
                    int width = Math.Min(18, port.Width - from);
                    _signals.Add(($"{node.Path}.{port.Name}[{from}]", nets[from..(from + width)], $"dut.{Export.PathOf(node.Path)}.{name}[{(2 * (from + width)) - 1}:{2 * from}]"));
                }
            }
            foreach (InstanceNode child in node.Children)
            {
                pending.Enqueue(child);
            }
        }
    }

    public VerilogExport Export { get; }

    /// <summary>The bench reads case.rom.hex and case.ram0.hex to case.ram2.hex.</summary>
    public string Bench()
    {
        StringBuilder text = new StringBuilder(
            """
            module trace;
                reg [1:0] clock, reset;
                reg [9:0] cfg;
                reg [3:0] waits;
                wire [1:0] halted, retire;
                integer cycle, cycles, reset_at, value, again;
                reg [8 * 200 - 1:0] name;
                @TOP@ dut (.CFG(cfg), .WAITS(waits), .CLK(clock), .RST(reset), .HALTED(halted), .RETIRE(retire));
                function integer number;
                    input [35:0] trits;
                    integer k;
                    reg bad;
                    begin
                        number = 0;
                        bad = 0;
                        for (k = 17; k >= 0; k = k - 1) begin
                            number = number * 3 + (trits[2 * k +: 2] === 2'b01 ? 1 : trits[2 * k +: 2] === 2'b10 ? -1 : 0);
                            if (trits[2 * k +: 2] !== 2'b00 && trits[2 * k +: 2] !== 2'b01 && trits[2 * k +: 2] !== 2'b10) bad = 1;
                        end
                        if (bad) number = 999999999;
                    end
                endfunction
                function [9:0] trits;
                    input integer number;
                    integer k, rest;
                    begin
                        rest = number + 121;
                        for (k = 0; k < 5; k = k + 1) begin
                            trits[2 * k +: 2] = (rest % 3 == 0) ? 2'b10 : (rest % 3 == 1) ? 2'b00 : 2'b01;
                            rest = rest / 3;
                        end
                    end
                endfunction
                task step;
                    begin
                        #5 clock = 2'b00;
                        #5 clock = 2'b01;
                        #5 clock = 2'b00;
                        #5 clock = 2'b10;
                        #1;
                    end
                endtask
                initial begin
                    if (!$value$plusargs("waits=%d", value)) value = 2;
                    waits = trits(value - 4);
                    if (!$value$plusargs("cfg=%d", value)) value = 0;
                    cfg = trits(value);
                    if (!$value$plusargs("again=%d", again)) again = 0;
                    if (!$value$plusargs("cycles=%d", cycles)) cycles = 100;
                    if (!$value$plusargs("reset=%d", reset_at)) reset_at = -1;
                    #1;
            @LOAD@
                    clock = 2'b10;
                    reset = 2'b01;
                    #1 step;
                    reset = 2'b10;
                    #1;
                    for (cycle = 0; cycle < cycles; cycle = cycle + 1) begin
                        if (cycle == reset_at) begin
                            everything;
                            reset = 2'b01;
                            cfg = trits(again);
                            #1;
                        end
                        $display("%0d: %0d %0d%0d%0d %0d %0d %0d %0d%0d", cycle, number(dut.u1.A), number(dut.u1.RW), number(dut.u1.SIZE), number(dut.u1.SPACE),
                            number(dut.u1.D[17:0]), number(dut.u1.D[35:18]), number(dut.u1.D[53:36]), number(halted), number(retire));
                        step;
                        reset = 2'b10;
                        #1;
                    end
                    everything;
                    for (value = 0; value < 531441; value = value + 1) begin
            @MEMORY@
                    end
                    $finish;
                end
                task everything;
                    begin
            @SIGNALS@
                    end
                endtask
            endmodule

            """);
        StringBuilder load = new StringBuilder();
        StringBuilder memory = new StringBuilder();
        for (int i = 0; i < 3; i++)
        {
            load.Append($"        if ($value$plusargs(\"ram{i}=%s\", name)) $readmemh(name, dut.{Banks[i]}.cells);\n");
            memory.Append($"            if (dut.{Banks[i]}.cells[value] !== 18'b0) $display(\"MEM {i} %0d %0d\", value, number(dut.{Banks[i]}.cells[value]));\n");
        }
        return text.Replace("@TOP@", Export.Top).Replace("@LOAD@", load.ToString()).Replace("@MEMORY@", memory.ToString())
            .Replace("@SIGNALS@", string.Concat(_signals.Select(s => $"            $display(\"{s.Name} %0d\", number({s.Bits}));\n"))).ToString().ReplaceLineEndings("\n");
    }

    /// <summary>What the bench must print, from our own simulator. Neither side has devices, so they see the same outside.</summary>
    public string Expected(TraceCase run, out int instructions)
    {
        Computer computer = new Computer(new ComputerOptions { Rom = Rom(run.Memory) });
        short[] ram = computer.Memory.Ram;
        foreach (KeyValuePair<int, short> cell in run.Memory.Cells.Where(c => Math.Abs(c.Key) <= MemorySystem.RamMax))
        {
            ram[cell.Key + MemorySystem.RamMax] = cell.Value;
        }
        CircuitSimulator simulator = new CircuitSimulator(_design, (InstanceNode n) => Board.CreateMacro(n, computer));
        InstanceNode cpu = _design.Find("u1");
        int[] data = cpu.PortNets("D").ToArray();
        int[][] control = new[] { "A", "RW", "SIZE", "SPACE" }.Select(p => cpu.PortNets(p).ToArray()).ToArray();
        StringBuilder text = new StringBuilder();
        void Everything()
        {
            foreach ((string name, int[] nets, string _) in _signals)
            {
                text.Append(CultureInfo.InvariantCulture, $"{name} {simulator.Read(nets)}\n");
            }
        }
        simulator.Set("WAITS", run.Waits - 4);
        simulator.Set("CFG", run.Switches);
        simulator.Set("RST", 1);
        simulator.Settle();
        simulator.Step();
        simulator.Set("RST", -1);
        simulator.Settle();
        instructions = 0;
        for (int cycle = 0; cycle < run.Cycles; cycle++)
        {
            if (cycle == run.ResetAt)
            {
                Everything();
                simulator.Set("RST", 1);
                simulator.Set("CFG", run.SwitchesAfter);
                simulator.Settle();
            }
            instructions += simulator.Get("RETIRE") > 0 ? 1 : 0;
            text.Append(CultureInfo.InvariantCulture, $"{cycle}: {simulator.Read(control[0])} {simulator.Read(control[1])}{simulator.Read(control[2])}{simulator.Read(control[3])} ")
                .Append(CultureInfo.InvariantCulture, $"{simulator.Read(data.AsSpan(0, 9))} {simulator.Read(data.AsSpan(9, 9))} {simulator.Read(data.AsSpan(18, 9))} {simulator.Get("HALTED")}{simulator.Get("RETIRE")}\n");
            simulator.Step();
            simulator.Set("RST", -1);
            simulator.Settle();
        }
        Everything();
        for (int row = 0; row < ram.Length / 3; row++)
        {
            for (int bank = 0; bank < 3; bank++)
            {
                if (ram[(3 * row) + bank] != 0)
                {
                    text.Append(CultureInfo.InvariantCulture, $"MEM {bank} {row} {ram[(3 * row) + bank]}\n");
                }
            }
        }
        return text.ToString();
    }

    public static void WriteMemory(TestMemory memory, string path)
    {
        File.WriteAllText(path + ".rom.hex", VerilogBench.RomHex(Rom(memory)));
        for (int bank = 0; bank < 3; bank++)
        {
            StringBuilder text = new StringBuilder();
            foreach (KeyValuePair<int, short> cell in memory.Cells.Where(c => Math.Abs(c.Key) <= MemorySystem.RamMax).OrderBy(c => c.Key))
            {
                int index = cell.Key + MemorySystem.RamMax;
                if (index % 3 == bank)
                {
                    text.Append($"@{index / 3:x} {VerilogTrits.Hex(cell.Value, 9)}\n");
                }
            }
            File.WriteAllText($"{path}.ram{bank}.hex", text.Length > 0 ? text.ToString() : "@0 00000\n");
        }
    }

    private static short[] Rom(TestMemory memory)
    {
        short[] rom = new short[MemorySystem.RomSize];
        for (int i = 0; i < rom.Length; i++)
        {
            rom[i] = (short)memory[MemorySystem.RomCentre - MemorySystem.RomMax + i];
        }
        return rom;
    }
}
