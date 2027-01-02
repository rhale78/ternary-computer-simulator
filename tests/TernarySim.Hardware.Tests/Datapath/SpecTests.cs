using TernarySim.Circuits;
using TernarySim.Hardware.Datapath;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Datapath;

/// <summary>Checks written from docs/spec/01-isa.md and 05-circuits.md alone, against <see cref="WordOracle"/>.</summary>
public sealed class SpecTests
{
    private const int Max = (int)WordOracle.Max;

    private static readonly Op[] AluOperations =
    [
        Op.Mov, Op.Add, Op.Sub, Op.Adc, Op.Sbb, Op.Cmp, Op.Neg, Op.Abs, Op.Sgn,
        Op.And, Op.Or, Op.Xor, Op.Msk, Op.Shl, Op.Shr, Op.Rol, Op.Nti, Op.Pti, Op.Cns, Op.Daa, Op.Das,
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Alu_FollowsTheSpec_WithEveryCarry(bool fast)
    {
        CircuitSimulator sim = Probe.Simulate(Alu.Build(new AluOptions(fast)));
        Random random = new Random(101);
        List<(int A, int B)> pairs =
        [
            (Max, Max), (-Max, -Max), (Max, -Max), (-Max, Max), (Max, 0), (0, Max), (0, -Max), (-Max, 0),
            (Max, 1), (Max, -1), (-Max, 1), (-Max, -1), (Max - 1, 1), (1 - Max, -1), (0, 0), (1, 1), (1, -1),
            (Max / 2, (Max / 2) + 1), (-Max / 2, (-Max / 2) - 1),
        ];
        for (int i = 0; i < 300; i++)
        {
            pairs.Add((Probe.RandomWord(random), Probe.RandomWord(random)));
        }
        for (int i = 0; i < 100; i++)
        {
            // Sums within 2 of the largest and smallest word, and differences within 2 of 0.
            int a = random.Next(0, Max + 1);
            pairs.Add((a, Math.Min(Max, Max - a + random.Next(-2, 3))));
            pairs.Add((-a, Math.Max(-Max, a - Max + random.Next(-2, 3))));
            pairs.Add((a, Math.Clamp(a + random.Next(-2, 3), -Max, Max)));
        }
        foreach (Op op in AluOperations)
        {
            foreach ((int a, int b) in pairs)
            {
                for (int carry = -1; carry <= 1; carry++)
                {
                    CheckAlu(sim, op, a, b, carry);
                }
            }
        }
    }

    /// <summary>DOT: the ALU multiplies trit by trit as for MSK, and the tree of adders in the Memory stage sums up.</summary>
    [Fact]
    public void Dot_IsTheMaskAndTheSumOfItsTrits()
    {
        CircuitSimulator alu = Probe.Simulate(Alu.Build());
        CircuitSimulator tree = Probe.Simulate(Words.SumOfTrits);
        Random random = new Random(105);
        int[] special = [0, 1, -1, Max, -Max, Max / 2, 129140163, -129140163, 9841, -9841 * 19683];
        for (int i = 0; i < 1500; i++)
        {
            int a = i < 100 ? special[i % 10] : Probe.RandomWord(random);
            int b = i < 100 ? special[i / 10] : Probe.RandomWord(random);
            SetAlu(alu, Op.Dot, a, b, 0);
            int products = alu.Get("Y");
            Assert.Equal(WordOracle.Compute(Op.Msk, a, b, 0, 0).Y, products);
            tree.Set("A", products);
            tree.Settle();
            Assert.Equal(WordOracle.Compute(Op.Dot, a, b, 0, 0).Y, tree.Get("S"));
        }
    }

    [Fact]
    public void Shifts_UseOnlyTheLowThreeTritsOfTheCount()
    {
        CircuitSimulator sim = Probe.Simulate(Alu.Build());
        Random random = new Random(102);
        foreach (Op op in new[] { Op.Shl, Op.Shr, Op.Rol })
        {
            for (int count = -45; count <= 45; count++)
            {
                CheckAlu(sim, op, random.Next(-Max, Max + 1), count, 1);
                CheckAlu(sim, op, Max, count, -1);
                CheckAlu(sim, op, 1, count + (27 * random.Next(-1000, 1001)), 0);
            }
            CheckAlu(sim, op, 12345678, Max, 0);
            CheckAlu(sim, op, 12345678, -Max, 0);
        }
    }

    [Fact]
    public void OnlyTheUnitInUse_Moves()
    {
        CircuitSimulator sim = Probe.Simulate(Alu.Build());
        (Op[] Operations, string[] Still)[] cases =
        [
            ([Op.Mov, Op.Add, Op.Sub, Op.Adc, Op.Sbb, Op.Cmp, Op.Neg], ["logic/", "shifter/", "decimal/"]),
            ([Op.Abs, Op.Sgn, Op.And, Op.Or, Op.Xor, Op.Msk, Op.Nti, Op.Pti, Op.Cns], ["adder/", "shifter/", "decimal/"]),
            ([Op.Shl, Op.Shr, Op.Rol], ["adder/", "logic/", "decimal/"]),
            ([Op.Daa, Op.Das], ["adder/", "logic/", "shifter/"]),
        ];
        foreach ((Op[] operations, string[] still) in cases)
        {
            InstanceNode[] gates = sim.Design.Gates.Where((InstanceNode g) => still.Any((string s) => g.Path.StartsWith(s, StringComparison.Ordinal))).ToArray();
            Assert.NotEmpty(gates);
            foreach (Op op in operations)
            {
                SetAlu(sim, op, 12345, -777, 0);
                byte[] before = gates.Select((InstanceNode g) => sim.LevelOf(g.PortNets("Y")[0])).ToArray();
                SetAlu(sim, op, -9999999, 123456789, 1);
                Assert.Equal(before, gates.Select((InstanceNode g) => sim.LevelOf(g.PortNets("Y")[0])).ToArray());
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MulDiv_FollowsTheSpec_InExactlyTheStatedTime_BackToBackWithStartHeld(bool fast)
    {
        CircuitSimulator sim = Probe.Simulate(MulDiv.Build(fast));
        int[] special = [0, 1, -1, 2, -2, 3, -3, Max, -Max, Max - 1, 1 - Max, Max / 2, -Max / 2, (Max / 2) + 1, (Max / 3) + 1, 129140163, -129140163];
        List<(Op Op, int A, int B)> work = new List<(Op Op, int A, int B)>();
        Random random = new Random(103);
        foreach (int a in special)
        {
            foreach (int b in special)
            {
                foreach (Op op in new[] { Op.Mul, Op.Mulh, Op.Div, Op.Mod })
                {
                    work.Add((op, a, b));
                }
            }
        }
        for (int i = 0; i < 1000; i++)
        {
            work.Add(((Op)random.Next((int)Op.Mul, (int)Op.Mod + 1), Probe.RandomWord(random), Probe.RandomWord(random)));
        }
        // START never drops, and the operations follow in random order, so leftovers of one would show in the next.
        foreach ((Op op, int a, int b) in work.OrderBy(((Op, int, int) _) => random.Next()))
        {
            RunToDone(sim, op, a, b);
            sim.Step();
        }
    }

    [Fact]
    public void MulDiv_StartDroppedInAnyCycle_LeavesNothingBehind()
    {
        CircuitSimulator sim = Probe.Simulate(MulDiv.Build());
        Op[] operations = [Op.Mul, Op.Mulh, Op.Div, Op.Mod];
        for (int stopAfter = 1; stopAfter < MulDiv.Cycles; stopAfter++)
        {
            foreach (Op first in operations)
            {
                foreach (Op second in operations)
                {
                    SetMulDiv(sim, first, -Max, 98765);
                    for (int i = 0; i < stopAfter; i++)
                    {
                        Assert.Equal(-1, sim.Get("DONE"));
                        sim.Step();
                    }
                    sim.Set("START", -1);
                    sim.Step();
                    Assert.Equal(-1, sim.Get("DONE"));
                    RunToDone(sim, second, 7654321, -1234);
                    sim.Step();
                }
            }
        }
    }

    [Fact]
    public void MulDiv_ResetInAnyCycle_ReturnsToRest()
    {
        CircuitSimulator sim = Probe.Simulate(MulDiv.Build());
        for (int cycle = 1; cycle <= MulDiv.Cycles; cycle++)
        {
            SetMulDiv(sim, Op.Div, Max, 77);
            for (int i = 1; i < cycle; i++)
            {
                sim.Step();
            }
            sim.Set("RST", 1);
            sim.Step();
            Assert.Equal(-1, sim.Get("DONE"));
            sim.Set("RST", -1);
            RunToDone(sim, Op.Mod, -100, 7);
            sim.Step();
        }
    }

    [Fact]
    public void RegisterFile_BothPortsOnOneRegister_ForEveryPairOfReads()
    {
        CircuitSimulator sim = Probe.Simulate(RegisterFile.Build());
        for (int target1 = -4; target1 <= 4; target1++)
        {
            for (int target2 = -4; target2 <= 4; target2++)
            {
                for (int enables = 0; enables < 4; enables++)
                {
                    int[] stored = new int[9];
                    for (int i = 0; i < 9; i++)
                    {
                        stored[i] = Max - (i * 1000003);
                        sim.WriteRegister(RegisterFile.RegisterNames[i], stored[i]);
                    }
                    int[] after = [.. stored];
                    if ((enables & 2) != 0)
                    {
                        after[target2 + 4] = -Max;
                    }
                    if ((enables & 1) != 0)
                    {
                        after[target1 + 4] = 4242;
                    }
                    sim.Set("WE1", (enables & 1) != 0 ? 1 : -1);
                    sim.Set("WA1", target1);
                    sim.Set("WD1", 4242);
                    sim.Set("WE2", (enables & 2) != 0 ? 1 : -1);
                    sim.Set("WA2", target2);
                    sim.Set("WD2", -Max);
                    for (int read = -4; read <= 4; read++)
                    {
                        sim.Set("RA1", read);
                        sim.Set("RA2", -read);
                        sim.Settle();
                        Assert.Equal(after[read + 4], sim.Get("RD1"));
                        Assert.Equal(after[4 - read], sim.Get("RD2"));
                    }
                    sim.Step();
                    Assert.Equal(after, RegisterFile.RegisterNames.Select(sim.ReadRegister).ToArray());
                }
            }
        }
    }

    private static void CheckAlu(CircuitSimulator sim, Op op, int a, int b, int carry)
    {
        SetAlu(sim, op, a, b, carry);
        (long y, int s, int c) = WordOracle.Compute(op, a, b, carry, carry);
        Assert.True((y, s, c) == (sim.Get("Y"), sim.Get("S"), sim.Get("C")),
            $"{op} {a}, {b}, carry {carry}: got {(sim.Get("Y"), sim.Get("S"), sim.Get("C"))}, the spec says {(y, s, c)}");
    }

    private static void SetAlu(CircuitSimulator sim, Op op, int a, int b, int carry)
    {
        sim.Set("OP", (int)op);
        sim.Set("A", a);
        sim.Set("B", b);
        // DAA and DAS read S, ADC and SBB read C, and no operation reads both.
        sim.Set("SIN", carry);
        sim.Set("CIN", carry);
        sim.Settle();
    }

    private static void SetMulDiv(CircuitSimulator sim, Op op, int a, int b)
    {
        sim.Set("OP", (int)op);
        sim.Set("A", a);
        sim.Set("B", b);
        sim.Set("START", 1);
        sim.Settle();
    }

    private static void RunToDone(CircuitSimulator sim, Op op, int a, int b)
    {
        SetMulDiv(sim, op, a, b);
        bool byZero = b == 0 && op is (Op.Div or Op.Mod);
        int last = byZero ? 2 : MulDiv.Cycles;
        for (int cycle = 1; cycle < last; cycle++)
        {
            Assert.True(sim.Get("DONE") == -1 && sim.Get("ZERODIV") == -1, $"{op} {a}, {b}: finished early, in cycle {cycle}.");
            sim.Step();
        }
        Assert.True(sim.Get("DONE") == 1, $"{op} {a}, {b}: not finished in cycle {last}.");
        Assert.Equal(byZero ? 1 : -1, sim.Get("ZERODIV"));
        if (!byZero)
        {
            (long y, int s, int c) = WordOracle.Compute(op, a, b, 0, 0);
            Assert.True((y, s, c) == (sim.Get("Y"), sim.Get("S"), sim.Get("C")),
                $"{op} {a}, {b}: got {(sim.Get("Y"), sim.Get("S"), sim.Get("C"))}, the spec says {(y, s, c)}");
        }
    }
}
