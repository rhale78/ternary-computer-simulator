using System.Globalization;
using System.Text;
using TernarySim.Circuits;
using TernarySim.Circuits.Export;
using TernarySim.Core;
using TernarySim.Hardware.Export;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Export;

/// <summary>The processor in a socket, with a random value for every input pin in every cycle.</summary>
public sealed class VerilogPins
{
    private const int Cycles = 1500;
    private static readonly (string Name, int Width)[] Inputs = [("DIN", 27), ("CFG", 5), ("VEC", 4), ("READY", 1), ("IRQ", 1), ("HOLD", 1), ("STOP", 1), ("CFLUSH", 1), ("CDROP", 1), ("RST", 1)];
    private static readonly string[] Outputs = ["A", "RW", "SIZE", "SPACE", "HLDA", "STOPPED", "LENT", "HALTED", "RETIRE"];
    private readonly Design _design;

    public VerilogPins(CpuOptions options)
    {
        ModuleBuilder b = new ModuleBuilder("Socket");
        Sig bus = b.Wire("bus", 27);
        b.DriveBus("outside", bus, b.Input("DRIVE", 1, NetRole.Control, true), b.Input("DIN", 27));
        List<(string, Sig)> wires = [("D", bus)];
        foreach ((string name, int width) in Inputs.Where(i => i.Name is not ("DIN" or "RST")))
        {
            wires.Add((name, b.Input(name, width, NetRole.Control)));
        }
        ModuleInstance cpu = b.Add(T18.Build(options), "cpu", wires.ToArray());
        foreach (string name in Outputs)
        {
            b.Output(name, cpu[name]);
        }
        b.Output("DOUT", bus);
        ModuleDef module = b.Build();
        _design = Design.Elaborate(module);
        Export = VerilogWriter.Write(module, VerilogBench.BodyOf);
    }

    public VerilogExport Export { get; }

    public string Bench()
    {
        int bits = 2 * Inputs.Sum(i => i.Width);
        StringBuilder text = new StringBuilder($"module trace;\n    reg [{bits - 1}:0] pins [0:{Cycles - 1}];\n    reg [{bits - 1}:0] now;\n    reg [1:0] clock, drive;\n    reg [8 * 200 - 1:0] name;\n    integer i;\n");
        foreach (string name in Outputs.Append("DOUT"))
        {
            text.Append($"    wire [{(2 * Width(name)) - 1}:0] {name};\n");
        }
        List<string> connections = ["        .CLK(clock)", "        .DRIVE(drive)"];
        int offset = bits;
        foreach ((string name, int width) in Inputs)
        {
            connections.Add($"        .{name}(now[{offset - 1}:{offset - (2 * width)}])");
            offset -= 2 * width;
        }
        connections.AddRange(Outputs.Append("DOUT").Select(o => $"        .{o}({o})"));
        text.Append($"    Socket dut (\n{string.Join(",\n", connections)});\n");
        text.Append("    initial begin\n        if (!$value$plusargs(\"pins=%s\", name)) $finish;\n        $readmemb(name, pins);\n        clock = 2'b10; drive = 2'b10;\n");
        text.Append($"        for (i = 0; i < {Cycles}; i = i + 1) begin\n            drive = 2'b10; now = pins[i]; #5;\n            drive = (RW == 2'b01) ? 2'b01 : 2'b10; #5;\n");
        // Binary, so that x and z stay visible.
        text.Append($"            $display(\"%0d{string.Concat(Enumerable.Repeat(" %b", Outputs.Length + 1))}\", i, {string.Join(", ", Outputs)}, DOUT);\n");
        text.Append("            clock = 2'b00; #5 clock = 2'b01; #5 clock = 2'b00; #5 clock = 2'b10; #5;\n        end\n        $finish;\n    end\nendmodule\n");
        return text.ToString();
    }

    public (string Stimulus, string Expected, int Retired, int Held) Run(int seed)
    {
        Random random = new Random(seed);
        CircuitSimulator simulator = new CircuitSimulator(_design, (InstanceNode n) => T18.CreateMacro(n)!);
        StringBuilder stimulus = new StringBuilder();
        StringBuilder expected = new StringBuilder();
        int[] din = _design.Root.PortNets("DIN").ToArray();
        int retired = 0;
        int held = 0;
        bool hold = false;
        int switches = random.Next(0, 122);
        for (int cycle = 0; cycle < Cycles; cycle++)
        {
            hold = random.Next(hold ? 5 : 60) == 0 ? !hold : hold;
            bool reset = cycle == 0 || random.Next(120) == 0;
            if (reset)
            {
                switches = random.Next(0, 122);
            }
            // After HLT only an interrupt or a reset helps, so it comes seldom.
            Op op = (Op)random.Next(-40, 41);
            op = op == Op.Hlt && random.Next(6) > 0 ? Op.Add : op;
            short[] trytes = new short[3];
            new Instruction(op, (Form)random.Next(-1, 2), random.Next(-4, 5), random.Next(-4, 5), random.Next(-T3.TryteMax, T3.TryteMax + 1)).Encode(trytes);
            Dictionary<string, int> values = new Dictionary<string, int>
            {
                ["CFG"] = switches, ["VEC"] = random.Next(-40, 41), ["READY"] = random.Next(4) > 0 ? 1 : -1, ["IRQ"] = random.Next(12) == 0 ? 1 : -1,
                ["STOP"] = hold ? 1 : -1, ["HOLD"] = random.Next(5) == 0 ? 1 : -1, ["CFLUSH"] = random.Next(80) == 0 ? 1 : -1, ["CDROP"] = random.Next(8) == 0 ? 1 : -1, ["RST"] = reset ? 1 : -1,
            };
            foreach ((string name, int width) in Inputs)
            {
                stimulus.Append(name == "DIN" ? Bits(trytes[2], 9) + Bits(trytes[1], 9) + Bits(trytes[0], 9) : Bits(values[name], width));
            }
            stimulus.Append('\n');
            simulator.Set("DRIVE", -1);
            for (int i = 0; i < 3; i++)
            {
                simulator.Write(din.AsSpan(9 * i, 9), trytes[i]);
            }
            foreach (KeyValuePair<string, int> value in values)
            {
                simulator.Set(value.Key, value.Value);
            }
            simulator.Settle();
            simulator.Set("DRIVE", simulator.Get("RW") > 0 ? 1 : -1);
            simulator.Settle();
            expected.Append(CultureInfo.InvariantCulture, $"{cycle}");
            foreach (string name in Outputs.Append("DOUT"))
            {
                expected.Append(' ').Append(string.Concat(_design.Root.PortNets(name).ToArray().Reverse().Select(n => VerilogTrits.Code(Level.ToTrit(simulator.LevelOf(n))))));
            }
            expected.Append('\n');
            retired += simulator.Get("RETIRE") > 0 ? 1 : 0;
            held += simulator.Get("STOPPED") > 0 ? 1 : 0;
            simulator.Step();
        }
        return (stimulus.ToString(), expected.ToString(), retired, held);
    }

    private int Width(string port)
    {
        return _design.Top.Port(port).Width;
    }

    private static string Bits(int value, int width)
    {
        return VerilogTrits.Literal(value, width).Split('b')[1].Replace("_", "");
    }
}
