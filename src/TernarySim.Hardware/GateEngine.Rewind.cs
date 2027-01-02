using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware;

/// <summary>Takes the machine state out of a running pipeline without running anything.</summary>
/// <remarks>
/// <para>What an instruction changes, and when:</para>
/// <list type="bullet">
/// <item>Registers change at the end of its first cycle in Writeback, also when Memory waits and it has to stay there longer. The engine keeps the old values
/// for that case. This includes the stepped address of auto-step instructions, PUSH, POP, CALL and RET.</item>
/// <item>Flags and special registers (S, C, I, the mode, EPC, EFL, CAUSE, IVEC, CFG, SCR0, SCR1, asleep) change when it leaves Execute. So do they for EI, DI, INT,
/// RETI, HLT, MTS, illegal codes and the entry of an interrupt. All of that is inside the CPU, so the engine keeps the old values until the instruction has
/// finished, and can put them back. Emptying the caches through CFG happens there too, but it may be done twice.</item>
/// <item>Memory and ports are outside. A store, a CALL that pushes, and OUT act at the clock edge at which they leave Memory: they cannot be undone in
/// Writeback, but in Memory nothing has happened yet, even if the bus is already at work. IN acts earlier, because the device is asked as soon as READY is +,
/// while the instruction is still in Memory; the devices made of gates give their value away at the clock edge like the others.</item>
/// <item>SWP writes at that edge, too. After its first half it has only read, and can start again.</item>
/// <item>Loads, POP and RET only read memory, MUL and DIV only calculate, and jumps only move the PC. They can start again at any time.</item>
/// </list>
/// <para>So only an instruction in Writeback that wrote memory or used a port, and an IN in Memory that has its answer, must be finished. All they still have to
/// do is to write registers, and the values are there already. No clock cycle is needed for it, so nothing younger can slip through behind them.</para>
/// </remarks>
public sealed partial class GateEngine
{
    private static readonly string[] HistoryGroups = ["minus", "zero", "plus"];

    /// <summary>What Execute had not changed yet when an instruction left it, and the counters of that moment.</summary>
    private readonly record struct Before(
        bool IsKnown, int Flags, int Epc, int Efl, int Ivec, int Cfg, int Cause, int Scratch0, int Scratch1, bool Halted, long Faults, long Interrupts)
    {
        /// <summary>The page guard, if this instruction or a younger one has changed it since.</summary>
        public CpuState? Guard { get; init; }
    }

    private Tail? _tail;
    private Before _beforeMemory;
    private Before _beforeWriteback;

    /// <summary>The registers before the instruction in Writeback wrote them, when it has done so and is still there.</summary>
    private readonly int[] _registersBefore = new int[9];
    private bool _hasWritten;

    /// <summary>Clock cycle that these notes belong to. They mean nothing on a board that has been copied from another one since.</summary>
    private long _notedAt = -1;

    /// <summary>Instructions that ended in a trap of their own. They are counted when the trap is taken, before older ones have retired.</summary>
    private long _faults;

    /// <summary>The state was taken out while instructions were on their way. Before the circuit is used again they must be swept out.</summary>
    private bool _abandoned;

    /// <summary>
    /// Like <see cref="Observe"/>, but flags, special registers and the instruction count are those from before the instruction that PC shows,
    /// even if it or a younger one has changed them already. This is the state that <see cref="Rewind"/> goes back to.
    /// </summary>
    public void ObserveOldest(CpuState target)
    {
        _cpu.CopyTo(target);
        if (IsLive)
        {
            T18.Store(_simulator, Board.CpuPath, target, _guard);
            GoBefore(target, 0);
        }
    }

    /// <summary>
    /// Instructions and interrupts that lie before the instruction that is shown. A trap is counted when it is taken, but as long as an older instruction
    /// is on its way it has not moved the program on, and it could still be undone.
    /// </summary>
    public (long Instructions, long Interrupts) Progress
    {
        get
        {
            if (!IsLive)
            {
                return (_cpu.Instructions, Interrupts);
            }
            Before before = Past((_tail ??= new Tail(_simulator)).Oldest(0));
            return before.IsKnown ? (_cpu.Instructions - (_faults - before.Faults), before.Interrupts) : (_cpu.Instructions, Interrupts);
        }
    }

