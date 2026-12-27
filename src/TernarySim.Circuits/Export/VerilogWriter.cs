using System.Text;

namespace TernarySim.Circuits.Export;

public sealed record VerilogFile(string Name, string Text);

/// <summary>A circuit as Verilog-2001 source files.</summary>
public sealed class VerilogExport
{
    private readonly ModuleDef _top;
    private readonly IReadOnlyDictionary<CellDef, ModuleText> _modules;

    internal VerilogExport(ModuleDef top, IReadOnlyDictionary<CellDef, ModuleText> modules, IReadOnlyList<VerilogFile> files)
    {
        _top = top;
        _modules = modules;
        Files = files;
    }

    public IReadOnlyList<VerilogFile> Files { get; }

    /// <summary>Verilog name of the outermost module.</summary>
    public string Top => _modules[_top].Name;

    public string AllText => string.Join("\n", Files.Select((VerilogFile f) => f.Text));

    /// <summary>The hierarchical Verilog name of a part, without the top: "core/registers/sp" becomes "core.registers.sp".</summary>
    public string PathOf(string path)
    {
        CellDef cell = _top;
        List<string> names = new List<string>();
        foreach (string part in path.Split('/'))
        {
            InstanceDef instance = (cell as ModuleDef)?.Instances.FirstOrDefault((InstanceDef i) => i.Name == part)
                ?? throw new ArgumentException($"There is no part at '{path}'.");
            names.Add(_modules[cell].InstanceNames[part]);
            cell = instance.Cell;
        }
        return string.Join('.', names);
    }
}

/// <param name="Body">What stands between the ports and endmodule.</param>
/// <param name="IsClocked">The part stores something. It then gets a clock input, which the design does not draw.</param>
public sealed record VerilogMacro(string Body, bool IsClocked = false);

internal sealed record ModuleText(string Name, string Text, IReadOnlyDictionary<string, string> InstanceNames);

/// <summary>
/// Writes a module and everything in it as hierarchical Verilog-2001 with the names of the design. Gates become truth tables,
/// flip-flops become registers with one clock edge per cycle, and buses keep their three-state drivers.
/// </summary>
public static class VerilogWriter
{
    /// <summary>Gates and flip-flops get this in front of their names, because FPGA libraries have an AND2 of their own.</summary>
    public const string CellPrefix = "T3_";

    private static readonly IReadOnlyDictionary<string, string> NoInstances = new Dictionary<string, string>();

    /// <param name="top">The outermost module.</param>
    /// <param name="macroBody">The behaviour of a macro. Null leaves a black box.</param>
    public static VerilogExport Write(ModuleDef top, Func<MacroDef, VerilogMacro?>? macroBody = null)
    {
        List<CellDef> cells = Collect(top);
        VerilogNames moduleNames = new VerilogNames();
        Dictionary<CellDef, string> names = new Dictionary<CellDef, string>();
        foreach (CellDef cell in cells)
        {
            string prefix = cell is GateDef or FlopDef or TriStateDef ? CellPrefix : "";
            names.Add(cell, moduleNames.Claim(prefix + cell.Name));
        }
        Dictionary<MacroDef, VerilogMacro?> macros = cells.OfType<MacroDef>().ToDictionary((MacroDef m) => m, (MacroDef m) => macroBody?.Invoke(m));
        Dictionary<CellDef, string> clocks = AddClocks(top, macros);

        Dictionary<CellDef, ModuleText> modules = new Dictionary<CellDef, ModuleText>();
        List<VerilogFile> files = new List<VerilogFile>();
        HashSet<string> fileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        StringBuilder leaves = new StringBuilder();
        StringBuilder vectors = new StringBuilder();
        void AddFile(string name, string text)
        {
            string unique = name;
            for (int i = 2; !fileNames.Add(unique); i++)
            {
                unique = name + "_" + i;
            }
            files.Add(new VerilogFile(unique + ".v", text));
        }

        foreach (CellDef cell in cells)
        {
            ModuleText module = cell switch
            {
                GateDef gate => new ModuleText(names[cell], WriteGate(gate, names[cell]), NoInstances),
                FlopDef flop => new ModuleText(names[cell], WriteFlop(flop, names[cell]), NoInstances),
                TriStateDef driver => new ModuleText(names[cell], WriteDriver(driver, names[cell]), NoInstances),
                MacroDef macro => new ModuleText(names[cell], WriteMacro(macro, names[cell], macros[macro]?.Body, clocks.GetValueOrDefault(macro)), NoInstances),
                ModuleDef inner => new VerilogModuleWriter(inner, names, clocks, inner == top).Write(),
                _ => throw new NotSupportedException($"{cell.Name} cannot be written as Verilog."),
            };
            modules.Add(cell, module);
            if (cell is GateDef or FlopDef or TriStateDef)
            {
                leaves.Append(module.Text).Append('\n');
            }
            else if (cell is ModuleDef { VectorOf: not null })
            {
                vectors.Append(module.Text).Append('\n');
            }
        }
        // Reserved first, so a module that happens to be called "cells" moves aside.
        AddFile("cells", "// The library: gates, flip-flops and the bus driver. A trit is two bits: 10 is -, 00 is 0, 01 is +.\n\n" + leaves);
        if (vectors.Length > 0)
        {
            AddFile("rows", "// Rows of equal cells, one per trit.\n\n" + vectors);
        }
        foreach (CellDef cell in cells.Where((CellDef c) => c is MacroDef or ModuleDef { VectorOf: null }))
        {
            AddFile(names[cell], modules[cell].Text);
        }
        return new VerilogExport(top, modules, files);
    }

