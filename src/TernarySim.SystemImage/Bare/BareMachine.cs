using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.SystemImage.Bare;

/// <summary>Puts a program into a machine that has nothing else in it.</summary>
public static class BareMachine
{
    /// <summary>Vectors of the traps that an instruction can cause. Without a handler of the program nothing sensible stands there.</summary>
    public const int TrapVectors = 6;

    /// <summary>
    /// Empties RAM and video memory, resets the processor and all devices, loads the program and stands before its first instruction: mode -,
    /// interrupts held off, no page guard, no vectors, caches empty, SP at <see cref="BareProgram.Stack"/>.
    /// </summary>
    public static void Load(Computer computer, BareProgram program)
    {
        Clear(computer);
        foreach (BarePiece piece in program.Pieces)
        {
            computer.Memory.WriteBlock(piece.Address, piece.Trytes);
        }
        computer.Memory.ArraysChanged();
        computer.Reset();
        computer.Cpu.Pc = program.Start;
        computer.Cpu.Registers[(int)Reg.SP + 4] = program.Stack;
    }

    /// <summary>All of RAM and video memory is 0, as good as new.</summary>
    public static void Clear(Computer computer)
    {
        Array.Clear(computer.Memory.Ram);
        Array.Clear(computer.Memory.Vram);
        computer.Memory.ClearUpper();
        computer.Memory.ArraysChanged();
    }

    /// <summary>Where the processor goes after a trap when the program has not said where its handlers are.</summary>
    public static bool IsTrapVector(int address)
    {
        return address < 0 && address >= -9 * TrapVectors && address % 9 == 0;
    }

    /// <summary>What a trap means for somebody whose program has no handler for it.</summary>
    public static string ExplainTrap(int cause, string place)
    {
        // The upper trits of CAUSE hold a page. The vector is in the lowest four.
        int vector = cause - (81 * (int)Math.Round(cause / 81.0));
        string what = vector switch
        {
            -1 => "There is no instruction",
            -2 => "A division by zero",
            -3 => "An instruction that only the kernel may use",
            -4 => "An access to a page without an entry in the page guard",
            -5 => "A store to a page that is read only",
            -6 => "An instruction in a page without an entry in the page guard",
            _ => $"Trap {vector}",
        };
        string advice = vector == -1 ? " End a program with HLT." : "";
        return $"{what} at {place}, and the bare machine has no handler for it.{advice}";
    }
}
