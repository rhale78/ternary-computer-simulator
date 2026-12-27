using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Cpu;

public sealed class ControlTableTests
{
    private const int On = 1;
    private const int Off = -1;

    private static IEnumerable<(Op Op, Form Form)> AllCodes()
    {
        for (int op = -40; op <= 40; op++)
        {
            for (int form = -1; form <= 1; form++)
            {
                yield return ((Op)op, (Form)form);
            }
        }
    }

    [Fact]
    public void OnlyListedPairs_AreLegal_AndIllegalOnesHaveNoEffect()
    {
        foreach ((Op op, Form form) in AllCodes())
        {
            ControlWord word = ControlTable.For(op, form);
            bool legal = InstructionSet.IsLegal(op, form);
            Assert.Equal(legal ? Off : On, word.Illegal);
            if (!legal)
            {
                Assert.Equal((Off, Off, 0, Off), (word.WritesRd, word.WritesBase, word.Access, word.SetsFlags));
                Assert.Equal((Off, Off, Off, Off, Off), (word.Jump, word.Ret, word.Br3, word.Djnz, word.Int));
                Assert.Equal((Off, Off, Off, Off), (word.Reti, word.Sei, word.Mts, word.Halt));
            }
        }
    }

    [Fact]
    public void FlagsAreSet_ExactlyByTheInstructionsThatSaySo()
    {
        foreach ((Op op, Form form) in AllCodes().Where(((Op Op, Form Form) c) => InstructionSet.IsLegal(c.Op, c.Form)))
        {
            Assert.Equal(InstructionSet.Get(op).SetsFlags ? On : Off, ControlTable.For(op, form).SetsFlags);
        }
    }

    [Fact]
    public void AluFormR_ReadsRdAndRs_FormIReadsRsAndTheConstant()
    {
        ControlWord register = ControlTable.For(Op.Sub, Form.R);
        Assert.Equal((0, On, Off, On, -1), (register.Port1, register.Uses1, register.Port2, register.Uses2, register.OperandB));
        ControlWord constant = ControlTable.For(Op.Sub, Form.I);
        Assert.Equal((1, On, Off, 0), (constant.Port1, constant.Uses1, constant.Uses2, constant.OperandB));
        Assert.Equal(Off, ControlTable.For(Op.Cmp, Form.L).WritesRd);
    }

    [Fact]
    public void PushAndPop_StepTheBaseRegister()
    {
        ControlWord push = ControlTable.For(Op.Stm, Form.R);
        Assert.Equal((-1, On, Off, -2, 1), (push.Access, push.WritesBase, push.WritesRd, push.Step, push.OperandB));
        Assert.Equal(Off, push.AddressFromA);
        ControlWord pop = ControlTable.For(Op.Ldp, Form.R);
        Assert.Equal((1, On, On, 2, On), (pop.Access, pop.WritesBase, pop.WritesRd, pop.Step, pop.AddressFromA));
        Assert.Equal(-1, ControlTable.For(Op.Ldtm, Form.R).Step);
        Assert.Equal(-1, ControlTable.For(Op.Ldtm, Form.R).Size);
    }

    [Fact]
    public void CallPushes_RetPops_ThroughTheStackPointer()
    {
        ControlWord call = ControlTable.For(Op.Call, Form.L);
        Assert.Equal((-1, On, -1, -2, On, On), (call.Port1, call.Uses1, call.Access, call.Step, call.Call, call.Jump));
        ControlWord ret = ControlTable.For(Op.Ret, Form.R);
        Assert.Equal((-1, 1, 2, On, On, Off), (ret.Port1, ret.Access, ret.Step, ret.AddressFromA, ret.Ret, ret.WritesRd));
    }

    [Fact]
    public void Ports_UseTheirOwnSpace_AndAreNeverTryteSized()
    {
        Assert.Equal((Off, 1, 0), (ControlTable.For(Op.In, Form.I).Memory, ControlTable.For(Op.In, Form.I).Access, ControlTable.For(Op.In, Form.I).Size));
        Assert.Equal(On, ControlTable.For(Op.Ld, Form.I).Memory);
    }

    [Fact]
    public void TheDecoderCircuit_MatchesTheTable_ForEveryCode()
    {
        CircuitSimulator sim = new CircuitSimulator(Design.Elaborate(ControlTable.Circuit()));
        foreach ((Op op, Form form) in AllCodes())
        {
            sim.Set("OP", (int)op);
            sim.Set("FORM", (int)form);
            sim.Settle();
            ControlWord word = ControlTable.For(op, form);
            foreach (ControlSignal signal in ControlTable.Signals)
            {
                int? expected = signal.Read(word);
                if (expected.HasValue)
                {
                    Assert.True(expected.Value == sim.Get(signal.Name), $"{op} {form} {signal.Name}: {expected} but the gates say {sim.Get(signal.Name)}");
                }
            }
        }
    }
}
