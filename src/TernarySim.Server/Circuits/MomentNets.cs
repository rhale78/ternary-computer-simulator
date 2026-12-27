using TernarySim.Circuits;
using TernarySim.Hardware;
using TernarySim.Hardware.Cpu;
using TernarySim.Isa;

namespace TernarySim.Server.Circuits;

/// <summary>Where the bus pins, the loaded or stored word and the registers that Writeback changes are found among the nets of the design.</summary>
internal sealed class MomentNets
{
    private const string Core = Board.CpuPath + "/core/";

    private readonly int[] _direction;
    private readonly int[] _size;
    private readonly int[] _space;
    private readonly int[] _address;
    private readonly int[] _pins;
    private readonly int[] _ready;
    private readonly int[] _access;
    private readonly int[] _isLoad;
    private readonly int[] _loaded;
    private readonly int[] _stored;
    private readonly int[] _writesRd;
    private readonly int[] _writesBase;
    private readonly int[] _base;
    private readonly int[] _instruction;
    private readonly int[] _value;
    private readonly int[] _result;

    public MomentNets(Design design)
    {
        int[] Nets(string path, string port)
        {
            return design.Find(path).PortNets(port).ToArray();
        }
        // 2026-12-25: not the pin RW, which belongs to the block mover from time to time. This is what the processor itself wants.
        // _direction = Nets(Board.CpuPath + "/bus", "RW");
        _direction = Nets(Board.CpuPath + "/bus/direction", "Y");
        // Not the pin SIZE: behind the cache it asks for three trytes, whatever the instruction wants.
        _size = Nets(Core + "executeMemory", "SIZE");
        _space = Nets(Board.CpuPath + "/bus", "SPACE");
        _address = Nets(Board.CpuPath + "/bus", "A");
        _pins = Nets(Board.CpuPath + "/bus", "DATA");
        _ready = Nets(Board.CpuPath + "/bus", "READY");
        _access = Nets(Core + "executeMemory", "ACCESS");
        _isLoad = Nets(Core + "memory", "IS_LOAD");
        _loaded = Nets(Core + "memory", "LOADED");
        _stored = Nets(Core + "executeMemory", "STORE");
        _writesRd = Nets(Core + "memoryWriteback", "WRITES_RD");
        _writesBase = Nets(Core + "memoryWriteback", "WRITES_BASE");
        _base = Nets(Core + "memoryWriteback", "BASE");
        _instruction = Nets(Core + "memoryWriteback", "INSTR");
        _value = Nets(Core + "writeback", "VALUE");
        _result = Nets(Core + "memoryWriteback", "RESULT");
    }

    public BusCycle Bus(ICircuitSimulator simulator, PipelineSnapshot now)
    {
        int direction = simulator.Read(_direction);
        bool code = now.Bus == BusUse.Fetch;
        // Behind a cache the pins may carry three trytes for the sake of the cache. What the instruction wants is a word or a tryte of them, the first ones.
        int trytes = code ? 3 : simulator.Read(_size) < 0 ? 1 : 2;
        int value = code ? 0 : simulator.Read(_pins.AsSpan(0, 9 * trytes));
        return new BusCycle(direction, code, simulator.Read(_space) < 0, simulator.Read(_address), trytes, value, simulator.Read(_ready) > 0);
    }

    public bool Accesses(ICircuitSimulator simulator)
    {
        return simulator.Read(_access) != 0;
    }

    public int Data(ICircuitSimulator simulator)
    {
        return simulator.Read(simulator.Read(_isLoad) > 0 ? _loaded : _stored);
    }

    public (string Register, int Value)[] Writes(ICircuitSimulator simulator)
    {
        List<(string Register, int Value)> writes = new List<(string Register, int Value)>();
        if (simulator.Read(_writesBase) > 0)
        {
            writes.Add((Disassembler.RegisterName(simulator.Read(_base)), simulator.Read(_result)));
        }
        if (simulator.Read(_writesRd) > 0)
        {
            string register = Disassembler.RegisterName(simulator.Read(_instruction.AsSpan(2, 2)));
            // The main result wins when both go to the same register.
            writes.RemoveAll(((string Register, int Value) w) => w.Register == register);
            writes.Add((register, simulator.Read(_value)));
        }
        return writes.ToArray();
    }
}
