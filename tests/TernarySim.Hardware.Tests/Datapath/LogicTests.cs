using System.Diagnostics;
using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Tests.Datapath;

public sealed class LogicTests
{
    [Fact]
    public void EveryOneTritFunction_TakesAtMostOneGate()
    {
        for (int code = 0; code < 27; code++)
        {
            int[] table = [(code % 3) - 1, (code / 3 % 3) - 1, (code / 9) - 1];
            ModuleDef module = Logic.Synthesize("OneTrit" + code, [new LogicPort("X")], [new LogicPort("Y")], (int[] v) => [table[v[0] + 1]]);
            CircuitSimulator sim = Probe.Simulate(module);
            for (int x = -1; x <= 1; x++)
            {
                sim.Set("X", x);
                sim.Settle();
                Assert.Equal(table[x + 1], sim.Get("Y"));
            }
            Assert.True(sim.Design.GateCount <= 1);
        }
    }

    [Fact]
    public void ARandomTable_WithDontCares_IsReproducedWhereItMatters()
    {
        Random random = new Random(3);
        int?[][] rows = new int?[243][];
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i] = [Cell(random, 40), Cell(random, 1), random.Next(4) == 0 ? null : (random.Next(2) * 2) - 1];
        }
        ModuleDef module = Logic.Synthesize("RandomTable",
            [new LogicPort("A", 3), new LogicPort("B", 2)],
            [new LogicPort("WIDE", 4), new LogicPort("TRIT"), new LogicPort("BIT", 1, true)],
            (int[] v) => rows[v[0] + 13 + (27 * (v[1] + 4))]);
        CircuitSimulator sim = Probe.Simulate(module);
        for (int a = -13; a <= 13; a++)
        {
            for (int b = -4; b <= 4; b++)
            {
                sim.Set("A", a);
                sim.Set("B", b);
                sim.Settle();
                int?[] row = rows[a + 13 + (27 * (b + 4))];
                Assert.Equal(row[0] ?? sim.Get("WIDE"), sim.Get("WIDE"));
                Assert.Equal(row[1] ?? sim.Get("TRIT"), sim.Get("TRIT"));
                Assert.Equal(row[2] ?? sim.Get("BIT"), sim.Get("BIT"));
                Assert.NotEqual(0, sim.Get("BIT"));
            }
        }
    }

    [Fact]
    public void BinaryInputs_BecomeOrdinaryBinaryGates()
    {
        ModuleDef module = Logic.Synthesize("BothSet",
            [new LogicPort("A", 1, true), new LogicPort("B", 1, true)],
            [new LogicPort("Y", 1, true)],
            (int[] v) => [v[0] > 0 && v[1] > 0 ? 1 : -1]);
        Design design = Design.Elaborate(module);
        Assert.Equal(1, design.GateCount);
        Assert.Equal("AND2", design.Gates[0].Cell.Name);
    }

    [Fact]
    public void ADecoderSizedTable_IsBuiltQuickly_AndIsRight()
    {
        // Eight trits and 34 outputs with the clustered structure an instruction decoder has.
        LogicPort[] outputs = Enumerable.Range(0, 34).Select((int i) => new LogicPort("OUT" + i, 1, i % 3 != 0)).ToArray();
        int?[]? Row(int[] v)
        {
            if (v[0] > 30 || v[0] < -33)
            {
                return null;
            }
            return Enumerable.Range(0, 34).Select((int i) => (int?)(i % 3 == 0
                ? Math.Sign((v[0] / 4) - i + (v[1] * 9))
                : (v[0] >= i - 20 && v[0] < i - 14) || (v[2] == (i % 9) - 4 && v[0] == i - 17) ? 1 : -1)).ToArray();
        }
        Stopwatch clock = Stopwatch.StartNew();
        ModuleDef module = Logic.Synthesize("DecoderSized", [new LogicPort("OP", 4), new LogicPort("FORM"), new LogicPort("RS", 2)], outputs, Row);
        long elapsed = clock.ElapsedMilliseconds;
        CircuitSimulator sim = Probe.Simulate(module);
        for (int op = -40; op <= 40; op++)
        {
            for (int form = -1; form <= 1; form++)
            {
                for (int rs = -4; rs <= 4; rs++)
                {
                    sim.Set("OP", op);
                    sim.Set("FORM", form);
                    sim.Set("RS", rs);
                    sim.Settle();
                    int?[]? row = Row([op, form, rs]);
                    for (int i = 0; i < 34; i++)
                    {
                        int actual = sim.Get("OUT" + i);
                        Assert.True(!outputs[i].Binary || actual != 0);
                        Assert.True(row is null || row[i] == actual);
                    }
                }
            }
        }
        Assert.True(elapsed < 4000, $"Synthesis took {elapsed} ms.");
    }

    [Fact]
    public void SharedPassedOnAndConstantOutputs_KeepTheirPorts()
    {
        ModuleDef module = Logic.Synthesize("Wiring",
            [new LogicPort("A", 2), new LogicPort("B", 1, true)],
            [
                new LogicPort("SAME1", 2), new LogicPort("SAME2", 2), new LogicPort("FIXED", 3),
                new LogicPort("NOT_B", 1, true), new LogicPort("ALSO_NOT_B", 1, true), new LogicPort("SWAPPED", 2),
            ],
            (int[] v) => [v[0], v[0], -5, -v[1], -v[1], T3.GetTrit(v[0], 1) + (3 * T3.GetTrit(v[0], 0))]);
        CircuitSimulator sim = Probe.Simulate(module);
        Assert.Equal(1, sim.Design.GateCount);
        for (int a = -4; a <= 4; a++)
        {
            for (int b = -1; b <= 1; b += 2)
            {
                sim.Set("A", a);
                sim.Set("B", b);
                sim.Settle();
                Assert.Equal((a, a, -5), (sim.Get("SAME1"), sim.Get("SAME2"), sim.Get("FIXED")));
                Assert.Equal((-b, -b), (sim.Get("NOT_B"), sim.Get("ALSO_NOT_B")));
                Assert.Equal(T3.GetTrit(a, 1) + (3 * T3.GetTrit(a, 0)), sim.Get("SWAPPED"));
            }
        }
    }

    [Fact]
    public void ManyRandomTables_OfMixedInputs_AreReproduced_WithoutATwoLevelSignalAtZero()
    {
        Random random = new Random(17);
        for (int round = 0; round < 60; round++)
        {
            int trits = random.Next(1, 6);
            LogicPort[] inputs = Enumerable.Range(0, trits).Select((int i) => new LogicPort("I" + i, 1, random.Next(2) == 0)).ToArray();
            LogicPort[] outputs = Enumerable.Range(0, 3).Select((int i) => new LogicPort("O" + i, 1, random.Next(2) == 0)).ToArray();
            Dictionary<string, int?[]?> rows = new Dictionary<string, int?[]?>();
            int?[]? Row(int[] v)
            {
                for (int i = 0; i < trits; i++)
                {
                    Assert.False(inputs[i].Binary && v[i] == 0);
                }
                int?[]? row = random.Next(10) == 0
                    ? null
                    : outputs.Select((LogicPort o) => random.Next(5) == 0 ? (int?)null : o.Binary ? (random.Next(2) * 2) - 1 : random.Next(-1, 2)).ToArray();
                rows.Add(string.Join(",", v), row);
                return row;
            }
            CircuitSimulator sim = Probe.Simulate(Logic.Synthesize("Mixed" + round, inputs, outputs, Row));
            foreach ((string key, int?[]? row) in rows)
            {
                int[] values = key.Split(',').Select(int.Parse).ToArray();
                for (int i = 0; i < trits; i++)
                {
                    sim.Set("I" + i, values[i]);
                }
                sim.Settle();
                for (int i = 0; i < 3; i++)
                {
                    int actual = sim.Get("O" + i);
                    Assert.True(row?[i] is null || row[i] == actual);
                    Assert.True(!outputs[i].Binary || actual != 0);
                }
                foreach (InstanceNode gate in sim.Design.Gates)
                {
                    foreach (PortDef port in gate.Cell.Ports.Where((PortDef p) => p.Binary))
                    {
                        Assert.NotEqual(Level.Zero, sim.LevelOf(gate.PortNets(port.Name)[0]));
                    }
                }
            }
        }
    }

    private static int? Cell(Random random, int max)
    {
        return random.Next(4) == 0 ? null : random.Next(-max, max + 1);
    }
}
