namespace TernarySim.Circuits.Tests.Transistors;

/// <summary>Random circuits that respect the two-level rule: binary pins only see binary signals.</summary>
internal static class RandomDesigns
{
    public static ModuleDef Build(int seed, int gateCount, int inputCount = 12)
    {
        Random random = new Random(seed);
        ModuleBuilder b = new ModuleBuilder($"Random{seed}x{gateCount}");
        List<Sig> ternary = Enumerable.Range(0, inputCount).Select((int i) => b.Input("T" + i)).ToList();
        List<Sig> binary = Enumerable.Range(0, inputCount).Select((int i) => b.Input("B" + i, 1, NetRole.Control, true)).ToList();
        List<(Sig Wire, bool Binary)> loops = new List<(Sig Wire, bool Binary)>();
        for (int i = 0; i < gateCount / 20; i++)
        {
            Sig t = b.Wire("loopT" + i, 1);
            Sig two = b.Wire("loopB" + i, 1, NetRole.Control, true);
            ternary.Add(t);
            binary.Add(two);
            loops.Add((t, false));
            loops.Add((two, true));
        }

        Sig PickTernary()
        {
            return random.Next(8) == 0 ? PickBinary() : ternary[Math.Max(0, ternary.Count - 1 - (int)(random.NextDouble() * random.NextDouble() * ternary.Count))];
        }

        Sig PickBinary()
        {
            return binary[random.Next(binary.Count)];
        }

        for (int i = 0; i < gateCount; i++)
        {
            GateDef gate = Gates.All[random.Next(Gates.All.Count)];
            Sig output = b.Gate(gate, "g" + i, gate.InputNames.Select((string n) => gate.Port(n).Binary ? PickBinary() : PickTernary()).ToArray());
            bool twoLevel = gate.Binary || gate.Name is "NTI" or "PTI" or "ISZ" or "ISP" or "SAME";
            (twoLevel ? binary : ternary).Add(output);
        }
        for (int i = 0; i < 4; i++)
        {
            ternary.Add(b.TriStateBus("bus" + i, 1, ($"bus{i}a", PickBinary(), PickTernary()), ($"bus{i}b", PickBinary(), PickTernary())));
        }
        int number = 0;
        foreach ((Sig wire, bool two) in loops)
        {
            int? reset = two ? (random.Next(2) * 2) - 1 : random.Next(4) switch { 0 => null, int r => r - 2 };
            Sig? enable = random.Next(2) == 0 ? PickBinary() : null;
            b.Drive(wire, b.Reg("r" + number++, two ? PickBinary() : PickTernary(), enable, reset));
        }
        b.Output("Q", Sig.Concat(ternary.TakeLast(18)));
        return b.Build();
    }

    public static void Stimulate(Random random, ModuleDef top, params ICircuitSimulator[] simulators)
    {
        foreach (PortDef port in top.Ports.Where((PortDef p) => p.Direction == PortDirection.In && p.Name != "CLK"))
        {
            int value = port.Binary ? (random.Next(2) * 2) - 1 : random.Next(-1, 2);
            foreach (ICircuitSimulator simulator in simulators)
            {
                simulator.Set(port.Name, value);
            }
        }
    }
}
