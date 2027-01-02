using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Toolchain.Debugging;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Debug;

/// <summary>
/// Knows which programs are in memory and connects addresses with names and source lines. The machine thread owns it.
/// </summary>
public sealed partial class DebugInfo : IStackSource
{
    public const string RomId = "rom";
    public const string KernelId = "kernel";

    internal const int MaxImages = 60;
    private const int MaxArguments = 9;

    private readonly Computer _computer;
    private readonly List<ProgramImage> _images = new List<ProgramImage>();
    private int _nextId = 1;

    public DebugInfo(Computer computer)
    {
        _computer = computer;
    }

    public IReadOnlyList<ProgramImage> Images => _images;

    public int ProgramCounter => _computer.Cpu.Pc;

    internal CpuState Cpu => _computer.Cpu;

    internal MemorySystem Memory => _computer.Memory;

    public void SetSystem(InstalledParts parts)
    {
        _images.RemoveAll((ProgramImage i) => i.Id is RomId or KernelId);
        _images.Add(new ProgramImage
        {
            Id = RomId, Name = "ROM", Path = "ROM", Base = parts.RomBase, Size = MemorySystem.RomSize, Symbols = parts.RomSymbols,
        });
        int end = parts.KernelSymbols.Find("kernel_end")
            ?? (parts.KernelSymbols.Symbols.Count > 0 ? parts.KernelSymbols.Symbols[^1].Offset + 1 : 1);
        _images.Add(new ProgramImage
        {
            Id = KernelId, Name = "Kernel", Path = "KERNEL", Base = parts.KernelBase, Size = end, Symbols = parts.KernelSymbols,
        });
    }

    public ProgramImage Load(int pid, int address, int size, string path)
    {
        _images.RemoveAll((ProgramImage i) =>
            i.Id is not (RomId or KernelId) && (i.Pid == pid || (i.Base < address + size && address < i.Base + i.Size)));
        if (_images.Count >= MaxImages)
        {
            _images.Remove(_images.FirstOrDefault((ProgramImage i) => i.Id is not (RomId or KernelId) && i.Pid is null) ?? _images[2]);
        }
        string file = path[(path.LastIndexOfAny(['\\', '/', ':']) + 1)..];
        int dot = file.LastIndexOf('.');
        if (pid < 0 && path.Split('\\') is [.., string library, string version, _])
        {
            // C:\STORE\STDC\1.0.0\12345678.LIB
            file = $"{library} {version}";
            dot = -1;
        }
        ProgramImage image = new ProgramImage
        {
            Id = "p" + _nextId++, Name = dot > 0 ? file[..dot] : file, Path = path, Pid = pid, Base = address, Size = Math.Max(1, size),
        };
        _images.Add(image);
        return image;
    }

    public void End(int pid)
    {
        ProgramImage? image = _images.Find((ProgramImage i) => i.Pid == pid);
        if (image is not null)
        {
            image.Pid = null;
        }
    }

    /// <summary>After a reset only the ROM and the kernel are known.</summary>
    public void Clear()
    {
        _images.RemoveAll((ProgramImage i) => i.Id is not (RomId or KernelId));
    }

    /// <summary>All addresses that a program in memory has a name for.</summary>
    internal HashSet<int> Labels()
    {
        return _images.SelectMany((ProgramImage image) => image.Symbols?.Symbols
            .Where((SymbolRecord s) => !image.IsLibrary || s.Offset < image.Size || _computer.Memory.ReadWord(image.Base) != 0)
            .Select((SymbolRecord s) => AddressOf(image, s.Offset)) ?? []).ToHashSet();
    }

    /// <summary>Replaces all programs by these.</summary>
    internal void Put(IEnumerable<ProgramImage> images)
    {
        ProgramImage[] wanted = images.ToArray();
        _images.Clear();
        _images.AddRange(wanted);
    }

    public ProgramImage? At(int address)
    {
        // Programs come after the ROM and the kernel and may be in use right now, so look there first.
        for (int i = _images.Count - 1; i >= 0; i--)
        {
            if (_images[i].Contains(address))
            {
                return _images[i];
            }
        }
        return null;
    }

    public ProgramImage? Find(string id)
    {
        return _images.Find((ProgramImage i) => i.Id == id);
    }

    public ProgramImage? ByPid(int pid)
    {
        return _images.Find((ProgramImage i) => i.Pid == pid);
    }

    /// <summary>
    /// The program whose names come first while the machine runs, or null while it stands still. Between two moments of a running
    /// machine PC may be anywhere, most often in the idle loop of the kernel.
    /// </summary>
    public Func<ProgramImage?>? Running { get; set; }

    /// <summary>Address of a symbol: first in the given program or the one at PC, then in all the others, the newest first.</summary>
    public int? FindSymbol(string name, ProgramImage? near = null)
    {
        ProgramImage? current = near ?? Running?.Invoke() ?? At(_computer.Cpu.Pc);
        int? found = current?.Symbols?.Find(name);
        if (found is not null)
        {
            return AddressOf(current!, found.Value);
        }
        foreach (ProgramImage image in Enumerable.Reverse(_images))
        {
            found = image.Symbols?.Find(name);
            if (found is not null)
            {
                return AddressOf(image, found.Value);
            }
        }
        return null;
    }

