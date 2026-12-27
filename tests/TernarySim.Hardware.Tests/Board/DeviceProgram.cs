using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>Writes programs that keep every device of the board busy, with all interrupts on.</summary>
internal sealed class DeviceProgram
{
    private const int Vectors = 72_900;
    private const int Counters = 5000;
    private const int DiskFlag = Counters + 20;
    private const int Buffer = 20_000;

    private readonly TestMemory _memory = new TestMemory();
    private readonly ProgramWriter _writer;
    private readonly Random _random;
    private int _labels;

    private DeviceProgram(int seed)
    {
        _random = new Random(seed);
        _writer = new ProgramWriter(_memory);
    }

    public static TestMemory Create(int seed, int length)
    {
        DeviceProgram program = new DeviceProgram(seed);
        program.Write(length);
        return program._memory;
    }

    /// <summary>Sorts and sums a table again and again, with a call in the inner loop.</summary>
    public static TestMemory CreateEndless()
    {
        DeviceProgram program = new DeviceProgram(1);
        ProgramWriter w = program._writer;
        w.Mov(Reg.SP, 60_000).Mov(Reg.C, 1);
        w.Label("again").Mov(Reg.X, 3000).Mov(Reg.FP, 100).Label("next");
        w.R(Op.Ld, Reg.A, Reg.X).I(Op.Ld, Reg.B, Reg.X, 2).R(Op.Cmp, Reg.A, Reg.B).To("sorted", Op.Jmp, Cond.LE);
        w.I(Op.St, Reg.A, Reg.X, 2).R(Op.St, Reg.B, Reg.X).Label("sorted").To("mix", Op.Call).R(Op.Add, Reg.D, Reg.A).I(Op.Add, Reg.X, Reg.X, 2);
        w.To("next", Op.Djnz, Cond.AL, Form.I, Reg.FP).L(Op.Sta, Reg.C, Reg.A, 3000).To("again");
        w.Label("mix").I(Op.Mul, Reg.C, Reg.C, 41).I(Op.Add, Reg.C, Reg.C, 7).R(Op.Ret);
        w.Finish();
        return program._memory;
    }

    /// <summary>Loads and stores of every size around the borders of all regions.</summary>
    public static TestMemory CreateBorderWalk()
    {
        DeviceProgram program = new DeviceProgram(1);
        ProgramWriter w = program._writer;
        w.Mov(Reg.SP, 60_000).Mov(Reg.C, 1);
        int[] borders =
        [
            -MemorySystem.RamMax, MemorySystem.RamMax, 0, MemorySystem.VramCentre - MemorySystem.VramMax, MemorySystem.VramCentre + MemorySystem.VramMax,
            MemorySystem.RomCentre - MemorySystem.RomMax, MemorySystem.RomCentre + MemorySystem.RomMax, T3.WordMax, 4_782_969, -4_782_969 + 7,
        ];
        foreach (int border in borders)
        {
            string top = program.NewLabel();
            w.L(Op.Mov, Reg.X, Reg.A, T3.Wrap18(border - 4L)).Mov(Reg.FP, 8).Label(top);
            w.L(Op.Add, Reg.C, Reg.C, 12_345_679).R(Op.St, Reg.C, Reg.X).R(Op.Ld, Reg.A, Reg.X).I(Op.Ld, Reg.B, Reg.X, -1).I(Op.Ld, Reg.D, Reg.X, 1);
            w.R(Op.Add, Reg.C, Reg.A).I(Op.Stt, Reg.C, Reg.X, 1).R(Op.Ldt, Reg.E, Reg.X).I(Op.Ldt, Reg.A, Reg.X, 1).R(Op.Add, Reg.C, Reg.E);
            w.I(Op.Add, Reg.X, Reg.X, 1).To(top, Op.Djnz, Cond.AL, Form.I, Reg.FP);
        }
        w.R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        w.Finish();
        return program._memory;
    }

    private void Write(int length)
    {
        _writer.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        Out(19, _random.Next(120, 900));
        Out(20, 1);
        Out(10, 121);
        _writer.R(Op.Sei, Reg.A, (Reg)1);
        for (int i = 0; i < length; i++)
        {
            Piece();
        }
        _writer.R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        Handlers();
        _writer.Finish();
    }

    private void Piece()
    {
        switch (_random.Next(12))
        {
            case 0:
                Disk(polled: true);
                break;
            case 1:
                Disk(polled: false);
                break;
            case 2:
                Out(_random.Next(54, 58), _random.Next(-3, 60));
                break;
            case 3:
                _writer.R(Op.Sei, Reg.A, (Reg)1).Halt();
                break;
            case 4 or 5:
                Video();
                break;
            case 6:
                _writer.I(Op.In, Reg.B, Reg.A, 101).R(Op.Add, Reg.C, Reg.B).I(Op.In, Reg.B, Reg.A, 101).R(Op.Xor, Reg.C, Reg.B);
                break;
            case 7:
                Host();
                break;
            case 8:
                Out(19, _random.Next(100, 900));
                if (_random.Next(2) == 0)
                {
                    Out(20, 1);
                }
                break;
            case 9:
                Out(_random.Next(81, 85), _random.Next(-1, 14));
                _writer.I(Op.In, Reg.D, Reg.A, _random.Next(69, 85)).R(Op.Add, Reg.C, Reg.D);
                break;
            case 10:
                Out(145, _random.Next(-T3.WordMax, T3.WordMax + 1));
                Out(146, _random.Next(-T3.WordMax, T3.WordMax + 1));
                Out(144, _random.Next(-4, 5) + (9 * _random.Next(2)));
                for (int i = _random.Next(20); i > 0; i--)
                {
                    _writer.I(Op.In, Reg.D, Reg.A, _random.Next(144, 149)).R(Op.Sub, Reg.C, Reg.D);
                }
                break;
            default:
                // Reads with and without waiting, right behind each other.
                foreach (int port in new[] { 28, 36, 39, 9, 18, 11 })
                {
                    _writer.I(Op.In, Reg.D, Reg.A, port).R(Op.Sub, Reg.C, Reg.D);
                }
                break;
        }
    }

