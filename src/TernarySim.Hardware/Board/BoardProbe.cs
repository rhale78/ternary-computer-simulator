using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>A data or port access of the instruction in the Memory stage.</summary>
internal readonly record struct BusAccess(bool IsPort, int Address, int Size, DataAccess Kind, int Value, int ChangedAddress = 0, int ChangedSize = 0)
{
    /// <summary>Where the upper tryte of a word is. In a program with virtual addresses it can be in another frame.</summary>
    public int Second { get; init; } = Address + 1;
}

/// <summary>Reads the few signals of the board that the engine itself needs to know.</summary>
internal sealed class BoardProbe
{
    private const string Cpu = Board.CpuPath + "/core/";

    /// <summary>Of U9 and U24 together.</summary>
    private const int Lines = 2 * InterruptChip.Lines;

    private readonly ICircuitSimulator _simulator;
    private readonly int[] _retire;
    private readonly int[] _trap;
    private readonly int[] _trapMoves;
    private readonly int[] _completes;
    private readonly int[] _interruptInExecute;
    private readonly int[] _refused;
    private readonly int[] _asleep;
    private readonly int[] _enabled;
    private readonly int[] _acknowledge;
    private readonly int[] _reset;
    private readonly int[] _request;
    private readonly int[] _pc;
    private readonly int[] _cycles;
    private readonly int[] _count;
    private readonly int[] _reload;
    private readonly int[] _running;
    private readonly int[][] _pending;
    private readonly int[][] _allowed;
    private readonly (int[] Valid, int[] Address)[] _stages;
    // Also when the page of the next instruction is missing. No instruction ends then.
    private readonly int[] _refusedAny;
    private readonly int[] _inTwoPages;
    private readonly int[] _otherPage;
    private readonly int[] _access;
    private readonly int[] _swaps;
    private readonly int[] _accessWaits;
    private readonly int[] _accessMemory;
    private readonly int[] _accessSize;
    private readonly int[] _accessAddress;
    private readonly int[] _accessValue;

    public BoardProbe(ICircuitSimulator simulator)
    {
        _simulator = simulator;
        _retire = Nets(Board.CpuPath, "RETIRE");
        _trap = Nets(Cpu + "execute", "TRAP");
        _trapMoves = Nets(Cpu + "control", "MOVE_EXECUTE");
        _completes = Nets(Cpu + "execute", "COMPLETES");
        _interruptInExecute = Nets(Cpu + "decodeExecute", "IRQ");
        _asleep = Nets(Board.CpuPath, "HALTED");
        _enabled = Nets(Cpu + "special/flags/i", "Q");
        _acknowledge = Nets("u12", "HLDA_OUT");
        _reset = Nets("u2", "RESET");
        _request = Nets("u9", "IRQ");
        _pc = Nets(Cpu + "fetch/pc", "Q");
        _cycles = Nets(Cpu + "special/cyc", "Q");
        _count = Nets("u10/count", "Q");
        _reload = Nets("u10/reload", "Q");
        _running = Nets("u10/running", "Q");
        _pending = Enumerable.Range(0, Lines).Select((int i) => Nets($"{Chip(i)}/line{i % InterruptChip.Lines}/pending", "Q")).ToArray();
        _allowed = Enumerable.Range(0, Lines).Select((int i) => Nets($"{Chip(i)}/line{i % InterruptChip.Lines}/enabled", "Q")).ToArray();
        _stages = new[] { "memoryWriteback", "executeMemory", "decodeExecute", "fetchDecode" }
            .Select((string stage) => (Nets(Cpu + stage, "VALID"), Nets(Cpu + stage, "PC")))
            .ToArray();
        _refused = Nets(Cpu + "guard", "REFUSED");
        _refusedAny = Nets(Cpu + "guard", "REFUSED_ANY");
        _inTwoPages = Nets(Cpu + "translation/steps", "SECOND_DATA");
        _otherPage = Nets(Cpu + "translation/" + Translation.OtherPath, "Q");
        _access = Nets(Cpu + "memory", "REQUEST");
        _accessWaits = Nets(Cpu + "memory", "WAITS");
        _swaps = Nets(Cpu + "executeMemory", "SWAP");
        _accessMemory = Nets(Cpu + "executeMemory", "MEMORY");
        _accessSize = Nets(Cpu + "executeMemory", "SIZE");
        _accessAddress = Nets(Cpu + "executeMemory", "ADDRESS");
        _accessValue = Nets(Cpu + "executeMemory", "STORE");
    }

