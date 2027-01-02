using System.Text;
using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Tests;

public sealed class MiniCpuException(string message) : Exception(message);

/// <summary>
/// The plainest possible T18 interpreter, for running assembled and compiled code in tests. It has no devices:
/// ports and INT are delegates. HLT or <see cref="Stop"/> ends a run.
/// </summary>
public sealed class MiniCpu
{
    private const int TraceLength = 12;

    private readonly int _max;
    private readonly int[] _registers = new int[9];
    private readonly int[] _special = new int[9];
    private readonly int[] _trace = new int[TraceLength];
    private bool _stopped;

    /// <param name="maxAddress">Memory runs from -maxAddress to +maxAddress.</param>
    public MiniCpu(int maxAddress = 797161)
    {
        _max = maxAddress;
        Memory = new short[(2 * maxAddress) + 1];
    }

    /// <summary>Index = address + the largest address.</summary>
    public short[] Memory { get; }

    public int Pc { get; set; }

    public int S { get; set; }

    public int C { get; set; }

    public int InterruptFlag { get; set; } = -1;

    public long Instructions { get; private set; }

    /// <summary>A run that executes more instructions than this fails.</summary>
    public long InstructionLimit { get; set; } = 50_000_000;

    /// <summary>Set by <see cref="Stop"/>; 0 after HLT.</summary>
    public int ExitCode { get; private set; }

    public Func<int, int>? PortRead { get; set; }

    public Action<int, int>? PortWrite { get; set; }

    /// <summary>Called for INT n, with PC already at the next instruction. Change registers directly to return results.</summary>
    public Action<MiniCpu, int>? Interrupt { get; set; }

    /// <summary>Optional, to name addresses in failure messages: address to text.</summary>
    public Func<int, string?>? Describe { get; set; }

    public int this[Reg register]
    {
        get => _registers[(int)register + 4];
        set => _registers[(int)register + 4] = value;
    }

    /// <summary>Loads a program the way the kernel does: image, cleared bss, stack at the top of the block.</summary>
    public static MiniCpu Load(ExecutableFile program, int address = 1000, SymbolFile? symbols = null)
    {
        MiniCpu cpu = new();
        short[] image = program.RelocateTo(address);
        for (int i = 0; i < image.Length; i++)
        {
            cpu.WriteTryte(address + i, image[i]);
        }
        cpu.Pc = address + program.EntryOffset;
        cpu[Reg.SP] = address + image.Length + program.BssSize + program.StackSize;
        if (symbols is not null)
        {
            cpu.Describe = location =>
            {
                (string Name, int Offset)? symbol = symbols.SymbolAt(location - address);
                (string File, int Line)? line = symbols.LineAt(location - address);
                return $"{symbol?.Name}+{location - address - (symbol?.Offset ?? 0)} {line?.File}({line?.Line})";
            };
        }
        return cpu;
    }

    /// <summary>Loads a shared library that has a _start: its code to one place and its variables to another, as the kernel does.</summary>
    public static MiniCpu LoadApart(ExecutableFile library, int address, int variables)
    {
        MiniCpu cpu = new();
        int[] image = [.. library.Image.Select(tryte => (int)tryte)];
        void Add(int[] places, int distance)
        {
            foreach (int place in places)
            {
                int word = T3.Wrap18((long)T3.Join(image[place], image[place + 1]) + distance);
                (image[place], image[place + 1]) = (T3.Lo(word), T3.Hi(word));
            }
        }
        Add(library.Relocations, address);
        Add(library.SharedAddresses, address);
        Add(library.OwnAddresses, variables);
        for (int i = 0; i < image.Length; i++)
        {
            cpu.WriteTryte(i < library.TextSize ? address + i : variables + i - library.TextSize, (short)image[i]);
        }
        // The base word is the first thing in a library.
        cpu.WriteTryte(address, (short)T3.Lo(variables));
        cpu.WriteTryte(address + 1, (short)T3.Hi(variables));
        cpu.Pc = address + library.EntryOffset;
        cpu[Reg.SP] = variables + image.Length - library.TextSize + library.BssSize + library.StackSize;
        return cpu;
    }

    public void Stop(int exitCode = 0)
    {
        _stopped = true;
        ExitCode = exitCode;
    }

    /// <summary>Runs until HLT or <see cref="Stop"/>, and returns the exit code.</summary>
    public int Run()
    {
        _stopped = false;
        ExitCode = 0;
        long limit = Instructions + InstructionLimit;
        while (!_stopped)
        {
            if (Instructions >= limit)
            {
                throw Fail($"still running after {InstructionLimit} instructions");
            }
            Step();
        }
        return ExitCode;
    }