    /// <summary>Every kind of cell below the top, each once, the top first.</summary>
    private static List<CellDef> Collect(ModuleDef top)
    {
        List<CellDef> cells = [top];
        HashSet<CellDef> seen = [top];
        for (int i = 0; i < cells.Count; i++)
        {
            if (cells[i] is ModuleDef module)
            {
                foreach (InstanceDef instance in module.Instances)
                {
                    if (instance.Cell is not (ConstDef or PassiveDef) && seen.Add(instance.Cell))
                    {
                        cells.Add(instance.Cell);
                    }
                }
            }
        }
        return cells;
    }

    private static string WriteGate(GateDef gate, string name)
    {
        VerilogNames names = new VerilogNames();
        Dictionary<string, string> ports = gate.Ports.ToDictionary((PortDef p) => p.Name, (PortDef p) => names.Claim(p.Name));
        string truth = names.Claim("truth");
        StringBuilder text = Begin(gate, name, ports, "wire");
        int count = gate.InputNames.Count;
        string inputs = string.Join(", ", gate.InputNames.Reverse().Select((string n) => ports[n]));
        text.Append($"    function [1:0] {truth};\n        input [{(2 * count) - 1}:0] in;\n        case (in) // {inputs}\n");
        for (int index = 0; index < gate.Table.Length; index++)
        {
            string[] codes = new string[count];
            int rest = index;
            for (int i = 0; i < count; i++)
            {
                codes[count - 1 - i] = VerilogTrits.Code((rest % 3) - 1);
                rest /= 3;
            }
            text.Append($"            {2 * count}'b{string.Join("_", codes)}: {truth} = 2'b{VerilogTrits.Code(Level.ToTrit(gate.Table[index]))};\n");
        }
        text.Append($"            default: {truth} = 2'bxx;\n        endcase\n    endfunction\n");
        // A continuous assignment, not always @*, which would never run for a gate whose inputs are all constant.
        text.Append($"    assign Y = {truth}({(count > 1 ? "{" + inputs + "}" : inputs)});\nendmodule\n");
        return text.ToString();
    }