    public bool IsAsleep => Is(_asleep);

    public bool InterruptsEnabled => Is(_enabled);

    /// <summary>An interrupt request that the processor will accept.</summary>
    public bool HasInterrupt => Is(_request) && InterruptsEnabled;

    /// <summary>The processor has answered HOLD: nothing is left in the pipeline, and no chip has the bus.</summary>
    public bool IsEmpty => Is(_acknowledge);

    public bool IsResetting => Is(_reset);

    /// <summary>
    /// How many instructions end with this clock cycle: 0, 1 or 2. One that ends in a trap of its own never
    /// reaches Writeback; it counts when its trap is taken, and an older one may retire in the same cycle.
    /// </summary>
    public int FinishedInstructions()
    {
        bool fault = TakesTrap() && (Is(_refused) || (!Is(_refusedAny) && !Is(_interruptInExecute) && !Is(_completes)));
        return (Is(_retire) ? 1 : 0) + (fault ? 1 : 0);
    }

    /// <summary>An interrupt is entered at the end of this clock cycle.</summary>
    public bool TakesInterrupt()
    {
        return TakesTrap() && Is(_interruptInExecute) && !Is(_refusedAny);
    }

    public int FetchAddress()
    {
        return _simulator.Read(_pc);
    }

    /// <summary>The address of the oldest instruction in the pipeline, or of the next one to be fetched.</summary>
    public int OldestAddress()
    {
        foreach ((int[] valid, int[] address) in _stages)
        {
            if (Is(valid))
            {
                return _simulator.Read(address);
            }
        }
        return FetchAddress();
    }

    public bool IsPipelineEmpty()
    {
        return InstructionsUnderWay() == 0;
    }

    /// <summary>Instructions in Decode, Execute, Memory and Writeback.</summary>
    public int InstructionsUnderWay()
    {
        int count = 0;
        foreach ((int[] valid, int[] _) in _stages)
        {
            count += Is(valid) ? 1 : 0;
        }
        return count;
    }

    /// <summary>Execute holds an instruction, or an interrupt in its place.</summary>
    public bool IsExecuteBusy => Is(_stages[2].Valid);

    public bool IsInterruptInExecute => IsExecuteBusy && Is(_interruptInExecute);

    /// <summary>Cycles until the timer pulses, or long.MaxValue.</summary>
    public long CyclesUntilTick()
    {
        return Is(_running) && _simulator.Read(_reload) > 0 ? _simulator.Read(_count) : long.MaxValue;
    }

    /// <summary>The interrupt controller has seen the request on this line. It takes one cycle after the line went up.</summary>
    public bool HasRequest(int line)
    {
        return Is(_pending[line]);
    }

    /// <summary>
    /// True when the timer or one of the other chips will wake the sleeping processor. A request on a line that is not enabled does not.
    /// </summary>
    /// <param name="linesThatWillAsk">Bit i when the chip on line i will raise its wire by itself.</param>
    public bool CanWake(int linesThatWillAsk)
    {
        return InterruptsEnabled
            && ((CyclesUntilTick() != long.MaxValue && Is(_allowed[InterruptController.TimerLine]))
                || Enumerable.Range(0, Lines).Any((int i) => (linesThatWillAsk & (1 << i)) != 0 && Is(_allowed[i])));
    }

    /// <summary>Sets the counters as if this many cycles had gone by.</summary>
    public void PassTime(long cycles, int cycleCounter)
    {
        if (CyclesUntilTick() != long.MaxValue)
        {
            _simulator.Write(_count, _simulator.Read(_count) - (int)cycles);
        }
        _simulator.Write(_cycles, cycleCounter);
    }

