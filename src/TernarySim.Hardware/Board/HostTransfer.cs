using TernarySim.Circuits;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>Moves the state of the host bridge between U13 and the computer object. The chip does nothing by itself, so a sleeping processor need not wait for it.</summary>
internal sealed class HostTransfer
{
    private readonly ICircuitSimulator _simulator;
    private readonly Computer _computer;
    private readonly int[] _request;
    private readonly int[] _done;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="computer">Its bridge is the model of the same chip.</param>
    /// <param name="path">Where the chip is in the design.</param>
    public HostTransfer(ICircuitSimulator simulator, Computer computer, string path = "u13")
    {
        _simulator = simulator;
        _computer = computer;
        _request = simulator.Design.Find(path + "/request").PortNets("Q").ToArray();
        _done = simulator.Design.Find(path + "/done").PortNets("Q").ToArray();
    }

    /// <summary>What the register in the chip holds now.</summary>
    public int Request => _simulator.Read(_request);

    /// <summary>From the computer object into the chip. A pulse that the bridge has given is latched in the interrupt controller already.</summary>
    public void Load()
    {
        _simulator.Write(_request, _computer.Host.Request);
        _simulator.Write(_done, -1);
    }

    /// <summary>From the chip into the computer object. The interrupt controller there must be up to date: a pulse that is still on the wire goes into it.</summary>
    public void Store()
    {
        _computer.Host.Request = Request;
        if (_simulator.Read(_done) > 0)
        {
            _computer.Interrupts.Pulse(InterruptController.HostLine);
        }
    }
}
