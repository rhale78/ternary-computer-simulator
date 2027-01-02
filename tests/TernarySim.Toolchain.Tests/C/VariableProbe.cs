using System.Text;
using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;
using TernarySim.Toolchain.Debugging;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Tests.C;

/// <summary>
/// Runs a program instruction by instruction and asks after each one what the debug records say about the variables. The program counts
/// its statements in the global gk, so two builds of it can be compared moment by moment.
/// </summary>
internal sealed class VariableProbe : IStackSource
{
    private const int Base = 1000;

    public const string Counter = "volatile int gk;\n";

    /// <summary>What is said about one variable: a number, or that it has none yet, or that nobody knows.</summary>
    /// <param name="Function">Whose variable it is.</param>
    /// <param name="Depth">How many calls deep that is.</param>
    /// <param name="Name">As in the source.</param>
    /// <param name="Index">Number in the function.</param>
    /// <param name="Kind">What the records say.</param>
    /// <param name="Value">A number, or for a pointer into a variable its name, since two builds have it in different places.</param>
    public readonly record struct Claim(string Function, int Depth, string Name, int Index, StorageKind Kind, string? Value)
    {
        /// <summary>The program is inside the block of the variable.</summary>
        public bool IsVisible { get; init; }

        public bool IsKnown => Value is not null;
    }

    private readonly MiniCpu _cpu;
    private readonly SymbolFile _symbols;
    private readonly int _counter;
    private readonly StackWalker _walker;
    private readonly StringBuilder _output = new();
    private readonly int[] _starts;
    private int _heap;
    private bool _done;

    public string Assembly { get; }

    public string Output => _output.ToString();

    /// <param name="program">A finished program. It may write to the screen, ask for memory and end; nothing else.</param>
    /// <param name="symbols">Its .SYM file.</param>
    /// <param name="assembly">For messages.</param>
    public VariableProbe(ExecutableFile program, SymbolFile symbols, string assembly)
    {
        Assembly = assembly;
        _walker = new StackWalker(this);
        _symbols = symbols;
        _cpu = MiniCpu.Load(program, Base, _symbols);
        _heap = _cpu[Reg.SP] + 1000;
        _counter = Base + (_symbols.Find("gk") ?? 0);
        _starts = [.. _symbols.Symbols.Where(symbol => !symbol.Name.Contains('.')).Select(symbol => Base + symbol.Offset).Distinct().Order()];
        _cpu.PortWrite = (_, value) => _output.Append((char)Math.Max(0, value));
        _cpu.PortRead = port => port * 3;
        _cpu.Interrupt = (cpu, _) => cpu[Reg.A] = SystemCall(cpu[Reg.A]);
    }

    private int SystemCall(int number)
    {
        switch (number)
        {
            case 1:
                _done = true;
                return 0;
            case 8:
                _heap += _cpu[Reg.B];
                return _heap - _cpu[Reg.B];
            case 15:
                for (int i = 0; i < _cpu[Reg.D]; i++)
                {
                    _output.Append((char)Math.Max(0, (int)_cpu.ReadTryte(_cpu[Reg.C] + i)));
                }
                return _cpu[Reg.D];
            default:
                return -13;
        }
    }

    /// <param name="text">The source.</param>
    /// <param name="optimize">False is -O0.</param>
    /// <param name="faster">-O2, but every function keeps its calls, so that the two programs have the same ones.</param>
    public static VariableProbe Compile(string text, bool optimize, bool faster = false)
    {
        CompilerOutput output = TernCompiler.Compile(new SourceText("test.c", text), new CompilerOptions { Optimize = optimize, Debug = true, Faster = faster, KeepCalls = true });
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        AssemblyOutput program = Assembler.Assemble(
            [new SourceText("start.asm", CProgram.Start), new SourceText("test.asm", output.Assembly)], new AssemblerOptions());
        Assert.True(program.Success, string.Join('\n', program.Diagnostics) + "\n" + output.Assembly);
        return new VariableProbe(program.Program!, SymbolFile.Parse(program.Symbols!.ToText()), output.Assembly);
    }

    public SymbolFile Symbols => _symbols;

    public int Pc => _cpu.Pc;

    public int Global(string name)
    {
        return _cpu.ReadWord(Base + _symbols.Find(name)!.Value);
    }

    public int Ticks => _cpu.ReadWord(_counter);

    public string Where => $"{_symbols.SymbolAt(Pc - Base)} line {_symbols.LineAt(Pc - Base)?.Line} {Disassembler.Format(_cpu.Fetch(Pc), Pc)}";

