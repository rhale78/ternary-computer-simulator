using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;

namespace LogicCourse;

/// <summary>
/// One flip-flop drives many gates, directly or through a layer of buffers. The load on one output sets the delay,
/// not only the depth of the logic. Pass the number of gates and the number of buffers to try your own.
/// </summary>
public static class FanOutLab
{
    public static int Run(string[] args)
    {
        if (args.Length >= 2)
        {
            Report(int.Parse(args[0]), int.Parse(args[1]));
            return 0;
        }
        foreach (int buffers in new[] { 0, 4, 16, 64 })
        {
            Report(256, buffers);
        }
        return 0;
    }

    private static void Report(int gates, int buffers)
    {
        ModuleBuilder b = new ModuleBuilder("FanOut" + gates + "_" + buffers) { Title = "Fan out", Summary = "One flip-flop drives many gates.", Doc = "A flip-flop q drives n MIN gates, directly or through a layer of buffers. Their outputs are registered, so that the path starts and ends at a flip-flop." };
        Sig d = b.Input("D", 1);
        Sig x = b.Input("X", 1);
        Sig q = b.Reg("q", d, resetTo: 0);
        List<Sig> bufferOut = new List<Sig>();
        for (int i = 0; i < buffers; i++)
        {
            bufferOut.Add(b.Gate(Gates.Buf, "buf" + i, q));
        }
        List<Sig> outputs = new List<Sig>();
        for (int i = 0; i < gates; i++)
        {
            Sig source = buffers == 0 ? q : bufferOut[i % buffers];
            outputs.Add(b.Gate(Gates.Min, "g" + i, source, x));
        }
        b.Output("Y", b.Reg("out", Sig.Concat(outputs), resetTo: 0));
        TimingReport report = TimingAnalysis.Run(Design.Elaborate(b.Build()));
        Console.WriteLine($"gates {gates,4}  buffers {buffers,3}  minimum period {report.MinimumPeriodNs,7:F2} ns  at most {report.MaximumFrequencyHz / 1e6,5:F1} MHz");
        foreach (TimingStep step in report.CriticalPath.Take(3))
        {
            Console.WriteLine($"    {step.Node.Path,-14} {step.Node.Cell.Name,-8} +{step.DelayNs:F2} = {step.ArrivalNs:F2}");
        }
    }
}