    /// <summary>
    /// Takes the state from before the oldest unfinished instruction out of the circuit and forgets that instruction and all younger ones. No clock cycle runs.
    /// An instruction that memory or a device has already noticed counts as finished, and so do all older ones.
    /// The next step loads the state again and starts with an empty pipeline.
    /// </summary>
    /// <param name="takeBackTime">Nothing has taken effect since somebody began to look at the next instruction: then no time has passed either.</param>
    public void Rewind(bool takeBackTime = false)
    {
        DropReplaced();
        StopOnLeaving = StopReason.Budget;
        if (!IsLive)
        {
            return;
        }
        Tail tail = _tail ??= new Tail(_simulator);
        T18.Store(_simulator, Board.CpuPath, _cpu, _guard);
        if (tail.HasHalfWritten)
        {
            // The first of two trytes in different frames is in memory already. The instruction is undone, and SWP must find the old one when it runs again.
            _computer.Memory.WriteTryte(_firstPiece.Address, _firstPiece.Old);
        }
        bool answered = _outside!.HasAnswered || _portChips.Exists((PortBehavior chip) => chip.HasAnswered);
        int finished = answered ? 2 : tail.WritebackActed ? 1 : 0;
        for (int stage = 0; stage < finished; stage++)
        {
            _cpu.Instructions += tail.Finish(stage, _cpu.Registers) ? 1 : 0;
        }
        Interrupts = GoBefore(_cpu, finished);
        StoreDevices();
        if (_access is { IsPort: false, Kind: DataAccess.Read })
        {
            // A load is undone and will be noticed when it comes again. Everything else that was noted has just been finished.
            _access = null;
        }
        StopOnLeaving = JudgeAccess();
        // The clock may stand in the middle of a cycle. That cycle never ends.
        Phase = 0;
        _abandoned = true;
        _isLive = false;
        if (takeBackTime)
        {
            TakeBackTime();
        }
        DropUnfinishedWork();
    }

    /// <summary>Sets PC to the oldest instruction from this stage on (0 Writeback, 1 Memory) and undoes what Execute has changed since then.</summary>
    /// <returns>Interrupts accepted before that instruction.</returns>
    private long GoBefore(CpuState state, int first)
    {
        Tail tail = _tail ??= new Tail(_simulator);
        int oldest = tail.Oldest(first);
        state.Pc = oldest < 0 ? _probe.FetchAddress() : tail.Address(oldest);
        Before before = Past(oldest);
        if (!before.IsKnown)
        {
            return Interrupts;
        }
        if (oldest == 0 && _hasWritten)
        {
            _registersBefore.CopyTo(state.Registers, 0);
        }
        state.Flags = before.Flags;
        state.Epc = before.Epc;
        state.Efl = before.Efl;
        state.Ivec = before.Ivec;
        state.Cfg = before.Cfg;
        state.Cause = before.Cause;
        state.Scratch0 = before.Scratch0;
        state.Scratch1 = before.Scratch1;
        state.Halted = before.Halted;
        if (before.Guard is CpuState guard)
        {
            guard.Guard.CopyTo(state.Guard, 0);
            guard.Frames.CopyTo(state.Frames, 0);
            state.GuardNext = guard.GuardNext;
            state.Frame = guard.Frame;
        }
        state.Instructions -= _faults - before.Faults;
        return before.Interrupts;
    }

    private Before Past(int oldest)
    {
        return _notedAt != _cpu.Cycles ? default : oldest switch { 0 => _beforeWriteback, 1 => _beforeMemory, _ => default };
    }

    /// <summary>To be called before the clock rises: keeps what the instructions in Execute and Writeback are about to change.</summary>
    private void NotePast()
    {
        Tail tail = _tail ??= new Tail(_simulator);
        if (tail.WritesFirstPiece(out int piece))
        {
            _firstPiece = (piece, _computer.Memory.ReadTryte(piece));
        }
        if (_notedAt != _cpu.Cycles)
        {
            ForgetPast();
        }
        _notedAt = _cpu.Cycles + 1;
        if (!tail.MovesMemory)
        {
            if (!_hasWritten && tail.Oldest(0) == 0)
            {
                tail.ReadRegisters(_registersBefore);
                _hasWritten = true;
            }
            return;
        }
        _hasWritten = false;
        _beforeWriteback = _beforeMemory;
        _beforeMemory = tail.Completes ? tail.Read(_faults, Interrupts) : default;
        if (tail.ChangesGuard)
        {
            CpuState now = new CpuState();
            T18.Store(_simulator, Board.CpuPath, now, _guard);
            _beforeMemory = _beforeMemory with { Guard = now };
            _beforeWriteback = _beforeWriteback with { Guard = _beforeWriteback.Guard ?? now };
        }
        _faults += tail.Faults ? 1 : 0;
    }