    /// <returns>False at the end of the program.</returns>
    public bool Step()
    {
        if (_cpu.Instructions > 3_000_000)
        {
            throw new TimeoutException();
        }
        _cpu.Step();
        return !_done;
    }

    Instruction IStackSource.Decode(int address)
    {
        return _cpu.Fetch(address);
    }

    int IStackSource.ReadWord(int address)
    {
        return _cpu.ReadWord(address);
    }

    (int Start, int End)? IStackSource.FunctionAt(int address)
    {
        int index = Array.BinarySearch(_starts, address);
        index = index >= 0 ? index : ~index - 1;
        return index < 0 || index + 1 >= _starts.Length ? null : (_starts[index], _starts[index + 1]);
    }

    /// <summary>Everything that is said about plain variables, in all frames.</summary>
    /// <param name="pc">PC, or an instruction that left the registers and the stack alone.</param>
    /// <param name="onlyTop">Only for the function that runs; the depth is not counted then.</param>
    public List<Claim> Claims(int? pc = null, bool onlyTop = false)
    {
        List<Claim> claims = [];
        if (onlyTop && _symbols.Debug.At((pc ?? Pc) - Base) is null)
        {
            return claims;
        }
        IEnumerable<StackFrame> walk = _walker.Walk(pc ?? Pc, register => _cpu[register]);
        StackFrame[] frames = [.. onlyTop ? walk.Take(1) : walk];
        for (int i = 0; i < frames.Length; i++)
        {
            StackFrame frame = frames[i];
            if (_symbols.Debug.At(frame.Lookup - Base) is not { } function)
            {
                continue;
            }
            int line = _symbols.LineAt(frame.Lookup - Base)?.Line ?? 0;
            for (int k = 0; k < function.Variables.Count; k++)
            {
                VariableRecord variable = function.Variables[k];
                if (variable.Type[0] is '[' or '#')
                {
                    continue;
                }
                VariablePlace place = variable.PlaceAt(frame.Lookup - Base);
                int? value = Read(frame, place, variable.Type);
                string? shown = value is { } number && variable.Type[0] == '*' ? Pointer(frames, number) : value?.ToString();
                claims.Add(new Claim(function.Name, frames.Length - i, variable.Name, k, place.Kind, shown) { IsVisible = variable.IsVisibleIn(line) });
            }
        }
        return claims;
    }

    private string Pointer(StackFrame[] frames, int value)
    {
        int offset = value - Base;
        if (_symbols.SymbolAt(offset) is { } symbol && offset < _symbols.Symbols[^1].Offset + 200)
        {
            return $"{symbol.Name}+{offset - symbol.Offset}";
        }
        for (int i = 0; i < frames.Length; i++)
        {
            foreach (VariableRecord variable in _symbols.Debug.At(frames[i].Lookup - Base)?.Variables ?? [])
            {
                VariablePlace place = variable.PlaceAt(frames[i].Lookup - Base);
                int distance = value - frames[i].ReturnSlot - place.Value;
                if (place.Kind == StorageKind.Stack && distance >= 0 && distance <= _symbols.Debug.SizeOf(variable.Type) && variable.Type[0] is '[' or '#')
                {
                    return $"{variable.Name} of {frames.Length - i}+{distance}";
                }
            }
        }
        return value > Base ? "somewhere" : value.ToString();
    }

    private int? Read(StackFrame frame, VariablePlace place, string type)
    {
        (int? address, int? value) = frame.Locate(place, name => Base + _symbols.Find(name));
        bool isSmall = type is "c" or "t";
        if (address is { } at)
        {
            return isSmall ? _cpu.ReadTryte(at) : _cpu.ReadWord(at);
        }
        return isSmall && value is { } wide ? T3.Lo(wide) : value;
    }

    /// <summary>The value of one variable of the running function.</summary>
    public Claim Find(string name)
    {
        return Claims(onlyTop: true).Single(claim => claim.Name == name);
    }

    /// <summary>Counts every statement that ends a line, inside functions.</summary>
    public static string WithCounter(string text)
    {
        StringBuilder result = new(Counter);
        int depth = 0;
        foreach (string line in text.Split('\n'))
        {
            result.Append(line);
            depth += line.Count(c => c == '{') - line.Count(c => c == '}');
            string trimmed = line.Trim();
            bool leaves = trimmed.StartsWith("return") || trimmed.StartsWith("break") || trimmed.StartsWith("continue") || trimmed.StartsWith("goto");
            if (depth > 0 && trimmed.EndsWith(';') && !leaves && !trimmed.StartsWith("struct "))
            {
                result.Append(" gk++;");
            }
            result.Append('\n');
        }
        return result.ToString();
    }
}