    /// <summary>
    /// The names of a library go through its code and then through its variables. Every program has the variables somewhere else; where those of
    /// the one that runs are is in the base word, the first word of the code.
    /// </summary>
    private int AddressOf(ProgramImage image, int offset)
    {
        return image.IsLibrary && offset >= image.Size ? _computer.Memory.ReadWord(image.Base) + offset - image.Size : image.Base + offset;
    }

    /// <summary>The library whose variable lies here, for the program that runs, and the place counted in its names.</summary>
    private (ProgramImage Library, int Offset)? LibraryVariableAt(int address)
    {
        foreach (ProgramImage image in _images)
        {
            if (image is { IsLibrary: true, Pid: not null, Symbols.Symbols: [.., SymbolRecord last] })
            {
                // 0: no program that uses it has run since the last one ended.
                int variables = _computer.Memory.ReadWord(image.Base);
                int offset = address - variables + image.Size;
                // The last name is the end of all variables.
                if (variables != 0 && offset >= image.Size && offset < last.Offset)
                {
                    return (image, offset);
                }
            }
        }
        return null;
    }

    public Instruction Decode(int address)
    {
        MemorySystem memory = _computer.Memory;
        return Instruction.Decode((short)memory.ReadTryte(address), (short)memory.ReadTryte(address + 1), (short)memory.ReadTryte(address + 2));
    }

    public string Disassemble(Instruction instruction, int address)
    {
        bool jumps = TargetOf(instruction, address) is not null;
        return Disassembler.Format(instruction, address, jumps ? NameWithOffset : ExactName);
    }

    public string Disassemble(int address)
    {
        return Disassemble(Decode(address), address);
    }

    /// <summary>main+12, or the bare number where nothing is known.</summary>
    public string NameWithOffset(int address)
    {
        if (LibraryVariableAt(address) is (ProgramImage library, int offset) && library.Symbols!.SymbolAt(offset) is (string name, int start))
        {
            return offset == start ? name : $"{name}+{offset - start}";
        }
        ProgramImage? image = At(address);
        (string Name, int Offset)? symbol = image?.SymbolAt(address);
        if (symbol is null)
        {
            return address.ToString();
        }
        int distance = address - image!.Base - symbol.Value.Offset;
        return distance == 0 ? symbol.Value.Name : $"{symbol.Value.Name}+{distance}";
    }

    public static int? TargetOf(Instruction instruction, int address)
    {
        if (!instruction.IsLegal || instruction.Form == Form.R)
        {
            return null;
        }
        int next = T3.Wrap18((long)address + instruction.Length);
        return instruction.Op switch
        {
            Op.Jmp or Op.Call or Op.Djnz => T3.Wrap18((long)next + instruction.Imm),
            Op.Br3 => T3.Wrap18((long)next + instruction.ImmLow),
            _ => null,
        };
    }

    public CodeLine[] Disassembly(int address, int before, int count)
    {
        List<CodeLine> lines = new List<CodeLine>(before + count);
        foreach (int start in StartsBefore(address, before))
        {
            lines.Add(Describe(start));
        }
        int next = address;
        for (int i = 0; i < count; i++)
        {
            CodeLine line = Describe(next);
            lines.Add(line);
            next = T3.Wrap18((long)next + line.Trytes.Length);
        }
        return lines.ToArray();
    }

    /// <summary>The calls that have not returned yet, the present function first.</summary>
    public StackFrameDto[] Stack()
    {
        List<StackFrameDto> frames = new List<StackFrameDto>();
        foreach (StackFrame frame in Frames())
        {
            ProgramImage? image = At(frame.Lookup);
            int[] arguments = new int[CountArguments(_computer.Memory.ReadWord(frame.ReturnSlot))];
            for (int k = 0; k < arguments.Length; k++)
            {
                arguments[k] = _computer.Memory.ReadWord(frame.ReturnSlot + 2 + (2 * k));
            }
            (string File, int Line)? line = image?.LineAt(frame.Lookup);
            frames.Add(new StackFrameDto(
                image?.FunctionAt(frame.Lookup)?.Name ?? frame.Address.ToString(), frame.Address, line?.File, line?.Line, frame.ReturnSlot - 2, arguments,
                frames.Count < MaxOpenFrames ? VariablesOf(frame) : null));
        }
        return frames.ToArray();
    }

    /// <summary>Where the present function will return to, or null when that cannot be told.</summary>
    public int? ReturnAddress()
    {
        return Frames().Skip(1).FirstOrDefault()?.Address;
    }

    public EvaluateResult Evaluate(string expression)
    {
        try
        {
            return new EvaluateResult(ConditionExpression.Parse(expression, (string name) => FindSymbol(name)).Evaluate(_computer), null);
        }
        catch (FormatException e)
        {
            return new EvaluateResult(null, e.Message);
        }
    }

