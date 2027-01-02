using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Isa.Tests;

public sealed class IsaTests
{
    [Fact]
    public void EveryLegalInstruction_RoundTripsThroughItsEncoding()
    {
        int checkedCount = 0;
        foreach (OpInfo info in InstructionSet.All)
        {
            foreach (Form form in Enum.GetValues<Form>())
            {
                if (!info.Allows(form))
                {
                    continue;
                }
                for (int rd = -4; rd <= 4; rd++)
                {
                    for (int rs = -4; rs <= 4; rs++)
                    {
                        int imm = form == Form.R ? 0 : form == Form.I ? -9000 + rd : 193710000 - rs;
                        Instruction original = new Instruction(info.Op, form, rd, rs, imm);
                        Span<short> trytes = stackalloc short[3];
                        int length = original.Encode(trytes);
                        Assert.Equal(2 + (int)form, length);
                        Instruction decoded = Instruction.Decode(trytes[0], trytes[1], trytes[2]);
                        Assert.Equal(original, decoded);
                        checkedCount++;
                    }
                }
            }
        }
        Assert.True(checkedCount > 5000);
    }

    [Fact]
    public void ATryteOfZero_IsAnIllegalInstruction()
    {
        Instruction decoded = Instruction.Decode(0, 0, 0);
        Assert.Equal(Op.Ill, decoded.Op);
        Assert.False(decoded.IsLegal);
    }

    [Fact]
    public void EveryTryteDecodes_AndUnlistedPairsAreIllegal()
    {
        int legal = 0;
        for (int tryte = -T3.TryteMax; tryte <= T3.TryteMax; tryte++)
        {
            Instruction decoded = Instruction.Decode((short)tryte, 0, 0);
            Assert.InRange(decoded.Length, 1, 3);
            if (decoded.IsLegal)
            {
                legal++;
            }
        }
        int expected = InstructionSet.All.Where((OpInfo i) => i.Op != Op.Ill)
            .Sum((OpInfo i) => Enum.GetValues<Form>().Count((Form f) => i.Allows(f))) * 81;
        Assert.Equal(expected, legal);
    }

    [Theory]
    [InlineData(Cond.AL, 0, 0, true)]
    [InlineData(Cond.LT, -1, 0, true)]
    [InlineData(Cond.LT, 0, 0, false)]
    [InlineData(Cond.EQ, 0, 1, true)]
    [InlineData(Cond.GT, 1, 0, true)]
    [InlineData(Cond.GE, -1, 0, false)]
    [InlineData(Cond.GE, 0, 0, true)]
    [InlineData(Cond.NE, 0, 0, false)]
    [InlineData(Cond.LE, 1, 0, false)]
    [InlineData(Cond.CS, 0, -1, true)]
    [InlineData(Cond.CC, 0, 0, true)]
    [InlineData(Cond.CC, 0, 1, false)]
    public void Conditions_FollowTheTable(Cond cond, int s, int c, bool expected)
    {
        Assert.Equal(expected, Semantics.Holds(cond, s, c));
    }

    [Theory]
    [InlineData(Op.Add, 5, 7, 0, 12, 1, 0)]
    [InlineData(Op.Add, 193710244, 1, 0, -193710244, 1, 1)]
    [InlineData(Op.Sub, -193710244, 1, 0, 193710244, -1, -1)]
    [InlineData(Op.Adc, 1, 1, 1, 3, 1, 0)]
    [InlineData(Op.Sbb, 5, 3, -1, 1, 1, 0)]
    [InlineData(Op.Mul, 20000, 20000, 0, 12579511, 1, 1)]
    [InlineData(Op.Mulh, 20000, 20000, 0, 1, 1, 0)]
    [InlineData(Op.Div, -7, 2, 0, -3, -1, 0)]
    [InlineData(Op.Mod, -7, 2, 0, -1, -1, 0)]
    [InlineData(Op.Neg, 0, 9, 0, -9, -1, 0)]
    [InlineData(Op.Abs, 0, -9, 0, 9, 1, 0)]
    [InlineData(Op.Sgn, 0, -9, 0, -1, -1, 0)]
    [InlineData(Op.Shl, 4, 2, 0, 36, 1, 0)]
    [InlineData(Op.Shr, 5, 1, 0, 2, 1, 0)]
    [InlineData(Op.Msk, 5, 1, 0, -1, -1, 0)]
    [InlineData(Op.Dot, 193710244, 193710244, 0, 18, 1, 0)]
    [InlineData(Op.Dot, 193710244, -193710244, 1, -18, -1, 0)]
    [InlineData(Op.Dot, 13, 11, 0, 1, 1, 0)] // +++ times ++-
    [InlineData(Op.Dot, 8, 9841, -1, 0, 0, 0)] // +0- has as many + as -
    [InlineData(Op.Daa, 0, 12, 1, 29, 1, 0)] // 7 + 5 leaves 12 in one place; 1 and 2 are 27 + 2
    [InlineData(Op.Daa, 0, -12, -1, -29, -1, 0)]
    [InlineData(Op.Daa, 0, 12, 0, 0, 0, 0)]
    [InlineData(Op.Das, 0, 25, 1, 8, 1, 0)] // 10 - 2
    public void Alu_ComputesResultAndFlags(Op op, int a, int src, int flag, int result, int s, int c)
    {
        AluResult actual = Semantics.Alu(op, a, src, flag, flag);
        Assert.Equal(new AluResult(result, s, c, false), actual);
    }

