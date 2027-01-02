using System.Text;
using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>What a program did: its exit code, everything it printed and the processor time it took.</summary>
internal sealed record NativeRun(int ExitCode, string Output, long Cycles)
{
    /// <summary>Instruction counts by symbol, when asked for.</summary>
    public string Profile { get; init; } = "";
}

/// <summary>
/// A processor and memory with a file system made of a dictionary: C# answers the system calls. The compiler and the
/// assembler run here thousands of times faster than behind the prompt, and their cycles can be counted exactly.
/// Paths are absolute, C:\T is the current directory.
/// </summary>
internal sealed class NativeMachine
{
    private const int VectorBase = -729;
    private const int LoadAddress = 729;
    private const int SystemVector = 33;
    private const int Denied = -1;
    private const int NotFound = -2;
    private const int BadHandle = -4;
    private const int DiskFull = -6;
    private const int TooManyFiles = -12;
    private const int Invalid = -13;
    private const int Handles = 27;

    private sealed class OpenFile(string path, Contents contents, bool writes)
    {
        public string Path { get; } = path;

        public Contents Contents { get; } = contents;

        public bool Writes { get; } = writes;

        /// <summary>Drive C keeps the old content under the name until the new one is closed.</summary>
        public bool TakesPlace { get; init; }

        /// <summary>The file was not there before.</summary>
        public bool IsNew { get; init; }

        public int Position { get; set; }
    }

    private sealed class Contents
    {
        public short[] Data { get; set; } = [];

        public int Length { get; set; }
    }

    private readonly Dictionary<string, Contents> _files = new(StringComparer.OrdinalIgnoreCase);

    public string Folder { get; set; } = @"C:\T\";

    /// <summary>Highest address that programs may use, to test what happens when memory runs out.</summary>
    public int MemoryTop { get; set; } = 797_161;

    /// <summary>Trytes that programs may still write, to test what happens on a full disk.</summary>
    public int DiskRoom { get; set; } = int.MaxValue;

    public bool Profiling { get; set; }

    public long MaxCycles { get; set; } = 20_000_000_000;

    /// <summary>Most memory in use at one time by the last program.</summary>
    public int PeakMemory { get; private set; }

    public IEnumerable<string> Files => _files.Keys;

    public void Write(string path, ReadOnlySpan<short> trytes)
    {
        _files[Full(path)] = new Contents { Data = trytes.ToArray(), Length = trytes.Length };
    }

    public void Write(string path, string text)
    {
        Write(path, Storage.TryteText.Encode(text.Replace("\r\n", "\n")));
    }

    public bool Exists(string path)
    {
        return _files.ContainsKey(Full(path));
    }

    public short[] Read(string path)
    {
        Contents file = _files[Full(path)];
        return file.Data[..file.Length];
    }

    public string ReadText(string path)
    {
        return Storage.TryteText.Decode(Read(path));
    }

    public void Delete(string path)
    {
        _files.Remove(Full(path));
    }

    private string Full(string path)
    {
        path = path.Replace('/', '\\');
        return path.Length > 1 && path[1] == ':' ? path : Folder + path;
    }

    public NativeRun Run(string program, params string[] arguments)
    {
        return Start(ExecutableFile.Parse(Read(program)), [program, .. arguments], new StringBuilder());
    }