    public ImageDto[] DescribeImages()
    {
        return _images.Select((ProgramImage image) => new ImageDto(
            image.Id,
            image.Name,
            image.Path,
            image.Pid,
            image.Base,
            image.Size,
            image.Symbols?.Files.ToArray() ?? [],
            image.Symbols?.Symbols
                .Where((SymbolRecord s) => !s.Name.Contains('.') && !(image.IsLibrary && s.Offset >= image.Size))
                .Select((SymbolRecord s) => new FunctionDto(s.Name, s.Offset + image.Base)).ToArray() ?? [],
            image.DescribeData().Where((DataDto data) => !image.IsLibrary || image.Contains(data.Address)).ToArray())).ToArray();
    }

    /// <summary>Which addresses belong to each line of one source file.</summary>
    public static SourceLineDto[] LinesOf(ProgramImage image, string file)
    {
        SortedDictionary<int, List<int>> lines = new SortedDictionary<int, List<int>>();
        SymbolFile? symbols = image.Symbols;
        int index = symbols is null ? -1 : symbols.Files.ToList().FindIndex((string f) => f.Equals(file, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            foreach (LineRecord record in symbols!.Lines)
            {
                if (record.File == index)
                {
                    if (!lines.TryGetValue(record.Line, out List<int>? addresses))
                    {
                        addresses = new List<int>();
                        lines.Add(record.Line, addresses);
                    }
                    addresses.Add(image.Base + record.Offset);
                }
            }
        }
        return lines.Select((KeyValuePair<int, List<int>> l) => new SourceLineDto(l.Key, l.Value.ToArray())).ToArray();
    }

    /// <summary>The symbol that starts exactly here, in whatever program lies there.</summary>
    public string? ExactName(int address)
    {
        if (LibraryVariableAt(address) is (ProgramImage library, int offset) && library.Symbols!.SymbolAt(offset) is (string name, int start))
        {
            return offset == start ? name : null;
        }
        return At(address)?.LabelAt(address);
    }

    private CodeLine Describe(int address)
    {
        Instruction instruction = Decode(address);
        ProgramImage? image = At(address);
        (string File, int Line)? line = image?.LineAt(address);
        bool code = instruction.IsLegal;
        // Data between functions may look like a long instruction. A label inside it proves that it is none, and starting
        // again at the label keeps everything behind it readable.
        for (int i = 1; code && i < instruction.Length; i++)
        {
            code = image?.LabelAt(address + i) is null;
        }
        int[] trytes = new int[code ? instruction.Length : 1];
        for (int i = 0; i < trytes.Length; i++)
        {
            trytes[i] = _computer.Memory.ReadTryte(address + i);
        }
        string text = code ? Disassemble(instruction, address) : $".tryte {trytes[0]}";
        return new CodeLine(address, trytes, text, image?.LabelAt(address), line?.File, line?.Line, code ? TargetOf(instruction, address) : null);
    }

    /// <summary>
    /// Instructions have different lengths, so going backwards means trying starting points until one of them leads exactly
    /// to the address. The nearest symbol before the wanted range is the best starting point.
    /// </summary>
    private List<int> StartsBefore(int address, int count)
    {
        if (count <= 0)
        {
            return [];
        }
        int far = address - (3 * count);
        int first = far;
        ProgramImage? image = At(far);
        if (image?.SymbolAt(far) is (string _, int offset) && far - (image.Base + offset) < 3000)
        {
            first = image.Base + offset;
        }
        // From the end to the front, so that every instruction is looked at once: which one follows, and does the way
        // that begins here lead to the address?
        int[] next = new int[address - first];
        bool[] leads = new bool[address - first + 1];
        leads[^1] = true;
        for (int i = next.Length - 1; i >= 0; i--)
        {
            Instruction instruction = Decode(first + i);
            next[i] = i + (instruction.IsLegal ? instruction.Length : 1);
            leads[i] = next[i] < leads.Length && leads[next[i]];
        }
        int start = leads[0] ? 0 : Array.IndexOf(leads, true, far - first);
        List<int> starts = new List<int>();
        for (int i = start; i < next.Length; i = next[i])
        {
            starts.Add(first + i);
        }
        return starts.Skip(Math.Max(0, starts.Count - count)).ToList();
    }

    /// <summary>The caller removes the arguments right after the call, which tells how many there were.</summary>
    private int CountArguments(int returnAddress)
    {
        if (At(returnAddress) is null)
        {
            return 0;
        }
        Instruction after = Decode(returnAddress);
        bool removes = after is { Op: Op.Add, Rd: (int)Reg.SP, Rs: (int)Reg.SP } && after.Form != Form.R && after.Imm > 0;
        return removes ? Math.Min(after.Imm / 2, MaxArguments) : 0;
    }
}

/// <summary>The two programs that are always there.</summary>
public sealed record InstalledParts(int RomBase, SymbolFile RomSymbols, int KernelBase, SymbolFile KernelSymbols);