    /// <summary>Where the first tryte of a word in two frames was written, and what stood there.</summary>
    private (int Address, int Old) _firstPiece;

    private void ForgetPast()
    {
        _beforeMemory = default;
        _beforeWriteback = default;
        _hasWritten = false;
    }

    /// <summary>Puts every flip-flop back except the branch history, which is only experience and stays right.</summary>
    private void SweepOut()
    {
        int[] history = new int[27];
        for (int i = 0; i < history.Length; i++)
        {
            history[i] = _simulator.ReadRegister(HistoryPath(i));
        }
        _simulator.PowerOn();
        for (int i = 0; i < history.Length; i++)
        {
            _simulator.WriteRegister(HistoryPath(i), history[i]);
        }
    }

    private static string HistoryPath(int i)
    {
        return $"{Board.CpuPath}/core/predictor/history/group_{HistoryGroups[i / 9]}/counter{i % 9}";
    }

    /// <summary>Reads the end of the pipeline: Execute at the moment of its clock edge, Memory and Writeback.</summary>
    private sealed class Tail
    {
        private const string Core = Board.CpuPath + "/core/";

        private readonly ICircuitSimulator _simulator;
        private readonly int[][] _valid;
        private readonly int[][] _address;
        private readonly int[][] _instruction;
        private readonly int[][] _writesRd;
        private readonly int[][] _writesBase;
        private readonly int[][] _base;
        private readonly int[][] _result;
        private readonly int[][] _loaded;
        private readonly int[][] _isLoad;
        private readonly int[] _moveMemory;
        private readonly int[] _moveExecute;
        private readonly int[] _completes;
        private readonly int[] _trap;
        private readonly int[] _interrupted;
        private readonly int[] _refused;
        private readonly int[] _refusedAny;
        private readonly int[] _changesGuard;
        private readonly int[] _changesFrame;
        private readonly int[] _direction;
        private readonly int[] _pieces;
        private readonly int[] _accessing;
        private readonly int[] _second;
        private readonly int[] _accessAddress;
        private readonly int[][] _special;
        private readonly int[][] _registers;

        public Tail(ICircuitSimulator simulator)
        {
            _simulator = simulator;
            string[] stages = ["memoryWriteback", "executeMemory", "decodeExecute", "fetchDecode"];
            string[] last = stages[..2];
            int[][] Each(string[] parts, string port)
            {
                return parts.Select((string part) => Nets(part, port)).ToArray();
            }
            _valid = Each(stages, "VALID");
            _address = Each(stages, "PC");
            _instruction = Each(last, "INSTR");
            _writesRd = Each(last, "WRITES_RD");
            _writesBase = Each(last, "WRITES_BASE");
            _base = Each(last, "BASE");
            _result = Each(last, "RESULT");
            _loaded = [Nets("memoryWriteback", "LOADED"), Nets("memory", "LOADED")];
            _isLoad = [Nets("memoryWriteback", "IS_LOAD"), Nets("memory", "IS_LOAD")];
            _moveMemory = Nets("control", "MOVE_MEMORY");
            _moveExecute = Nets("control", "MOVE_EXECUTE");
            _completes = Nets("execute", "COMPLETES");
            _trap = Nets("execute", "TRAP");
            _interrupted = Nets("decodeExecute", "IRQ");
            _refused = Nets("guard", "REFUSED");
            _refusedAny = Nets("guard", "REFUSED_ANY");
            _changesGuard = Nets("special", "WRITE_GUARD");
            _changesFrame = Nets("special", "WRITE_FRAME");
            _direction = Nets("memory", "REQUEST");
            _pieces = Nets("translation/steps", "PIECES");
            _accessing = Nets("translation/steps", "ACCESSING");
            _second = Nets("translation/steps", "SECOND");
            _accessAddress = Nets("executeMemory", "ADDRESS");
            int[] Register(string name)
            {
                return simulator.Design.Find($"{Board.CpuPath}/{T18.Registers[name.ToUpperInvariant()]}").PortNets("Q").ToArray();
            }
            _special = new[] { "FLAGS", "EPC", "EFL", "IVEC", "CFG", "CAUSE", "SCR0", "SCR1", "HALTED" }.Select(Register).ToArray();
            _registers = RegisterFile.RegisterNames.Select(Register).ToArray();
        }

