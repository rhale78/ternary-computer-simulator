using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Debug;

/// <summary>Puts the words of <see cref="Explainer"/> and the values of the machine together.</summary>
public static class InstructionCard
{
    private const int WordTrits = 18;
    private const int TryteTrits = 9;

    /// <summary>The instruction at an address, with the values it would read now.</summary>
    public static ExplainDto At(DebugInfo debug, int address)
    {
        Instruction instruction = debug.Decode(address);
        CpuState cpu = debug.Cpu;
        Place[] reads = Effects.Reads(instruction);
        int?[] values = reads.Select((Place p) => ValueOf(p, cpu, cpu.Registers, debug.Memory)).ToArray();
        return Describe(debug, instruction, address, cpu.Registers, values);
    }

    /// <param name="debug">Names.</param>
    /// <param name="instruction">The instruction.</param>
    /// <param name="address">Where it stands or stood.</param>
    /// <param name="registers">SP to E as they are before it.</param>
    /// <param name="values">What is in the places that it reads.</param>
    public static ExplainDto Describe(DebugInfo debug, Instruction instruction, int address, int[] registers, int?[] values)
    {
        Explanation words = Explainer.Explain(instruction, address, debug.ExactName, PortNames.Describe);
        Place[] reads = Effects.Reads(instruction);
        ValueDto[] read = new ValueDto[reads.Length];
        for (int i = 0; i < reads.Length; i++)
        {
            read[i] = new ValueDto(KindOf(reads[i]), NameOf(debug, reads[i], registers), values[i], AddressOf(reads[i], registers), TritsOf(reads[i]));
        }
        ValueDto[] written = Effects.Writes(instruction)
            .Select((Place p) => new ValueDto(KindOf(p), NameOf(debug, p, registers), null, AddressOf(p, registers), TritsOf(p))).ToArray();
        Span<short> trytes = stackalloc short[3];
        int length = instruction.Encode(trytes);
        int[] numbers = new int[length];
        for (int i = 0; i < length; i++)
        {
            numbers[i] = trytes[i];
        }
        string place = debug.NameWithOffset(address);
        return new ExplainDto(address, debug.Disassemble(instruction, address), place == address.ToString() ? null : place, numbers,
            words.Sentence, words.Flags, words.Form, words.Note, read, written);
    }

    /// <summary>What stands in a place now. Null for ports, because looking at one can take a key away from the program, and for the page guard.</summary>
    /// <param name="p">The place.</param>
    /// <param name="cpu">The state to look into.</param>
    /// <param name="registers">The registers that addresses are worked out with: those before the instruction.</param>
    /// <param name="memory">The memory.</param>
    public static int? ValueOf(Place p, CpuState cpu, int[] registers, MemorySystem memory)
    {
        switch (p.Kind)
        {
            case PlaceKind.Register:
                return cpu.Registers[p.Number + 4];
            case PlaceKind.Flag:
                return (Flag)p.Number switch
                {
                    Flag.S => cpu.S,
                    Flag.C => cpu.C,
                    Flag.I => cpu.I,
                    _ => cpu.Mode,
                };
            case PlaceKind.Special:
                return (SpecialReg)p.Number switch
                {
                    SpecialReg.Epc => cpu.Epc,
                    SpecialReg.Efl => cpu.Efl,
                    SpecialReg.Ivec => cpu.Ivec,
                    SpecialReg.Cfg => cpu.Cfg,
                    SpecialReg.Cyc => T3.Wrap18(cpu.Cycles),
                    SpecialReg.Cause => cpu.Cause,
                    SpecialReg.Scr0 => cpu.Scratch0,
                    SpecialReg.Scr1 => cpu.Scratch1,
                    _ => cpu.Flags,
                };
            case PlaceKind.Memory:
                int address = p.AddressWith(registers);
                return p.IsTryte ? memory.ReadTryte(address) : memory.ReadWord(address);
            case PlaceKind.Pc:
                return cpu.Pc;
            default:
                return null;
        }
    }

    public static ChangeDto Change(DebugInfo debug, Place p, int[] registers, int? before, int? after)
    {
        return new ChangeDto(KindOf(p), NameOf(debug, p, registers), before, after, AddressOf(p, registers), TritsOf(p));
    }

    private static string KindOf(Place p)
    {
        return p.Kind.ToString().ToLowerInvariant();
    }

    private static int? AddressOf(Place p, int[] registers)
    {
        return p.Kind is PlaceKind.Memory or PlaceKind.Port ? p.AddressWith(registers) : null;
    }

    private static int TritsOf(Place p)
    {
        return p.Kind == PlaceKind.Flag ? 1 : p is { Kind: PlaceKind.Memory, IsTryte: true } ? TryteTrits : WordTrits;
    }

    private static string NameOf(DebugInfo debug, Place p, int[] registers)
    {
        switch (p.Kind)
        {
            case PlaceKind.Register:
                return Disassembler.RegisterName(p.Number);
            case PlaceKind.Flag:
                return (Flag)p.Number switch
                {
                    Flag.S => "sign",
                    Flag.C => "carry",
                    Flag.I => "interrupts",
                    _ => "mode",
                };
            case PlaceKind.Special:
                return Disassembler.SpecialName(p.Number);
            case PlaceKind.Memory:
            {
                int address = p.AddressWith(registers);
                string? symbol = debug.ExactName(address);
                return $"{(p.IsTryte ? "tryte" : "word")} at {address}{(symbol is null ? "" : $" ({symbol})")}";
            }
            case PlaceKind.Port:
            {
                int port = p.AddressWith(registers);
                return $"port {port}, {PortNames.Describe(port)}";
            }
            case PlaceKind.Pc:
                return "PC";
            default:
                return "page guard entry";
        }
    }
}