    private NativeRun Start(ExecutableFile program, IReadOnlyList<string> arguments, StringBuilder output)
    {
        Computer computer = new(new ComputerOptions());
        FastEngine engine = new(computer) { CountAddresses = Profiling, StopOnFault = true };
        Process process = new(this, computer, output);
        process.Load(program, arguments);
        engine.Breakpoints.AddCode(VectorBase + (9 * SystemVector));
        while (true)
        {
            StopReason reason = engine.Run(MaxCycles - computer.Cpu.Cycles);
            if (reason != StopReason.Breakpoint)
            {
                string where = reason == StopReason.Trap ? $"trap {computer.Cpu.Cause}" : reason.ToString();
                int at = reason == StopReason.Trap ? computer.Cpu.Epc : computer.Cpu.Pc;
                throw new InvalidOperationException($"{arguments[0]} stopped with {where} at {at - LoadAddress} {Name(program, arguments[0], at - LoadAddress)}\n{output}");
            }
            if (!process.SystemCall())
            {
                PeakMemory = process.PeakMemory;
                return new NativeRun(process.ExitCode, output.ToString(), computer.Cpu.Cycles + process.ChildCycles)
                {
                    Profile = Profiling ? Describe(engine, arguments[0]) : "",
                };
            }
        }
    }

    private SymbolFile? SymbolsOf(string program)
    {
        string path = Path.ChangeExtension(Full(program).Replace('\\', '/'), ".SYM").Replace('/', '\\');
        return _files.ContainsKey(path) ? SymbolFile.Parse(ReadText(path)) : null;
    }

    private string Name(ExecutableFile program, string path, int offset)
    {
        SymbolFile? symbols = SymbolsOf(path);
        return offset < 0 || offset > program.TextSize ? "outside the program" : $"{symbols?.SymbolAt(offset)} {symbols?.LineAt(offset)}";
    }

    private string Describe(FastEngine engine, string program)
    {
        SymbolFile? symbols = SymbolsOf(program);
        if (symbols is null)
        {
            return "no symbols";
        }
        Dictionary<string, long> counts = [];
        long total = 0;
        foreach ((int address, long count) in engine.HottestAddresses(1_000_000))
        {
            string name = symbols.SymbolAt(address - LoadAddress)?.Name ?? "?";
            counts[name] = counts.GetValueOrDefault(name) + count;
            total += count;
        }
        StringBuilder text = new();
        text.Append(total).Append(" instructions, ").Append(engine.Statistics.CyclesPerInstruction.ToString("0.00")).Append(" cycles each\n");
        foreach ((string name, long count) in counts.OrderByDescending(pair => pair.Value).Take(30))
        {
            text.Append($"{100.0 * count / total,6:0.0}%  {count,12}  {name}\n");
        }
        return text.ToString();
    }

    /// <summary>The system calls of one running program.</summary>
    private sealed class Process(NativeMachine machine, Computer computer, StringBuilder output)
    {
        private readonly Dictionary<int, OpenFile> _handles = [];
        private readonly SortedDictionary<int, int> _blocks = [];
        private readonly Dictionary<int, int> _children = [];
        private int _heap;
        private int _used;

        public int ExitCode { get; private set; }

        public long ChildCycles { get; private set; }

        public int PeakMemory { get; private set; }

        public void Load(ExecutableFile program, IReadOnlyList<string> arguments)
        {
            short[] image = program.RelocateTo(LoadAddress);
            for (int i = 0; i < image.Length; i++)
            {
                computer.Memory.WriteTryte(LoadAddress + i, image[i]);
            }
            int end = LoadAddress + image.Length + program.BssSize;
            int stack = end + program.StackSize;
            int text = stack + (2 * (arguments.Count + 1));
            for (int i = 0; i < arguments.Count; i++)
            {
                computer.Memory.WriteWord(stack + (2 * i), text);
                foreach (char c in arguments[i])
                {
                    computer.Memory.WriteTryte(text++, c);
                }
                computer.Memory.WriteTryte(text++, 0);
            }
            computer.Memory.WriteWord(stack + (2 * arguments.Count), 0);
            _heap = text;
            _used = text;
            PeakMemory = _used;
            computer.Cpu.Ivec = VectorBase;
            computer.Cpu.Registers[4] = arguments.Count;
            computer.Cpu.Registers[5] = stack;
            computer.Cpu.Registers[0] = stack;
            computer.Cpu.Pc = LoadAddress + program.EntryOffset;
        }

