using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Server.Debug;

namespace TernarySim.Server.Machine;

/// <summary>
/// The end condition of a step that takes more than one instruction. It is checked after every instruction. Interrupts
/// and other processes run in between, so each check makes sure that the same stack is in use.
/// </summary>
public sealed class StepGoal
{
    /// <summary>A return cannot move SP further than this within one stack: the return address and the kernel's own stack size.</summary>
    private const int MaxStack = 6561;

    /// <summary>PUSH FP; MOV FP, SP; SUB SP, SP, n: while PC is in there the frame is not yet complete.</summary>
    private const int PrologueLength = 5;

    private readonly Func<bool> _reached;

    private StepGoal(string text, Func<bool> reached)
    {
        Text = text;
        _reached = reached;
    }

    public string Text { get; }

    public bool Reached => _reached();

    /// <summary>One instruction, but a call or system call as a whole. Null when a single step is all it takes.</summary>
    public static StepGoal? Over(Computer computer, DebugInfo debug)
    {
        CpuState cpu = computer.Cpu;
        Instruction instruction = debug.Decode(cpu.Pc);
        if (instruction.Op is not (Op.Call or Op.Int))
        {
            return null;
        }
        int next = T3.Wrap18((long)cpu.Pc + instruction.Length);
        int stack = StackPointer(cpu);
        return new StepGoal("Stepped over " + debug.Disassemble(cpu.Pc), () => cpu.Pc == next && StackPointer(cpu) == stack);
    }

    /// <summary>Until the present function has returned to its caller.</summary>
    public static StepGoal Out(Computer computer, DebugInfo debug)
    {
        CpuState cpu = computer.Cpu;
        int start = StackPointer(cpu);
        int? expected = debug.ReturnAddress();
        // Without a known caller, the first RET that leaves this stack higher than it was does it.
        int previous = cpu.Pc;
        int previousStack = start;
        return new StepGoal("Returned from the function", () =>
        {
            int stack = StackPointer(cpu);
            bool returned = stack == previousStack + 2 && debug.Decode(previous).Op == Op.Ret;
            previous = cpu.Pc;
            previousStack = stack;
            return returned && stack > start && stack <= start + MaxStack && (expected is null || cpu.Pc == expected);
        });
    }

    /// <summary>Until another source line begins in the same or a calling function. Null without source lines.</summary>
    public static StepGoal? Line(Computer computer, DebugInfo debug)
    {
        CpuState cpu = computer.Cpu;
        ProgramImage? image = debug.At(cpu.Pc);
        (string File, int Line)? start = image?.LineAt(cpu.Pc);
        if (start is null)
        {
            return null;
        }
        int stack = StackPointer(cpu);
        int function = image!.FunctionAt(cpu.Pc)?.Offset ?? int.MinValue;
        bool inPrologue = cpu.Pc - (long)image.Base - function < PrologueLength;
        return new StepGoal("Next line", () =>
        {
            int pc = cpu.Pc;
            if (!image.Contains(pc) || !image.StartsLine(pc))
            {
                return false;
            }
            int now = StackPointer(cpu);
            bool sameOrCaller = (now >= stack && now <= stack + MaxStack)
                || (inPrologue && now > stack - MaxStack && (image.FunctionAt(pc)?.Offset ?? int.MinValue) == function);
            return sameOrCaller && image.LineAt(pc) != start;
        });
    }

    /// <summary>Until any other source line of the same program begins, also inside a called function. Null without source lines.</summary>
    public static StepGoal? Into(Computer computer, DebugInfo debug)
    {
        CpuState cpu = computer.Cpu;
        ProgramImage? image = debug.At(cpu.Pc);
        (string File, int Line)? start = image?.LineAt(cpu.Pc);
        if (start is null)
        {
            return null;
        }
        int stack = StackPointer(cpu);
        return new StepGoal("Next line", () =>
            image!.Contains(cpu.Pc) && image.StartsLine(cpu.Pc) && Math.Abs((long)StackPointer(cpu) - stack) <= MaxStack && image.LineAt(cpu.Pc) != start);
    }

    private static int StackPointer(CpuState cpu)
    {
        return cpu.Registers[(int)Reg.SP + 4];
    }
}