    public void Step()
    {
        int here = Pc;
        _trace[(int)(Instructions % TraceLength)] = here;
        Instructions++;
        Instruction instruction = Fetch(here);
        if (!instruction.IsLegal)
        {
            throw Fail($"illegal instruction {ReadTryte(here)}");
        }
        int next = here + instruction.Length;
        Pc = next;
        Reg rd = (Reg)instruction.Rd;
        Reg rs = (Reg)instruction.Rs;
        int imm = instruction.Imm;
        bool registerForm = instruction.Form == Form.R;
        int target = registerForm ? this[rd] : T3.Wrap18((long)next + imm);
        int location = T3.Wrap18((long)this[rs] + imm);

        switch (instruction.Op)
        {
            case Op.Nop:
                break;
            case Op.Hlt:
                _stopped = true;
                break;
            case Op.Int:
                if (Interrupt is null)
                {
                    throw Fail($"INT {imm} but no interrupt handler is set");
                }
                Interrupt(this, imm);
                break;
            case Op.Reti:
                Pc = _special[(int)SpecialReg.Epc + 4];
                Flags = _special[(int)SpecialReg.Efl + 4];
                break;
            case Op.Sei:
                InterruptFlag = T3.GetTrit(instruction.Rs, 0);
                break;
            case Op.Mfs:
                this[rd] = ReadSpecial((SpecialReg)instruction.Rs);
                break;
            case Op.Mts:
                WriteSpecial((SpecialReg)instruction.Rs, this[rd]);
                break;

            case Op.Set:
                this[rd] = Semantics.Holds((Cond)instruction.Rs, S, C) ? 1 : 0;
                break;
            case Op.Jmp:
                if (Semantics.Holds((Cond)instruction.Rs, S, C))
                {
                    Pc = target;
                }
                break;
            case Op.Call:
                if (Semantics.Holds((Cond)instruction.Rs, S, C))
                {
                    this[Reg.SP] -= 2;
                    WriteWord(this[Reg.SP], next);
                    Pc = target;
                }
                break;
            case Op.Ret:
                if (Semantics.Holds((Cond)instruction.Rs, S, C))
                {
                    Pc = ReadWord(this[Reg.SP]);
                    this[Reg.SP] += 2;
                }
                break;
            case Op.Br3:
                Pc = next + (S < 0 ? instruction.ImmLow : S > 0 ? instruction.ImmHigh : 0);
                break;
            case Op.Djnz:
                this[rd] = T3.Wrap18((long)this[rd] - 1);
                if (this[rd] != 0)
                {
                    Pc = target;
                }
                break;

            case Op.Ld:
                this[rd] = ReadWord(location);
                break;
            case Op.Swp:
            {
                int old = ReadWord(location);
                WriteWord(location, this[rd]);
                this[rd] = old;
                break;
            }
            case Op.St:
                WriteWord(location, this[rd]);
                break;
            case Op.Ldt:
                this[rd] = ReadTryte(location);
                break;
            case Op.Stt:
                WriteTryte(location, T3.Lo(this[rd]));
                break;
            case Op.Lda:
                this[rd] = ReadWord(imm);
                break;
            case Op.Sta:
                WriteWord(imm, this[rd]);
                break;
            case Op.Ldta:
                this[rd] = ReadTryte(imm);
                break;
            case Op.Stta:
                WriteTryte(imm, T3.Lo(this[rd]));
                break;

            // The pointer moves first and the loaded value is written last, so a load into its own pointer keeps
            // the value. Stores read rd before the pointer moves.
            case Op.Ldp:
                this[rs] += 2;
                this[rd] = ReadWord(location);
                break;
            case Op.Ldtp:
                this[rs] += 1;
                this[rd] = ReadTryte(location);
                break;
            case Op.Ldm:
                this[rs] -= 2;
                this[rd] = ReadWord(location - 2);
                break;
            case Op.Ldtm:
                this[rs] -= 1;
                this[rd] = ReadTryte(location - 1);
                break;
            case Op.Stp:
                WriteWord(location, this[rd]);
                this[rs] += 2;
                break;
            case Op.Sttp:
                WriteTryte(location, T3.Lo(this[rd]));
                this[rs] += 1;
                break;
            case Op.Stm:
                WriteWord(location - 2, this[rd]);
                this[rs] -= 2;
                break;
            case Op.Sttm:
                WriteTryte(location - 1, T3.Lo(this[rd]));
                this[rs] -= 1;
                break;

            case Op.In:
                this[rd] = PortRead?.Invoke(registerForm ? this[rs] : imm) ?? 0;
                break;
            case Op.Out:
                PortWrite?.Invoke(registerForm ? this[rs] : imm, this[rd]);
                break;

            case Op.Divm:
            {
                // rs / rd: the quotient takes the place of the divisor, the remainder that of the number.
                int by = this[rd];
                int number = this[rs];
                if (by == 0)
                {
                    throw Fail("division by zero");
                }
                this[rd] = number / by;
                this[rs] = number % by;
                S = Math.Sign(number % by);
                C = 0;
                break;
            }

            default:
                Compute(instruction, rd, rs);
                break;
        }
    }

