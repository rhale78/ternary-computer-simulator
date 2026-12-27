using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The change from one engine to the other in every phase of a character, on the whole board.</summary>
public sealed class SerialEdgeTests
{
    private const int Buffer = 20_000;
    private const int Rate = 6;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_hand_over_in_any_cycle_of_a_character_loses_nothing(bool toGates)
    {
        int[] incoming = [4711, -9841, 0, 13];
        Parallel.For(0, 14 * Rate, new ParallelOptions { MaxDegreeOfParallelism = 3 }, (int moment) =>
        {
            Computer computer = SerialShadow.Create(Talker(), Computer.AllFeatures, 2);
            computer.Serial.Cable.Plug = SerialPlug.Cable;
            GateEngine gates = new GateEngine(computer, new CpuOptions());
            FastEngine fast = new FastEngine(computer);
            void OnGates(long cycles)
            {
                gates.Run(cycles);
                Assert.True(gates.Store());
            }
            // Until the program has set the rate: the far end speaks at the rate of this side.
            fast.Run(100);
            foreach (int tryte in incoming)
            {
                computer.Serial.Cable.Receive(tryte);
            }
            if (toGates)
            {
                fast.Run(50 + moment);
                OnGates(200);
                fast.Run(3000);
            }
            else
            {
                OnGates(50 + moment);
                fast.Run(200);
                OnGates(1);
                fast.Run(3000);
            }
            Assert.Equal(incoming, Enumerable.Range(0, 4).Select((int i) => (int)computer.Memory.Ram[Buffer + i + MemorySystem.RamMax]));
            Assert.Equal([101, 102, 103, 104], Sent(computer));
            Assert.Equal(0, computer.Serial.Cable.Damaged);
            Assert.Equal(0, computer.ReadPort(94));
        });
    }

    [Fact]
    public void The_reset_button_makes_the_chip_forget_what_was_on_its_way()
    {
        Computer computer = SerialShadow.Create(Talker(), Computer.AllFeatures, 2);
        computer.Serial.Cable.Plug = SerialPlug.Cable;
        GateEngine gates = new GateEngine(computer, new CpuOptions());
        gates.Run(200);
        for (int i = 0; i < 9; i++)
        {
            computer.Serial.Cable.Receive(5);
        }
        gates.Run(20);
        gates.Reset();
        Assert.Equal(0, computer.Serial.Cable.Waiting);
        Assert.Equal(0, computer.Serial.Cable.Level);
        Assert.True(gates.Store());
        SerialState state = computer.Serial.State;
        Assert.Equal((81, 0, 0, false), (state.Rate, state.SendTrits, state.Count, state.HoldFull));
    }

    /// <summary>Sends 101..104 and stores the four trytes that come, asking STATUS all the time.</summary>
    private static TestMemory Talker()
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.Mov(Reg.A, Rate).I(Op.Out, Reg.A, Reg.A, 92);
        w.L(Op.Mov, Reg.X, Reg.A, Buffer).Mov(Reg.D, 101).Mov(Reg.E, 4).Label("again");
        w.I(Op.In, Reg.B, Reg.A, 91);
        // Something waits when the lowest two trits are not 0.
        w.R(Op.Mov, Reg.C, Reg.B).I(Op.Shr, Reg.C, Reg.C, 2).I(Op.Shl, Reg.C, Reg.C, 2).R(Op.Cmp, Reg.B, Reg.C).To("no_tryte", Op.Jmp, Cond.EQ);
        w.I(Op.In, Reg.A, Reg.A, 90).R(Op.Sttp, Reg.A, Reg.X);
        w.Label("no_tryte").I(Op.Cmp, Reg.E, Reg.E, 0).To("again", Op.Jmp, Cond.EQ);
        // The holding register is full when trit 2 is -, so the rest above the sense trit is one less.
        w.I(Op.Shr, Reg.C, Reg.B, 2).I(Op.Cmp, Reg.C, Reg.C, 2).To("again", Op.Jmp, Cond.EQ);
        w.I(Op.Out, Reg.D, Reg.A, 90).I(Op.Add, Reg.D, Reg.D, 1).I(Op.Add, Reg.E, Reg.E, -1).To("again", Op.Jmp, Cond.AL);
        w.Finish();
        return image;
    }

    private static List<int> Sent(Computer computer)
    {
        List<int> sent = [];
        while (computer.Serial.Cable.TryTakeSent(out short tryte))
        {
            sent.Add(tryte);
        }
        return sent;
    }
}
