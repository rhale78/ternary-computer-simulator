using TernarySim.Isa;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Debugging;

/// <summary>What the stack walker has to know about the machine. Addresses are those of the machine.</summary>
public interface IStackSource
{
    Instruction Decode(int address);

    int ReadWord(int address);

    /// <summary>Where the function around an address starts and where the next one does, or null in unknown memory.</summary>
    (int Start, int End)? FunctionAt(int address);

    /// <summary>Whether some program is known to be there, even without names.</summary>
    bool IsProgram(int address)
    {
        return FunctionAt(address) is not null;
    }
}

/// <summary>One call that has not returned yet.</summary>
/// <param name="Address">PC, or for a caller the address behind its CALL.</param>
/// <param name="Lookup">An address inside the instruction that runs: for a caller that is the CALL.</param>
/// <param name="ReturnSlot">Where the return address stands on the stack. Arguments are above it, local variables below.</param>
/// <param name="FramePointer">FP as this function sees it.</param>
/// <param name="Registers">A to E, X and Y as this function left them, by <see cref="Reg"/>. Null where nobody can know the value.</param>
public sealed record StackFrame(int Address, int Lookup, int ReturnSlot, int FramePointer, IReadOnlyDictionary<Reg, int?> Registers)
{
    /// <summary>Where something is in this frame: an address, or a value that is in no memory; both null if nobody knows.</summary>
    public (int? Address, int? Value) Locate(VariablePlace place, Func<string, int?> find)
    {
        switch (place.Kind)
        {
            case StorageKind.Register:
                return (null, Registers.GetValueOrDefault((Reg)place.Value));
            case StorageKind.Stack:
                return (Core.T3.Wrap18((long)ReturnSlot + place.Value), null);
            case StorageKind.Constant:
                return (null, place.Value);
            case StorageKind.Address:
                return (null, find(place.Name!) + place.Value);
            case StorageKind.Static:
                return (find(place.Name!), null);
            default:
                return (null, null);
        }
    }
}

/// <summary>
/// Finds the calls that led to a place in the program, from the registers and the memory alone, and what X and Y were in each of them.
/// The calling convention lets a function destroy A to E, so those are only known for the function that runs. X and Y belong to the
/// caller: a function that uses them puts them on the stack first, and that is where they are found again.
/// </summary>
public sealed class StackWalker(IStackSource source)
{
    private const int MaxFrames = 200;

    /// <summary>A longer function is not searched for writes to X and Y.</summary>
    private const int MaxFunction = 5000;

    /// <summary>The end of a function is not longer than this many instructions.</summary>
    private const int MaxEpilogue = 8;

    private static readonly Reg[] Kept = [Reg.X, Reg.Y];

    /// <summary>What the start of a function does with the stack.</summary>
    /// <param name="HasFrame">It begins with PUSH FP and MOV FP, SP.</param>
    /// <param name="Saved">For X and Y: the address of the PUSH, and how far below the return address the value is.</param>
    /// <param name="Changed">Registers that are written somewhere, though the start does not save them.</param>
    private sealed record Shape(bool HasFrame, Dictionary<Reg, (int Push, int Below)> Saved, HashSet<Reg> Changed);

    private readonly Dictionary<int, Shape> _shapes = [];

    /// <summary>The function that runs, then its caller, and so on. The program must stay the same between two walks; the stack need not.</summary>
    /// <param name="pc">The next instruction.</param>
    /// <param name="register">The registers of the machine.</param>
    public IEnumerable<StackFrame> Walk(int pc, Func<Reg, int> register)
    {
        int address = pc;
        int lookup = pc;
        int framePointer = register(Reg.FP);
        int stackPointer = register(Reg.SP);
        Dictionary<Reg, int?> registers = [];
        for (Reg r = Reg.Y; r <= Reg.E; r++)
        {
            registers[r] = register(r);
        }
        for (int count = 0; count < MaxFrames; count++)
        {
            bool isTop = count == 0;
            (int Start, int End)? function = source.FunctionAt(lookup);
            Shape? shape = function is { } known ? ShapeOf(known.Start, known.End) : null;
            int returnSlot = framePointer + 2;
            int callerFrame = source.ReadWord(framePointer);
            if (function is not null && WordsAboveReturn(function.Value.Start, address) is int words)
            {
                returnSlot = stackPointer + (2 * words);
                callerFrame = framePointer;
            }
            int returnAddress = source.ReadWord(returnSlot);
            yield return new StackFrame(address, lookup, returnSlot, framePointer, registers);
            // Frames lie higher and higher in memory. Anything else is the end or a stack that is not ours.
            if (returnAddress == 0 || !source.IsProgram(returnAddress) || (!isTop && callerFrame < framePointer))
            {
                yield break;
            }
            registers = CallerRegisters(registers, shape, address, returnSlot);
            framePointer = callerFrame;
            stackPointer = returnSlot + 2;
            address = returnAddress;
            lookup = returnAddress - 1;
        }
    }

    private Dictionary<Reg, int?> CallerRegisters(Dictionary<Reg, int?> registers, Shape? shape, int address, int returnSlot)
    {
        Dictionary<Reg, int?> result = [];
        foreach (Reg r in Kept)
        {
            if (shape is null || shape.Changed.Contains(r))
            {
                result[r] = null;
            }
            else if (shape.Saved.TryGetValue(r, out (int Push, int Below) saved) && address > saved.Push && !IsRestored(r, address))
            {
                result[r] = source.ReadWord(returnSlot - saved.Below);
            }
            else
            {
                result[r] = registers[r];
            }
        }
        return result;
    }