    public int ReadTryte(int address)
    {
        CheckAddress(address, "read");
        return Memory[address + _max];
    }

    public int ReadWord(int address)
    {
        return T3.Join(ReadTryte(address), ReadTryte(address + 1));
    }

    public void WriteTryte(int address, int value)
    {
        CheckAddress(address, "write");
        Memory[address + _max] = (short)value;
    }

    public void WriteWord(int address, int value)
    {
        WriteTryte(address, T3.Lo(value));
        WriteTryte(address + 1, T3.Hi(value));
    }

    /// <summary>Reads a string up to its 0 tryte.</summary>
    public string ReadString(int address)
    {
        StringBuilder text = new();
        for (int c = ReadTryte(address); c != 0; c = ReadTryte(++address))
        {
            text.Append((char)c);
        }
        return text.ToString();
    }

    private int Flags
    {
        get => S + (3 * C) + (9 * InterruptFlag);
        set
        {
            S = T3.GetTrit(value, 0);
            C = T3.GetTrit(value, 1);
            InterruptFlag = T3.GetTrit(value, 2);
        }
    }

    private void Compute(Instruction instruction, Reg rd, Reg rs)
    {
        bool registerForm = instruction.Form == Form.R;
        int a = registerForm ? this[rd] : this[rs];
        int source = registerForm ? this[rs] : instruction.Imm;
        AluResult result = Semantics.Alu(instruction.Op, a, source, S, C);
        if (result.DivideByZero)
        {
            throw Fail("division by zero");
        }
        if (InstructionSet.Get(instruction.Op).SetsFlags)
        {
            S = result.S;
            C = result.C;
        }
        if (instruction.Op != Op.Cmp)
        {
            this[rd] = result.Value;
        }
    }

    private int ReadSpecial(SpecialReg register)
    {
        return register switch
        {
            SpecialReg.Flags => Flags,
            SpecialReg.Cyc => T3.Wrap18(Instructions),
            _ => _special[(int)register + 4],
        };
    }

    private void WriteSpecial(SpecialReg register, int value)
    {
        if (register == SpecialReg.Flags)
        {
            Flags = value;
        }
        else if (register is not (SpecialReg.Cyc or SpecialReg.Cause))
        {
            _special[(int)register + 4] = register == SpecialReg.Ivec ? T3.Shl(T3.Shr(value, 6), 6) : value;
        }
    }

    public Instruction Fetch(int address)
    {
        short first = (short)ReadTryte(address);
        int length = Instruction.Decode(first, 0, 0).Length;
        short second = length > 1 ? (short)ReadTryte(address + 1) : (short)0;
        short third = length > 2 ? (short)ReadTryte(address + 2) : (short)0;
        return Instruction.Decode(first, second, third);
    }

    private void CheckAddress(int address, string action)
    {
        if (address < -_max || address > _max)
        {
            throw Fail($"{action} at address {address}, outside memory");
        }
    }

    private MiniCpuException Fail(string reason)
    {
        StringBuilder text = new();
        text.AppendLine($"MiniCpu: {reason}.");
        text.Append("Registers:");
        for (int field = -4; field <= 4; field++)
        {
            text.Append($" {(Reg)field}={_registers[field + 4]}");
        }
        text.AppendLine($" S={S} C={C}");
        text.AppendLine("Last instructions, newest last:");
        for (long i = Math.Max(0, Instructions - TraceLength); i < Instructions; i++)
        {
            int address = _trace[(int)(i % TraceLength)];
            string line = address < -_max || address > _max - 2 ? "outside memory" : Disassembler.Format(Fetch(address), address);
            text.AppendLine($"  {address,8}  {line,-28} {Describe?.Invoke(address)}");
        }
        return new MiniCpuException(text.ToString());
    }
}