    /// <summary>The pair of the two halves: what goes to rd, what goes to rs, and the flags of the latter.</summary>
    [Theory]
    [InlineData(Op.Mulw, 20000, 20000, 12579511, 1, 1)]
    [InlineData(Op.Mulw, -7, 6, -42, 0, 0)]
    [InlineData(Op.Mulw, 193710244, -193710244, 96855122, -96855122, -1)]
    [InlineData(Op.Divm, 1234, 10, 123, 4, 1)]
    [InlineData(Op.Divm, -7, 2, -3, -1, -1)]
    [InlineData(Op.Divm, 9, -3, -3, 0, 0)]
    public void Pair_GivesBothHalves(Op op, int rs, int rd, int newRd, int newRs, int s)
    {
        Assert.Equal((newRd, new AluResult(newRs, s, 0, false)), Semantics.Pair(op, rs, rd));
    }

    [Fact]
    public void Pair_KnowsADivisionByZero()
    {
        Assert.True(Semantics.Pair(Op.Divm, 5, 0).Second.DivideByZero);
    }

    [Theory]
    [InlineData(Op.Div)]
    [InlineData(Op.Mod)]
    public void DividingByZero_IsReported(Op op)
    {
        Assert.True(Semantics.Alu(op, 5, 0, 0, 0).DivideByZero);
    }

    [Fact]
    public void Comparison_IsRightEvenWhenTheSubtractionOverflows()
    {
        AluResult result = Semantics.Alu(Op.Cmp, T3.WordMax, -T3.WordMax, 0, 0);
        Assert.Equal(1, result.S);
        Assert.NotEqual(0, result.C);
    }

    [Theory]
    [InlineData(Op.Mov, Form.I, 0, 0, 42, "MOV A, 42")]
    [InlineData(Op.Add, Form.R, 0, 1, 0, "ADD A, B")]
    [InlineData(Op.Add, Form.I, -1, -3, -6, "ADD X, FP, -6")]
    [InlineData(Op.Cmp, Form.I, 0, 2, 5, "CMP C, 5")]
    [InlineData(Op.Ld, Form.I, 0, -3, 4, "LD A, [FP+4]")]
    [InlineData(Op.Stt, Form.R, 1, -1, 0, "STT [X], B")]
    [InlineData(Op.Stm, Form.R, 0, -4, 0, "PUSH A")]
    [InlineData(Op.Ldp, Form.R, 0, -4, 0, "POP A")]
    [InlineData(Op.Ldtp, Form.R, 0, -1, 0, "LDT A, [X]+")]
    [InlineData(Op.Sttm, Form.R, 0, -2, 0, "STT -[Y], A")]
    [InlineData(Op.Ret, Form.R, 0, 0, 0, "RET")]
    [InlineData(Op.Set, Form.R, 0, 2, 0, "SETLT A")]
    [InlineData(Op.Sei, Form.R, 0, 1, 0, "EI")]
    [InlineData(Op.Out, Form.I, 0, 0, 99, "OUT 99, A")]
    [InlineData(Op.Mfs, Form.R, 0, 1, 0, "MFS A, EPC")]
    public void Disassembler_PrintsReadableText(Op op, Form form, int rd, int rs, int imm, string expected)
    {
        Assert.Equal(expected, Disassembler.Format(new Instruction(op, form, rd, rs, imm), 100));
    }

    [Fact]
    public void Disassembler_PrintsBranchTargetsAsAddressesOrSymbols()
    {
        Instruction jump = new Instruction(Op.Jmp, Form.I, 0, (int)Cond.EQ, 8);
        Assert.Equal("JEQ 110", Disassembler.Format(jump, 100));
        Assert.Equal("JEQ loop", Disassembler.Format(jump, 100, (int address) => address == 110 ? "loop" : null));
        Instruction three = new Instruction(Op.Br3, Form.L, 0, 0, T3.Join(-3, 7));
        Assert.Equal("BR3 100, 110", Disassembler.Format(three, 100));
    }
}
