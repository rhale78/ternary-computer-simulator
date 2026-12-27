namespace TernarySim.Circuits.Transistors;

/// <summary>
/// Builds the flip-flops: a master latch that follows the input while the clock is -, and a slave latch that follows the
/// master while the clock is +. At clock level 0 both hold, so the input can never run through to the output.
/// </summary>
/// <remarks>
/// With an enable input, Q also feeds the selector in front of the master. While EN switches, both sides of that selector
/// conduct for a moment and D pulls at Q. Therefore these flip-flops drive Q with an output stage of its own (four more
/// devices) and keep the trit in a loop that the selector cannot reach.
/// </remarks>
internal static class FlopCircuit
{
    public const string Master = "master";
    public const string Slave = "slave";

    public static TransistorCircuit Build(FlopDef flop)
    {
        CircuitBuilder b = new CircuitBuilder();
        int d = b.Input("D");
        int enable = flop.HasEnable ? b.Input("EN") : -1;
        int reset = flop.ResetTo.HasValue ? b.Input("RST") : -1;
        int clock = b.Input("CLK");
        int q = b.Output("Q");
        int low = b.Signal("NTI(CLK)", "+ while the clock is -");
        int notLow = b.Signal("not NTI(CLK)", "+ while the clock is 0 or +");
        int notHigh = b.Signal("PTI(CLK)", "+ while the clock is - or 0");
        int high = b.Signal("not PTI(CLK)", "+ while the clock is +");
        int notEnable = flop.HasEnable ? b.Signal("not EN", "EN inverted") : -1;
        int notReset = flop.ResetTo.HasValue ? b.Signal("not RST", "RST inverted") : -1;

        int data = d;
        if (flop.HasEnable)
        {
            int next = b.Signal("next", "the new trit while enabled, else the stored one");
            b.Pass("enable selector", "enable selector", next,
            [
                new PassRowSpec(d, new PassSpec(enable, notEnable, "EN is +")),
                new PassRowSpec(q, new PassSpec(notEnable, enable, "EN is -")),
            ]);
            data = next;
        }
        if (flop.ResetTo is int resetTo)
        {
            int load = b.Signal("load", "what the master latch takes in, after reset");
            LeafSpec tie = resetTo > 0 ? SwitchSpec.P(notReset, "RST is +") : SwitchSpec.N(reset, "RST is +");
            b.Pass("reset", "reset", load, [new PassRowSpec(data, new PassSpec(notReset, reset, "RST is -"))], new TieSpec(Level.FromTrit(resetTo), tie));
            data = load;
        }
        int master = b.Signal(Master, "the trit in the master latch");
        int masterInverse = b.Signal("master inv", "the master latch inverted");
        int masterBack = b.Signal("master back", "the master latch, inverted twice, on its way back");
        int slave = b.Signal(Slave, "the trit in the slave latch, inverted");
        int slaveBack = b.Signal("slave back", "the slave latch, inverted twice, on its way back");
        int slaveInverse = flop.HasEnable ? b.Signal("slave inv", "the slave latch inverted; the same trit as Q") : q;
        b.Pass("master input", "master input", master, [new PassRowSpec(data, new PassSpec(low, notLow, "the clock is -"))]);
        StandardStages.Sti(b, master, Master, masterInverse, "master latch", "master latch");
        b.Pass("slave input", "slave input", slave, [new PassRowSpec(masterInverse, new PassSpec(high, notHigh, "the clock is +"))]);
        (int slaveNti, int slavePti) = StandardStages.Sti(b, slave, Slave, slaveInverse, "slave latch", "slave latch");
        if (flop.HasEnable)
        {
            StandardStages.StiOutput(b, slave, Slave, slaveNti, slavePti, q, "output");
        }

        b.NextBand();
        StandardStages.Sti(b, masterInverse, "master inv", masterBack, "master feedback", "master feedback", true);
        b.Pass("master hold", "master feedback", master, [new PassRowSpec(masterBack, new PassSpec(notLow, low, "the clock is 0 or +"))], null, true);
        StandardStages.Sti(b, slaveInverse, flop.HasEnable ? "slave inv" : "Q", slaveBack, "slave feedback", "slave feedback", true);
        b.Pass("slave hold", "slave feedback", slave, [new PassRowSpec(slaveBack, new PassSpec(notHigh, high, "the clock is - or 0"))], null, true);

        b.NextBand();
        StandardStages.Nti(b, clock, "CLK", "clock", low);
        StandardStages.Not(b, low, "NTI(CLK)", "clock", notLow);
        StandardStages.Pti(b, clock, "CLK", "clock", notHigh);
        StandardStages.Not(b, notHigh, "PTI(CLK)", "clock", high);
        if (flop.HasEnable)
        {
            StandardStages.Not(b, enable, "EN", "control", notEnable);
        }
        if (flop.ResetTo.HasValue)
        {
            StandardStages.Not(b, reset, "RST", "control", notReset);
        }
        return b.Build(flop.Name);
    }
}