        private string Text(int address)
        {
            StringBuilder text = new();
            for (int c = computer.Memory.ReadTryte(address); c != 0; c = computer.Memory.ReadTryte(++address))
            {
                text.Append((char)c);
            }
            return text.ToString();
        }

        /// <summary>Answers the call the processor has just made. False when the program has ended.</summary>
        public bool SystemCall()
        {
            int[] registers = computer.Cpu.Registers;
            int b = registers[5];
            int c = registers[6];
            int d = registers[7];
            if (registers[4] == 1)
            {
                ExitCode = b;
                foreach (int handle in _handles.Keys.ToArray())
                {
                    Close(handle, true);
                }
                return false;
            }
            registers[4] = registers[4] switch
            {
                2 => Spawn(b, c),
                3 => _children.GetValueOrDefault(b, Denied),
                8 => Allocate(b),
                9 => Free(b),
                4 => 7,
                12 => Open(Text(b), c),
                13 => Close(b, true),
                14 => ReadFile(b, c, d),
                15 => WriteFile(b, c, d),
                16 => Seek(b, c, d),
                17 => machine._files.Remove(machine.Full(Text(b))) ? 0 : NotFound,
                18 => Rename(Text(b), Text(c)),
                22 => CurrentFolder(b),
                23 => Stat(Text(b), c),
                41 => (int)(computer.Cpu.Cycles / 5000),
                53 => Close(b, false),
                59 => Rename(Text(b), Text(c)),
                60 => 0,
                114 => OwnMemory(b, c),
                _ => Denied,
            };
            computer.Cpu.Flags = computer.Cpu.Efl;
            computer.Cpu.Pc = computer.Cpu.Epc;
            return true;
        }

        private int Spawn(int path, int list)
        {
            string program = Text(path);
            if (!machine.Exists(program))
            {
                return NotFound;
            }
            List<string> arguments = [];
            for (int text = computer.Memory.ReadWord(list); text != 0; text = computer.Memory.ReadWord(list += 2))
            {
                arguments.Add(Text(text));
            }
            NativeRun child = machine.Start(ExecutableFile.Parse(machine.Read(program)), [program, .. arguments.Skip(1)], output);
            ChildCycles += child.Cycles;
            int pid = _children.Count + 2;
            _children[pid] = child.ExitCode;
            return pid;
        }

        private int Allocate(int size)
        {
            size += 8;
            if (size > machine.MemoryTop - _used)
            {
                return 0;
            }
            // The first hole that is large enough, as the kernel does it.
            int start = _heap;
            foreach ((int block, int length) in _blocks)
            {
                if (block - 8 - start >= size)
                {
                    break;
                }
                start = block - 8 + length;
            }
            if (start + size > machine.MemoryTop)
            {
                return 0;
            }
            int address = start + 8;
            _used += size;
            _blocks[address] = size;
            PeakMemory = Math.Max(PeakMemory, _used);
            return address;
        }

        /// <summary>The next stretch of memory that belongs to the program: its image with the stack, then the blocks.</summary>
        private int OwnMemory(int behind, int length)
        {
            (int From, int Size)[] all = [(LoadAddress, _heap - LoadAddress), .. _blocks.Select(block => (block.Key, block.Value - 8))];
            (int from, int size) = all.FirstOrDefault(one => one.From > behind);
            computer.Memory.WriteWord(length, size);
            return from;
        }

        private int Free(int address)
        {
            if (!_blocks.Remove(address, out int size))
            {
                return Denied;
            }
            _used -= size;
            return 0;
        }