    /// <summary>True when the access in the Memory stage ends with this clock cycle.</summary>
    public bool EndsAccess(out BusAccess access)
    {
        access = default;
        int direction = _simulator.Read(_access);
        if (direction == 0 || Is(_accessWaits) || Is(_refused))
        {
            return false;
        }
        bool port = !Is(_accessMemory);
        int address = _simulator.Read(_accessAddress);
        if (Is(_inTwoPages))
        {
            // The last piece is on the bus. The first one was at the end of the frame that the translation has put aside.
            int last = (729 * _simulator.Read(_otherPage)) + 364;
            access = new BusAccess(false, last, 2, direction > 0 ? DataAccess.Read : Is(_swaps) ? DataAccess.Read | DataAccess.Write : DataAccess.Write, _simulator.Read(_accessValue)) { Second = address };
            return true;
        }
        access = new BusAccess(
            port,
            address,
            port || _simulator.Read(_accessSize) < 0 ? 1 : 2,
            direction > 0 ? DataAccess.Read : port ? DataAccess.Write | DataAccess.Change : Is(_swaps) ? DataAccess.Read | DataAccess.Write : DataAccess.Write,
            _simulator.Read(_accessValue));
        return true;
    }

    /// <summary>Copies timer and interrupt controllers into U10, U9 and U24.</summary>
    public void LoadDevices(Computer computer)
    {
        _simulator.Write(_count, computer.Timer.Count);
        _simulator.Write(_reload, computer.Timer.Reload);
        _simulator.Write(_running, computer.Timer.Running ? 1 : -1);
        for (int i = 0; i < Lines; i++)
        {
            _simulator.Write(_pending[i], (computer.PendingLines & (1 << i)) != 0 ? 1 : -1);
            _simulator.Write(_allowed[i], (computer.EnabledLines & (1 << i)) != 0 ? 1 : -1);
        }
    }

    /// <summary>What U9, U24 and U10 hold now. Bit i stands for line i.</summary>
    public (int Pending, int Enabled, int Count, int Reload, bool Running) ReadDevices()
    {
        int pending = 0;
        int enabled = 0;
        for (int i = 0; i < Lines; i++)
        {
            pending |= Is(_pending[i]) ? 1 << i : 0;
            enabled |= Is(_allowed[i]) ? 1 << i : 0;
        }
        return (pending, enabled, _simulator.Read(_count), _simulator.Read(_reload), Is(_running));
    }

    public void StoreDevices(Computer computer)
    {
        (int pending, int enabled, int count, int reload, bool running) = ReadDevices();
        foreach (int line in new[]
        {
            InterruptController.SerialLine, InterruptController.NetworkLine, InterruptController.CountersLine, InterruptController.PinsLine, InterruptController.AlarmLine,
        })
        {
            if ((pending & (1 << line)) == 0)
            {
                // The chip has raised its wire in this very cycle, and the latch sees it at the next clock edge.
                (line < InterruptChip.Lines ? computer.Interrupts : computer.MoreInterrupts).SetLevel(line, false);
            }
        }
        int first = (1 << InterruptChip.Lines) - 1;
        InterruptTransfer.Restore(computer.Interrupts, pending & first, enabled & first);
        InterruptTransfer.Restore(computer.MoreInterrupts, pending >> InterruptChip.Lines, enabled >> InterruptChip.Lines);
        InterruptTransfer.Restore(computer.Timer, count, reload, running);
    }

    private static string Chip(int line)
    {
        return line < InterruptChip.Lines ? "u9" : "u24";
    }

    private bool TakesTrap()
    {
        return Is(_trap) && Is(_trapMoves);
    }

    private bool Is(int[] nets)
    {
        return _simulator.Read(nets) > 0;
    }

    private int[] Nets(string path, string port)
    {
        return _simulator.Design.Find(path).PortNets(port).ToArray();
    }
}