    private static string WriteFlop(FlopDef flop, string name)
    {
        StringBuilder text = Begin(flop, name, PortNames(flop), "reg");
        string start = "2'b" + VerilogTrits.Code(flop.ResetTo ?? 0);
        string load = flop.HasEnable ? "if (EN == 2'b01) Q <= D;" : "Q <= D;";
        text.Append("    // The clock goes -, 0, +, 0. Its plus bit rises once per cycle.\n");
        text.Append($"    initial Q = {start};\n    always @(posedge CLK[0]) begin\n");
        text.Append($"        {(flop.ResetTo.HasValue ? $"if (RST == 2'b01) Q <= {start}; else {load}" : load)}\n    end\nendmodule\n");
        return text.ToString();
    }

    private static string WriteDriver(TriStateDef driver, string name)
    {
        return Begin(driver, name, PortNames(driver), "wire").Append("    assign Y = (EN == 2'b01) ? A : 2'bzz;\nendmodule\n").ToString();
    }

    private static string WriteMacro(MacroDef macro, string name, string? body, string? clock)
    {
        StringBuilder text = Begin(macro, name, PortNames(macro), "wire", clock);
        text.Append(body is null ? "    // A black box: the design describes this part by its behaviour only.\n" : body.TrimEnd().ReplaceLineEndings("\n") + "\n");
        return text.Append("endmodule\n").ToString();
    }

    private static Dictionary<string, string> PortNames(CellDef cell)
    {
        VerilogNames names = new VerilogNames();
        return cell.Ports.ToDictionary((PortDef p) => p.Name, (PortDef p) => names.Claim(p.Name));
    }

    internal static StringBuilder Begin(CellDef cell, string name, IReadOnlyDictionary<string, string> ports, string outputKind, string? addedClock = null)
    {
        StringBuilder text = new StringBuilder();
        string title = cell.Title.TrimEnd('.');
        AddComment(text, cell.Summary.Length > 0 ? $"{title}. {cell.Summary}" : title + ".");
        if (cell.Doc.Length > 0)
        {
            text.Append("//\n");
            AddComment(text, cell.Doc);
        }
        text.Append($"module {name} (\n");
        for (int i = 0; i < cell.Ports.Count; i++)
        {
            PortDef port = cell.Ports[i];
            string kind = port.Direction switch
            {
                PortDirection.In => "input wire",
                PortDirection.Out => "output " + outputKind,
                _ => "inout wire",
            };
            string comma = i + 1 < cell.Ports.Count || addedClock is not null ? "," : "";
            string note = $"{port.Width} trit{(port.Width > 1 ? "s" : "")}{(port.Binary ? ", only - and +" : "")}{(port.Doc.Length > 0 ? ". " + port.Doc : "")}";
            text.Append($"    {kind} [{(2 * port.Width) - 1}:0] {ports[port.Name]}{comma} // {note}\n");
        }
        if (addedClock is not null)
        {
            text.Append($"    input wire [1:0] {addedClock} // 1 trit, added by the export: memory blocks are not wired to the clock in the design\n");
        }
        return text.Append(");\n");
    }

    internal static PortDef? ClockPort(CellDef cell)
    {
        return cell.Ports.FirstOrDefault((PortDef p) => p.Role == NetRole.Clock && p.Direction == PortDirection.In);
    }

    /// <summary>Names of the clock inputs that have to be added on the way from the outside to the macros that store something.</summary>
    private static Dictionary<CellDef, string> AddClocks(ModuleDef top, Dictionary<MacroDef, VerilogMacro?> macros)
    {
        Dictionary<CellDef, string> added = new Dictionary<CellDef, string>();
        HashSet<CellDef> seen = new HashSet<CellDef>();
        void Visit(CellDef cell)
        {
            if (!seen.Add(cell))
            {
                return;
            }
            bool needs = cell is MacroDef macro && macros[macro] is { IsClocked: true };
            if (cell is ModuleDef module)
            {
                foreach (InstanceDef instance in module.Instances)
                {
                    Visit(instance.Cell);
                    needs |= added.ContainsKey(instance.Cell);
                }
            }
            if (needs && ClockPort(cell) is null)
            {
                VerilogNames names = new VerilogNames();
                foreach (PortDef port in cell.Ports)
                {
                    names.Claim(port.Name);
                }
                added.Add(cell, names.Claim("CLK"));
            }
        }
        Visit(top);
        return added;
    }

    private static void AddComment(StringBuilder text, string comment)
    {
        const int width = 118;
        foreach (string paragraph in comment.ReplaceLineEndings("\n").Split('\n'))
        {
            StringBuilder line = new StringBuilder("//");
            foreach (string word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length + word.Length + 1 > width)
                {
                    text.Append(line).Append('\n');
                    line.Clear().Append("//");
                }
                line.Append(' ').Append(word);
            }
            // A backslash at the end would continue the comment onto the next line.
            text.Append(line.ToString().TrimEnd('\\')).Append('\n');
        }
    }
}
