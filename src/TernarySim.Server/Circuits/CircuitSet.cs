using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Circuits;

/// <summary>One built circuit with everything the browser asks about it. Replaced as a whole when an option changes it.</summary>
public sealed class CircuitSet
{
    private readonly Lazy<TimingReport> _timing;

    public CircuitSet(ICircuitSource source, CellCatalog catalog)
    {
        Source = source;
        Catalog = catalog;
        _timing = new Lazy<TimingReport>(() => TimingAnalysis.Run(catalog.Design));
    }

    public ICircuitSource Source { get; }

    public CellCatalog Catalog { get; }

    /// <param name="gateHz">Measured speed of the gate engine.</param>
    /// <param name="transistorHz">Measured speed of the transistor engine.</param>
    public DesignDto Describe(double gateHz, double transistorHz)
    {
        Design design = Catalog.Design;
        TimingReport timing = _timing.Value;
        double limit = timing.MaximumFrequencyHz;
        return new DesignDto(
            Catalog.Hash, design.Top.Name, Source.CpuPath, design.GateCount, design.FlopCount, design.NetCount, Catalog.Totals.Transistors,
            design.Depth, double.IsFinite(limit) ? limit : 0, timing.CriticalPath.Select((TimingStep s) => s.Node.Path).ToArray(), gateHz, transistorHz);
    }
}