    /// <summary>On the straight way to RET nobody loads the register any more, so it has its old value again.</summary>
    private bool IsRestored(Reg register, int address)
    {
        for (int i = 0; i < MaxEpilogue; i++)
        {
            Instruction instruction = source.Decode(address);
            if (!instruction.IsLegal || (instruction.Op is Op.Ld or Op.Ldp && instruction.Rd == (int)register))
            {
                return false;
            }
            if (instruction.Op == Op.Ret && (Cond)instruction.Rs == Cond.AL)
            {
                return true;
            }
            if (instruction.Op is not (Op.Ld or Op.Ldp or Op.Mov or Op.Add))
            {
                return false;
            }
            address += instruction.Length;
        }
        return false;
    }

    private static bool IsPush(Instruction instruction)
    {
        return instruction.Op == Op.Stm && instruction.Rs == (int)Reg.SP;
    }

    private Shape ShapeOf(int start, int end)
    {
        if (_shapes.TryGetValue(start, out Shape? known))
        {
            return known;
        }
        Dictionary<Reg, (int, int)> saved = [];
        HashSet<Reg> changed = [];
        int at = start;
        int below = 0;
        bool hasFrame = IsPush(source.Decode(start)) && source.Decode(start).Rd == (int)Reg.FP;
        if (hasFrame)
        {
            // PUSH FP and MOV FP, SP are one tryte each.
            at += 2;
            below = 2;
        }
        while (at < end)
        {
            Instruction instruction = source.Decode(at);
            if (IsPush(instruction))
            {
                below += 2;
                saved.TryAdd((Reg)instruction.Rd, (at, below));
            }
            else if (instruction is { Op: Op.Sub, Rd: (int)Reg.SP, Rs: (int)Reg.SP } && instruction.Form != Form.R)
            {
                below += instruction.Imm;
            }
            else
            {
                break;
            }
            at += instruction.Length;
        }
        if (end - start > MaxFunction)
        {
            changed.UnionWith(Kept.Where(r => !saved.ContainsKey(r)));
        }
        else
        {
            for (; at < end; at += Math.Max(1, source.Decode(at).Length))
            {
                foreach (Reg r in Kept)
                {
                    if (!saved.ContainsKey(r) && Writes(source.Decode(at), r))
                    {
                        changed.Add(r);
                    }
                }
            }
        }
        Shape shape = new(hasFrame, saved, changed);
        _shapes[start] = shape;
        return shape;
    }

    private static bool Writes(Instruction instruction, Reg register)
    {
        if (!instruction.IsLegal)
        {
            return false;
        }
        bool isDestination = instruction.Rd == (int)register && instruction.Op is not (Op.St or Op.Stt or Op.Stp or Op.Stm or Op.Sttp or Op.Sttm
            or Op.Sta or Op.Stta or Op.Out or Op.Cmp or Op.Jmp or Op.Call or Op.Ret or Op.Br3 or Op.Int or Op.Mts or Op.Sei or Op.Reti or Op.Hlt or Op.Nop);
        bool steps = instruction.Op is Op.Ldp or Op.Ldm or Op.Ldtp or Op.Ldtm or Op.Stp or Op.Stm or Op.Sttp or Op.Sttm;
        return isDestination || (steps && instruction.Rs == (int)register);
    }

    /// <summary>
    /// How many words lie on the stack below the return address, for the places where FP does not lead to it: at the edges of a function,
    /// and in functions that have no frame, because all their variables are in registers.
    /// </summary>
    /// <returns>Null when the function has its frame, so FP tells everything.</returns>
    private int? WordsAboveReturn(int start, int address)
    {
        if (address - start > MaxFunction)
        {
            return null;
        }
        if (IsPush(source.Decode(start)) && source.Decode(start).Rd == (int)Reg.FP)
        {
            if (address <= start + 1)
            {
                return address - start;
            }
            bool frameGone = source.Decode(address).Op == Op.Ret && IsPop(source.Decode(address - 1)) && source.Decode(address - 1).Rd == (int)Reg.FP;
            return frameGone ? 0 : null;
        }
        int words = 0;
        int saved = 0;
        bool isStart = true;
        for (int at = start; at < address;)
        {
            Instruction instruction = source.Decode(at);
            isStart &= IsPush(instruction);
            if (IsPush(instruction))
            {
                words++;
                saved += isStart ? 1 : 0;
            }
            else if (IsPop(instruction))
            {
                words--;
            }
            else if (instruction is { Op: Op.Add, Rd: (int)Reg.SP, Rs: (int)Reg.SP } && instruction.Form != Form.R)
            {
                // Arguments that are not needed any more.
                words -= instruction.Imm / 2;
            }
            else if (instruction.Op == Op.Ret && (Cond)instruction.Rs == Cond.AL)
            {
                // Code behind a return is reached by a jump, with the registers still saved.
                words = saved;
            }
            at += instruction.IsLegal ? instruction.Length : 1;
        }
        return Math.Max(0, words);
    }

    private static bool IsPop(Instruction instruction)
    {
        return instruction.Op == Op.Ldp && instruction.Rs == (int)Reg.SP;
    }
}