        public bool MovesMemory => Is(_moveMemory);

        /// <summary>The instruction in Execute goes on to Memory with this clock edge.</summary>
        public bool Completes => Is(_moveExecute) && Is(_completes);

        /// <summary>An instruction ends here with a trap: an illegal code, a division by zero, something forbidden, or in Memory a page that is not its own.</summary>
        public bool Faults => Is(_moveExecute) && Is(_trap) && (Is(_refused) || (!Is(_refusedAny) && !Is(_completes) && !Is(_interrupted)));

        /// <summary>MTS CAUSE or MTS CYC takes effect with this clock edge.</summary>
        public bool ChangesGuard => Is(_changesGuard) || Is(_changesFrame);

        /// <summary>A word in two frames is being written, and its first tryte is there already.</summary>
        public bool HasHalfWritten => WritesPieces && Is(_second);

        private bool WritesPieces => Is(_pieces) && Is(_accessing) && _simulator.Read(_direction) < 0;

        /// <summary>The first tryte of a word in two frames is on its way to memory.</summary>
        public bool WritesFirstPiece(out int address)
        {
            address = _simulator.Read(_accessAddress);
            return WritesPieces && !Is(_second);
        }

        /// <summary>The instruction in Writeback has written memory or used a port. A CALL whose condition failed has not.</summary>
        public bool WritebackActed
        {
            get
            {
                if (!Is(_valid[0]))
                {
                    return false;
                }
                int[] nets = _instruction[0];
                Op op = Instruction.Decode((short)_simulator.Read(nets.AsSpan(0, 9)), (short)_simulator.Read(nets.AsSpan(9, 9)), (short)_simulator.Read(nets.AsSpan(18, 9))).Op;
                return op is Op.In or Op.Out or Op.Swp or Op.St or Op.Stt or Op.Sta or Op.Stta or Op.Stp or Op.Sttp or Op.Stm or Op.Sttm
                    || (op == Op.Call && Is(_writesBase[0]));
            }
        }

        public int Address(int stage)
        {
            return _simulator.Read(_address[stage]);
        }

        /// <summary>The oldest stage with an instruction, or -1.</summary>
        public int Oldest(int first)
        {
            return Array.FindIndex(_valid, first, Is);
        }

        /// <summary>Does what Writeback would do with the instruction in this stage. False for a bubble.</summary>
        public bool Finish(int stage, int[] registers)
        {
            if (!Is(_valid[stage]))
            {
                return false;
            }
            int result = _simulator.Read(_result[stage]);
            if (Is(_writesBase[stage]))
            {
                registers[_simulator.Read(_base[stage]) + 4] = result;
            }
            // Second, because the main result wins when both go to the same register.
            if (Is(_writesRd[stage]))
            {
                registers[_simulator.Read(_instruction[stage].AsSpan(2, 2)) + 4] = Is(_isLoad[stage]) ? _simulator.Read(_loaded[stage]) : result;
            }
            return true;
        }

        public void ReadRegisters(int[] target)
        {
            for (int i = 0; i < target.Length; i++)
            {
                target[i] = _simulator.Read(_registers[i]);
            }
        }

        public Before Read(long faults, long interrupts)
        {
            int Get(int i)
            {
                return _simulator.Read(_special[i]);
            }
            return new Before(true, Get(0), Get(1), Get(2), Get(3), Get(4), Get(5), Get(6), Get(7), Get(8) > 0, faults, interrupts);
        }

        private bool Is(int[] nets)
        {
            return _simulator.Read(nets) > 0;
        }

        private int[] Nets(string part, string port)
        {
            return _simulator.Design.Find(Core + part).PortNets(port).ToArray();
        }
    }
}