    private void Disk(bool polled)
    {
        string wait = NewLabel();
        int count = _random.Next(1, 3);
        _writer.Mov(Reg.A, 0).L(Op.Sta, Reg.A, Reg.A, DiskFlag);
        int command = _random.Next(6) switch { 0 => 3, 1 or 2 => 2, _ => 1 };
        Out(55, _random.Next(0, 38));
        Out(56, command == 3 ? _random.Next(0, 38) : Buffer + _random.Next(0, 3000));
        Out(57, count);
        Out(54, command);
        if (polled)
        {
            _writer.Label(wait).I(Op.In, Reg.A, Reg.A, 58).I(Op.Cmp, Reg.A, Reg.A, 1).To(wait, Op.Jmp, Cond.EQ);
        }
        else
        {
            _writer.Label(wait).R(Op.Sei, Reg.A, (Reg)1).L(Op.Lda, Reg.A, Reg.A, DiskFlag).I(Op.Cmp, Reg.A, Reg.A, 0).To(wait, Op.Jmp, Cond.EQ);
        }

        // The buffer was in the cache if an earlier round has read it.
        string sum = NewLabel();
        _writer.L(Op.Mov, Reg.X, Reg.A, Buffer + _random.Next(0, 4000)).Mov(Reg.FP, 12).Label(sum);
        _writer.R(Op.Ldp, Reg.B, Reg.X).R(Op.Add, Reg.C, Reg.B).I(Op.St, Reg.C, Reg.X, 40).To(sum, Op.Djnz, Cond.AL, Form.I, Reg.FP);
    }

    /// <summary>A host request writes the result and a buffer into RAM. Both are read just before and right after it.</summary>
    private void Host()
    {
        const int Block = 12_000;
        const int Text = 12_100;
        int[] words = [_random.Next(-1, 17), 1, Text, _random.Next(1, 60), Text + 100, 0];
        for (int i = 0; i < words.Length; i++)
        {
            _writer.L(Op.Mov, Reg.A, Reg.A, words[i]).L(Op.Sta, Reg.A, Reg.A, Block + (2 * i));
        }
        Out(64, Block);
        _writer.Mov(Reg.A, 1).L(Op.Lda, Reg.B, Reg.A, Text + 4).L(Op.Lda, Reg.D, Reg.A, Block + 10).R(Op.Add, Reg.C, Reg.B);
        _writer.I(Op.Out, Reg.A, Reg.A, 63).L(Op.Lda, Reg.B, Reg.A, Text + 4).L(Op.Lda, Reg.D, Reg.A, Block + 10).R(Op.Add, Reg.C, Reg.B).R(Op.Add, Reg.C, Reg.D);
    }

    private void Video()
    {
        string cells = NewLabel();
        Out(_random.Next(42, 49), _random.Next(-13, 14));
        _writer.L(Op.Mov, Reg.Y, Reg.A, MemorySystem.VramCentre + _random.Next(-3000, 3000)).Mov(Reg.FP, _random.Next(3, 20)).Label(cells);
        _writer.R(Op.Stp, Reg.C, Reg.Y).R(Op.Sttp, Reg.FP, Reg.Y).I(Op.Ld, Reg.E, Reg.Y, -2).R(Op.Add, Reg.C, Reg.E).I(Op.Swp, Reg.C, Reg.Y, -4).To(cells, Op.Djnz, Cond.AL, Form.I, Reg.FP);
    }

    /// <summary>One handler per line. They count, and they take all there is from the devices that hold their line.</summary>
    private void Handlers()
    {
        for (int line = 0; line < 5; line++)
        {
            _writer.Label("line" + line).R(Op.Stm, Reg.A, Reg.SP).R(Op.Stm, Reg.B, Reg.SP);
            if (line == 1)
            {
                _writer.Label("keys").I(Op.In, Reg.B, Reg.A, 27).L(Op.Lda, Reg.A, Reg.A, Counters + 30).R(Op.Add, Reg.A, Reg.B).L(Op.Sta, Reg.A, Reg.A, Counters + 30);
                _writer.I(Op.Cmp, Reg.A, Reg.B, 0).To("keys", Op.Jmp, Cond.NE);
            }
            else if (line == 2)
            {
                _writer.Mov(Reg.A, 1).L(Op.Sta, Reg.A, Reg.A, DiskFlag);
            }
            else if (line == 3)
            {
                _writer.I(Op.In, Reg.B, Reg.A, 40).I(Op.In, Reg.A, Reg.A, 38).R(Op.Add, Reg.B, Reg.A).L(Op.Sta, Reg.B, Reg.A, Counters + 40);
            }
            Out(9, (int)Math.Pow(3, line));
            _writer.L(Op.Lda, Reg.A, Reg.A, Counters + (2 * line)).I(Op.Add, Reg.A, Reg.A, 1).L(Op.Sta, Reg.A, Reg.A, Counters + (2 * line));
            _writer.R(Op.Ldp, Reg.B, Reg.SP).R(Op.Ldp, Reg.A, Reg.SP).R(Op.Reti);
        }
        for (int line = 0; line < 5; line++)
        {
            _writer.At(Vectors + (9 * (-10 - line))).To("line" + line, Op.Jmp, Cond.AL, Form.L);
        }
    }

    private void Out(int port, int value)
    {
        _writer.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
    }

    private string NewLabel()
    {
        return "device" + _labels++;
    }
}
