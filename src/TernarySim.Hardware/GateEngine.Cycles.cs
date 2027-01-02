using TernarySim.Circuits;
using TernarySim.Hardware.Chips;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware;

/// <summary>Reads out of the circuit what every clock cycle was spent on. The fast engine works out the same numbers from the rules of the pipeline.</summary>
public sealed partial class GateEngine
{
    private CycleProbe? _cycleProbe;

    /// <summary>
    /// The cycles this engine has counted, by cause. Cycles of instructions that are still on their way are included under what they look like now;
    /// a jump further ahead can still move them. While breakpoints or a hand-over empty the pipeline, Fetch pauses as if the pipeline were switched off.
    /// </summary>
    public CycleLedger Causes { get; } = new CycleLedger();

    // Work and finished instructions when the pipeline was last empty.
    private long _workBefore;
    private long _instructionsBefore;

    /// <summary>
    /// The pipeline has been emptied. What was in it did not finish and will be fetched again, so its fetches were no work. They are charged like the
    /// other time that is lost when the simulator takes the machine out of the circuit.
    /// </summary>
    private void DropUnfinishedWork()
    {
        long finished = _cpu.Instructions - _instructionsBefore;
        Causes.Restart();
        Causes.Reassign(CycleCause.Work, CycleCause.OneAtATime, Math.Max(0, Causes[CycleCause.Work] - _workBefore - finished));
        BeginCauses();
    }

    private void BeginCauses()
    {
        _workBefore = Causes[CycleCause.Work];
        _instructionsBefore = _cpu.Instructions;
    }

    /// <summary>To be called before the clock rises.</summary>
    private void NoteCause()
    {
        _cycleProbe ??= new CycleProbe(_simulator);
        Causes.Add(_cycleProbe.Read());
    }

    private sealed class CycleProbe
    {
        private const string Core = Board.CpuPath + "/core/";

        private readonly ICircuitSimulator _simulator;
        private readonly int[] _memoryWaits;
        private readonly int[] _dataGranted;
        private readonly int[] _direction;
        private readonly int[] _busy;
        private readonly int[] _decodeValid;
        private readonly int[] _hazard;
        private readonly int[] _doubt;
        private readonly int[] _forwarding;
        private readonly int[] _reads;
        private readonly int[] _ready;
        private readonly int[] _inFlight;
        private readonly int[] _stale;
        private readonly int[] _returning;
        private readonly int[] _pipelined;
        private readonly int[] _hold;
        private readonly int[] _letGo;
        private readonly int[] _dataWish;
        private readonly int[] _fetchWish;
        private readonly int[] _usable;
        private readonly int[] _accept;
        private readonly int[] _issue;
        private readonly int[] _moves;
        private readonly int[] _predict;
        private readonly int[] _redirect;
        private readonly int[] _takesInterrupt;
        private readonly int[] _asleep;
        private readonly int[] _trap;
        private readonly int[] _instruction;
        private readonly int[] _refused;
        private readonly int[] _forFetch;
        private readonly int[] _looksForFetch;