        private int Open(string path, int mode)
        {
            string full = machine.Full(path);
            if (_handles.Count == Handles - 3)
            {
                return TooManyFiles;
            }
            bool exists = machine._files.TryGetValue(full, out Contents? contents);
            if (!exists && mode is not (1 or 3))
            {
                return NotFound;
            }
            bool takesPlace = exists && mode == 1;
            if (contents is null || mode == 1)
            {
                contents = new Contents();
            }
            if (!takesPlace)
            {
                machine._files[full] = contents;
            }
            int handle = 3;
            while (_handles.ContainsKey(handle))
            {
                handle++;
            }
            _handles[handle] = new OpenFile(full, contents, mode != 0) { Position = mode == 3 ? contents.Length : 0, TakesPlace = takesPlace, IsNew = !exists && mode == 1 };
            return handle;
        }

        /// <summary>Like the kernel: a file that is not kept leaves the old content, on both drives.</summary>
        private int Close(int handle, bool keep)
        {
            if (!_handles.Remove(handle, out OpenFile? file))
            {
                return BadHandle;
            }
            if (keep)
            {
                if (file.TakesPlace)
                {
                    machine._files[file.Path] = file.Contents;
                }
                return 0;
            }
            if (!(file.TakesPlace || file.IsNew))
            {
                return Invalid;
            }
            if (file.IsNew)
            {
                machine._files.Remove(file.Path);
            }
            return 0;
        }

        private int ReadFile(int handle, int to, int count)
        {
            if (!_handles.TryGetValue(handle, out OpenFile? file))
            {
                return handle == 0 ? 0 : Denied;
            }
            Contents contents = file.Contents;
            count = Math.Min(count, contents.Length - file.Position);
            for (int i = 0; i < count; i++)
            {
                computer.Memory.WriteTryte(to + i, contents.Data[file.Position + i]);
            }
            file.Position += count;
            return count;
        }

        private int WriteFile(int handle, int from, int count)
        {
            if (handle is 1 or 2)
            {
                for (int i = 0; i < count; i++)
                {
                    output.Append((char)computer.Memory.ReadTryte(from + i));
                }
                return count;
            }
            if (!_handles.TryGetValue(handle, out OpenFile? file) || !file.Writes)
            {
                return Denied;
            }
            if (count == 0)
            {
                return 0;
            }
            // Like the kernel: what fits is written, and the next call says why it was not all.
            count = Math.Min(count, machine.DiskRoom);
            if (count == 0)
            {
                return DiskFull;
            }
            machine.DiskRoom -= count;
            Contents contents = file.Contents;
            int end = file.Position + count;
            if (end > contents.Data.Length)
            {
                short[] larger = new short[Math.Max(end, 2 * contents.Data.Length)];
                contents.Data.CopyTo(larger, 0);
                contents.Data = larger;
            }
            for (int i = 0; i < count; i++)
            {
                contents.Data[file.Position + i] = (short)computer.Memory.ReadTryte(from + i);
            }
            file.Position = end;
            contents.Length = Math.Max(contents.Length, end);
            return count;
        }

        private int Seek(int handle, int offset, int from)
        {
            if (!_handles.TryGetValue(handle, out OpenFile? file))
            {
                return Denied;
            }
            int length = file.Contents.Length;
            file.Position = Math.Clamp(offset + (from switch { 1 => file.Position, 2 => length, _ => 0 }), 0, length);
            return file.Position;
        }

        private int Rename(string from, string to)
        {
            if (!machine._files.Remove(machine.Full(from), out Contents? contents))
            {
                return NotFound;
            }
            machine._files[machine.Full(to)] = contents;
            return 0;
        }

        private int CurrentFolder(int to)
        {
            foreach (char c in machine.Folder.TrimEnd('\\') + "\0")
            {
                computer.Memory.WriteTryte(to++, c);
            }
            return 0;
        }

        private int Stat(string path, int entry)
        {
            if (!machine._files.TryGetValue(machine.Full(path), out Contents? contents))
            {
                return NotFound;
            }
            for (int i = 0; i < 27; i++)
            {
                computer.Memory.WriteTryte(entry + i, 0);
            }
            computer.Memory.WriteWord(entry + 19, contents.Length);
            return 0;
        }
    }
}
