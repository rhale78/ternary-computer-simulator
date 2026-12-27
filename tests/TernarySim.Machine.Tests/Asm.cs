using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>A tiny program writer, so these tests do not depend on the assembler.</summary>
internal sealed class Asm
{
    public const int A = 0;
    public const int B = 1;
    public const int C = 2;
    public const int D = 3;
    public const int E = 4;
    public const int X = -1;
    public const int Y = -2;
    public const int FP = -3;
    public const int SP = -4;

    private readonly MemorySystem _memory;

    public Asm(MemorySystem memory, int start)
    {
        _memory = memory;
        Here = start;
    }

    public int Here { get; private set; }

    public Asm R(Op op, int rd = 0, int rs = 0)
    {
        return Put(new Instruction(op, Form.R, rd, rs, 0));
    }

    public Asm I(Op op, int rd, int rs, int imm)
    {
        return Put(new Instruction(op, Form.I, rd, rs, imm));
    }

    public Asm L(Op op, int rd, int rs, int imm)
    {
        return Put(new Instruction(op, Form.L, rd, rs, imm));
    }

    /// <summary>A form I jump to a known address.</summary>
    public Asm Jump(Op op, Cond cond, int target, int rd = 0)
    {
        return I(op, rd, (int)cond, target - Here - 2);
    }

    public Asm Put(Instruction instruction)
    {
        Span<short> trytes = stackalloc short[3];
        int length = instruction.Encode(trytes);
        _memory.WriteBlock(Here, trytes[..length]);
        Here += length;
        return this;
    }

    public static Computer NewComputer(int cfg = 0, int waits = 2, ISectorStore? disk = null, TimeProvider? time = null, IHostFiles? files = null)
    {
        Computer computer = new(new ComputerOptions
        {
            Disk = disk,
            HostFiles = files,
            Time = time ?? new FakeTime(),
            WaitStates = waits,
            Switches = cfg,
            RandomSeed = 7,
        });
        computer.Cpu.Registers[0] = 700000;
        computer.Cpu.Pc = 1000;
        computer.Cpu.Ivec = -729000;
        return computer;
    }

    /// <summary>
    /// Lets time pass for the devices like a processor that sleeps: whoever asks for the bus gets it with the next clock edge. Goes on to the end of a
    /// burst, so it can take a little longer than asked.
    /// </summary>
    /// <returns>Cycles that have passed.</returns>
    public static long Pass(Computer computer, long cycles)
    {
        long passed = 0;
        while (passed < cycles)
        {
            long hold = computer.CyclesUntilHold;
            if (hold > 0)
            {
                long step = Math.Min(hold, cycles - passed);
                computer.Advance(step);
                passed += step;
                continue;
            }
            computer.IsLent = true;
            while (computer.IsBusWanted)
            {
                computer.Advance(1);
                long burst = computer.GrantBus();
                computer.Advance(burst);
                passed += 1 + burst;
            }
            computer.IsLent = false;
        }
        return passed;
    }

    /// <summary>Lets time pass until no chip moves memory any more.</summary>
    public static long PassTransfers(Computer computer)
    {
        long passed = 0;
        while (computer.IsMasterBusy)
        {
            passed += Pass(computer, 1);
        }
        return passed;
    }
}

internal sealed class FakeTime : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 24, 13, 5, 9, TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override DateTimeOffset GetUtcNow()
    {
        return Now;
    }

    public override long GetTimestamp()
    {
        return Now.UtcTicks;
    }
}