        public CycleProbe(ICircuitSimulator simulator)
        {
            _simulator = simulator;
            _memoryWaits = Nets(Core + "memory", "WAITS");
            _dataGranted = Nets(Board.CpuPath + "/bus/grant_data", "Y");
            // What the processor wants, not the wire outside: that one belongs to other chips from time to time.
            _direction = Nets(Board.CpuPath + "/bus/direction", "Y");
            _busy = Nets(Core + "execute", "BUSY");
            _decodeValid = Nets(Core + "fetchDecode", "VALID");
            _hazard = Nets(Core + "hazards", "STALL");
            _doubt = Nets(Core + "control/interrupt", "WAIT");
            _forwarding = Nets(Core + "hazards", "FORWARDING");
            _reads = Nets(Core + "fetch", "READ");
            _ready = Nets(Core + "fetch", "READY");
            _inFlight = Nets(Core + "fetch", "IN_FLIGHT");
            _stale = Nets(Core + "fetch/stale", "Q");
            _returning = Nets(Core + "executeMemory", "RET");
            _pipelined = Nets(Core + "control", "PIPE");
            // 2026-12-31: the debug connector has a pair of wires of its own, and the chips get the bus without emptying the pipeline.
            _hold = Nets(Core + "control", "STOP");
            _letGo = Nets("u19/master", "HLDA_IN");
            _dataWish = Nets(Board.CpuPath + "/bus", "ACCESS");
            _fetchWish = Nets(Board.CpuPath + "/bus", "FETCH");
            _usable = Nets(Core + "fetch", "VALID");
            _accept = Nets(Core + "control", "ACCEPT");
            _issue = Nets(Core + "control", "ISSUE");
            _moves = Nets(Core + "control", "MOVE_EXECUTE");
            _predict = Nets(Core + "control", "PREDICT");
            _redirect = Nets(Core + "control", "REDIRECT");
            _takesInterrupt = Nets(Core + "control", "TAKE_IRQ");
            _asleep = Nets(Core + "special", "ASLEEP");
            _trap = Nets(Core + "execute", "TRAP");
            _instruction = Nets(Core + "decodeExecute", "INSTR");
            _refused = Nets(Core + "guard", "REFUSED");
            _forFetch = Nets(Core + "translation", "FOR_FETCH");
            _looksForFetch = Nets(Core + "translation", "LOOKS_FOR_FETCH");
        }

        public CycleFacts Read()
        {
            bool decodeValid = Is(_decodeValid);
            bool pipelined = Is(_pipelined);
            bool memoryWaits = Is(_memoryWaits);
            // Only who wants the bus waits for the chip that has it. Looking up a frame, or a piece that comes from the cache, takes its time anyway.
            bool lent = Is(_letGo) && (memoryWaits ? _simulator.Read(_dataWish) != 0 : Is(_fetchWish));
            bool oneAtATime = !pipelined || Is(_hold);
            bool issues = Is(_issue) && Is(_moves);
            // A mapped program first looks up the frame. Nobody else can want the bus then, or while the first piece of an instruction comes from the cache.
            bool looksUp = Is(_looksForFetch);
            bool fetchHasBus = (!Is(_letGo) && _simulator.Read(_direction) != 0 && !Is(_dataGranted)) || looksUp || (Is(_forFetch) && Is(_reads) && !lent);
            return new CycleFacts
            {
                MemoryWaits = memoryWaits,
                FetchHasBus = fetchHasBus,
                MulDivBusy = Is(_busy),
                RegisterWait = decodeValid && Is(_hazard),
                InterruptWait = decodeValid && Is(_doubt),
                Forwarding = Is(_forwarding),
                FetchWaits = (Is(_reads) && !Is(_ready)) || looksUp,
                FetchIsLost = (Is(_inFlight) && Is(_stale)) || (Is(_returning) && !oneAtATime),
                Delivers = Is(_usable) && Is(_accept),
                Issues = issues && decodeValid,
                Predicts = Is(_predict),
                Empties = Is(_redirect) ? Reason() : null,
                TakesInterrupt = issues && Is(_takesInterrupt),
                Asleep = Is(_asleep),
                OneAtATime = oneAtATime,
                Lent = lent,
                Refused = Is(_refused),
                Moves = Is(_moves),
            };
        }

        private CycleCause Reason()
        {
            if (Is(_trap))
            {
                return CycleCause.Trap;
            }
            Instruction instruction = Instruction.Decode(
                (short)_simulator.Read(_instruction[0..9]), (short)_simulator.Read(_instruction[9..18]), (short)_simulator.Read(_instruction[18..27]));
            return instruction.Op switch
            {
                Op.Hlt => CycleCause.Asleep,
                Op.Mts => CycleCause.Flush,
                Op.Reti => CycleCause.Trap,
                _ => CycleCause.Branch,
            };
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
}
