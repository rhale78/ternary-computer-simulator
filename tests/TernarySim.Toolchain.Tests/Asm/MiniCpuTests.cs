using TernarySim.Isa;

namespace TernarySim.Toolchain.Tests.Asm;

public sealed class MiniCpuTests
{
    private static MiniCpu With(params Instruction[] program)
    {
        MiniCpu cpu = new(5000);
        short[] trytes = new short[3];
        int address = -1000;
        foreach (Instruction instruction in program)
        {
            int length = instruction.Encode(trytes);
            for (int i = 0; i < length; i++)
            {
                cpu.WriteTryte(address++, trytes[i]);
            }
        }
        cpu.Pc = -1000;
        cpu[Reg.SP] = 4000;
        return cpu;
    }

    [Fact]
    public void Runs_a_loop_at_a_negative_address()
    {
        MiniCpu cpu = With(
            new Instruction(Op.Mov, Form.I, (int)Reg.B, 0, 10),
            new Instruction(Op.Add, Form.R, (int)Reg.A, (int)Reg.B, 0),
            new Instruction(Op.Djnz, Form.I, (int)Reg.B, 0, -3),
            new Instruction(Op.Hlt, Form.R, 0, 0, 0));
        cpu.Run();
        Assert.Equal(55, cpu[Reg.A]);
    }

    [Fact]
    public void Push_and_pop_through_the_same_register_follow_the_contract()
    {
        MiniCpu cpu = With(
            new Instruction(Op.Stm, Form.R, (int)Reg.SP, (int)Reg.SP, 0),
            new Instruction(Op.Ldp, Form.R, (int)Reg.SP, (int)Reg.SP, 0),
            new Instruction(Op.Hlt, Form.R, 0, 0, 0));
        cpu.Run();
        Assert.Equal(4000, cpu[Reg.SP]);
        Assert.Equal(4000, cpu.ReadWord(3998));
    }

    [Fact]
    public void Failure_shows_registers_and_the_last_instructions()
    {
        MiniCpu cpu = With(
            new Instruction(Op.Mov, Form.I, (int)Reg.A, 0, 7),
            new Instruction(Op.Div, Form.R, (int)Reg.A, (int)Reg.B, 0));
        MiniCpuException error = Assert.Throws<MiniCpuException>(() => cpu.Run());
        Assert.Contains("division by zero", error.Message);
        Assert.Contains("A=7", error.Message);
        Assert.Contains("DIV A, B", error.Message);
    }
}
