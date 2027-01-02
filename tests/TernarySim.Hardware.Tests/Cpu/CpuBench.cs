using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>
/// The CPU chip next to a simple memory, run in lock step with <see cref="ReferenceCpu"/>. Every completed instruction,
/// every trap and every bus write is compared as soon as it happens.
/// </summary>
public sealed class CpuBench
{
    public const int AllFeatures = 121;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<CpuOptions, Lazy<Design>> Designs = new();

    private readonly Queue<(int Pc, int[] Registers)> _inFlight = new Queue<(int Pc, int[] Registers)>();
    private readonly MemoryBehavior _behavior;
    private readonly GuardSram[]? _guard;
    private readonly Queue<(long Cycle, PipelineSnapshot Snapshot)> _trace = new Queue<(long Cycle, PipelineSnapshot Snapshot)>();
    private readonly int[] _direction;
    private readonly int[] _space;
    private int _checkedWrites;
    private int? _offered;
    private int? _accepted;
    private int? _lastOffered;
    private int _ignoredFor;
    private int _idleFor;

    /// <summary>The reference has already taken the trap for the load or store that enters the Memory stage now.</summary>
    private bool _pageFaulted;
    private bool _faultIsLater;

    public CpuBench(TestMemory memory, int configuration, int waitStates = 0, bool fastAdder = false, Random? randomWaits = null, bool largeCache = false, bool largeGuard = false)
    {
        Memory = memory;
        ReferenceMemory = memory.Clone();
        Reference = new ReferenceCpu(ReferenceMemory);
        Reference.State.BuildGuard(largeGuard);
        _guard = largeGuard ? new GuardSram[3] : null;
        _behavior = new MemoryBehavior(memory, waitStates, randomWaits);
        Simulator = new CircuitSimulator(DesignFor(new CpuOptions(fastAdder, largeCache, LargeGuard: largeGuard)), CreateMacro);
        View = new PipelineView(Simulator, "cpu");
        _direction = Simulator.Design.Find("cpu").PortNets("RW").ToArray();
        _space = Simulator.Design.Find("cpu").PortNets("SPACE").ToArray();
        Reset(configuration);
    }

    public CircuitSimulator Simulator { get; }

    public PipelineView View { get; }

    public PipelineCounters Counters { get; private set; } = new PipelineCounters();

    public TestMemory Memory { get; }

    public TestMemory ReferenceMemory { get; }

    public ReferenceCpu Reference { get; }

    /// <summary>Asleep with interrupts off and nothing left in the pipeline: the program is over.</summary>
    public bool Finished => View.Read().Halted && Reference.State.Halted && Reference.State.I <= 0 && _inFlight.Count == 0;

    /// <summary>Interrupts taken so far.</summary>
    public int Interrupts { get; private set; }

    public int Traps { get; private set; }

    public int Instructions { get; private set; }

    /// <summary>The last cycles in words.</summary>
    public string Trace => string.Join("\n", _trace.Select(((long Cycle, PipelineSnapshot Snapshot) t) => Describe(t.Cycle, t.Snapshot)));

    /// <summary>
    /// The next instruction was written by the program and the caches have not been emptied since, so by the rules
    /// nobody can say whether the old or the new one runs.
    /// </summary>
    public bool NextIsUnpredictable => Reference.NextWasChanged;

    private IMacroBehavior CreateMacro(InstanceNode node)
    {
        IMacroBehavior? behavior = T18.CreateMacro(node);
        if (behavior is GuardSram guard)
        {
            _guard![PageGuard.GroupOf(node.Path)] = guard;
        }
        return behavior ?? _behavior;
    }

    private static Design DesignFor(CpuOptions options)
    {
        return Designs.GetOrAdd(options, (CpuOptions o) => new Lazy<Design>(() => Design.Elaborate(BuildBench(o)))).Value;
    }

    public void Reset(int configuration)
    {
        Simulator.Set("CFG", configuration);
        Simulator.Set("RST", 1);
        Simulator.Step();
        Simulator.Step();
        Simulator.Set("RST", -1);
        Simulator.Settle();
        Reference.State.Cfg = configuration;
        Counters = new PipelineCounters();
        _idleFor = 0;
    }

    /// <summary>Presses the reset button at whatever moment this is. Memory keeps what it has; everything else starts again.</summary>
    public void PressReset(int configuration)
    {
        Simulator.Set("CFG", configuration);
        Simulator.Set("RST", 1);
        Simulator.Step();
        _behavior.Abandon();
        Check(0, Simulator.Read(_direction), "RW during reset");
        Memory.Writes.Clear();
        ReferenceMemory.CopyFrom(Memory);
        _checkedWrites = 0;
        _inFlight.Clear();
        _accepted = null;
        _pageFaulted = false;
        _ignoredFor = 0;
        _idleFor = 0;
        Reference.Reset(configuration);
        CheckSpecials();
        for (int i = -4; i <= 4; i++)
        {
            Check(0, Simulator.ReadRegister("cpu/" + T18.Registers[Disassembler.RegisterName(i)]), Disassembler.RegisterName(i) + " after a reset");
        }
        Check(Reference.State.Pc, Simulator.ReadRegister("cpu/" + T18.Registers["PC"]), "PC after a reset");
        Simulator.Set("RST", -1);
        Simulator.Settle();
    }

    /// <summary>Offers an interrupt, or takes the offer back when <paramref name="vector"/> is null.</summary>
    public void OfferInterrupt(int? vector)
    {
        Simulator.Set("IRQ", vector.HasValue ? 1 : -1);
        Simulator.Set("VEC", vector ?? 0);
        if (vector != _offered)
        {
            _ignoredFor = 0;
        }
        _offered = vector;
    }

    /// <summary>One clock cycle with all checks.</summary>
    public PipelineSnapshot Step()
    {
        Simulator.Settle();
        PipelineSnapshot now = View.Read();
        Counters.Add(now);
        _trace.Enqueue((Counters.Cycles, now));
        if (_trace.Count > 14)
        {
            _trace.Dequeue();
        }
        CheckPins(now);
        CheckInterruptRules(now);
        bool committed = false;
        int hardwareCycles = Simulator.ReadRegister("cpu/" + T18.Registers["CYC"]);
        if (_pageFaulted && _faultIsLater)
        {
            Check(0, now.Trap ?? 0, "trap before the second page was asked for");
            // Without MAP the guard is asked for the second page only when Memory has the bus. A fetch that is on its way ends first, and so does a loan.
            _faultIsLater = !Reference.WasMapped && (now.Bus == BusUse.Fetch || Simulator.Get("HLDA") > 0);
        }
        else if (_pageFaulted)
        {
            Check(Reference.State.Epc, now.Memory.Address, "address of the load or store that the guard stops");
            Check(LowTrits(Reference.State.Cause, 4), now.Trap ?? 0, "vector of the page fault");
            _pageFaulted = false;
            _accepted = null;                   // an interrupt in Execute has to ask again
            Traps++;
            committed = true;
        }
        else if (now.Trap == -6 && !now.Completes)
        {
            // The page of the next instruction is missing. The pipeline is empty then.
            Demand(!Reference.Step() && Reference.FetchFaulted, "The page of the next instruction is in the guard.");
            Traps++;
            committed = true;
        }
        else if (now.Trap.HasValue && now.Execute.Interrupt)
        {
            Check(Reference.State.Pc, now.Execute.Address, "interrupt return address");
            Demand(Reference.State.I > 0, "An interrupt was taken while they were switched off.");
            Check(_accepted!.Value, now.Trap.Value, "vector of the interrupt");
            Reference.Interrupt(now.Trap.Value);
            Interrupts++;
            _accepted = null;
            committed = true;
        }
        else if (now.Completes)
        {
            Check(Reference.State.Pc, now.Execute.Address, "address of the instruction in Execute");
            Assert.False(Reference.State.Halted, "An instruction ran while the reference is halted.");
            Reference.CycleCounter = hardwareCycles;
            CountIgnoredInterrupt(now.Execute.Instruction.Op);
            bool isInstruction = Reference.Step();
            _pageFaulted = Reference.PageFaulted;
            _faultIsLater = Reference.FaultedLater;
            Check(isInstruction || _pageFaulted ? 1 : 0, now.Trap is < 0 and >= -5 && now.Execute.Instruction is not { Op: Op.Int, IsLegal: true } ? 0 : 1, "trap instead of an instruction");
            Traps += now.Trap.HasValue ? 1 : 0;
            if (isInstruction)
            {
                Instructions++;
                _inFlight.Enqueue((now.Execute.Address, (int[])Reference.Registers.Clone()));
            }
            committed = !_pageFaulted;
        }
        _idleFor = committed || now.Retires || now.Halted || now.Held ? 0 : _idleFor + 1;
        Demand(_idleFor < 100, "Nothing has happened for 100 cycles.");
        Simulator.Step();
        if (committed)
        {
            CheckSpecials();
        }
        if (now.Retires)
        {
            Demand(_inFlight.Count > 0, "More instructions retired than were executed.");
            (int pc, int[] expected) = _inFlight.Dequeue();
            Check(pc, now.Writeback.Address, "address of the retiring instruction");
            for (int i = 0; i < 9; i++)
            {
                string name = Disassembler.RegisterName(i - 4);
                Check(expected[i], Simulator.ReadRegister("cpu/" + T18.Registers[name]), $"{name} after the instruction at {pc}");
            }
        }
        CheckWrites();
        return now;
    }

    public void Run(int cycles)
    {
        for (int i = 0; i < cycles; i++)
        {
            Step();
        }
    }

    /// <summary>Runs until the processor sleeps in HLT with everything finished.</summary>
    public void RunToHalt(int limit = 20000)
    {
        for (int i = 0; i < limit; i++)
        {
            PipelineSnapshot now = Step();
            if (now.Halted && _inFlight.Count == 0)
            {
                CheckEnd();
                return;
            }
        }
        Assert.Fail(Explain($"No HLT within {limit} cycles."));
    }

    /// <summary>Raises STOP and runs until the pipeline is empty.</summary>
    public void Drain(int limit = 500)
    {
        // A chip that still has the bus would keep the last store waiting.
        Simulator.Set("HOLD", -1);
        Simulator.Set("STOP", 1);
        for (int i = 0; i < limit; i++)
        {
            if (Step().Held)
            {
                Assert.Empty(_inFlight);
                return;
            }
        }
        Assert.Fail(Explain("STOPPED never came."));
    }

    public void Release()
    {
        Simulator.Set("STOP", -1);
    }

    /// <summary>
    /// Hand-over to another engine and back, at whatever moment this is: hold, take the state out, reset the whole chip,
    /// put the state back, go on.
    /// </summary>
    public void HandOver()
    {
        Drain();
        CpuState state = new CpuState();
        T18.Store(Simulator, "cpu", state, _guard);
        CpuState expected = Reference.State;
        Assert.Equal(expected.Registers, state.Registers);
        Check(expected.Pc, state.Pc, "PC after draining");
        CheckSpecials();
        Simulator.Set("CFG", -expected.Cfg);
        Simulator.Set("RST", 1);
        Simulator.Step();
        Simulator.Set("RST", -1);
        Simulator.Set("CFLUSH", 1);
        Simulator.Step();
        Simulator.Set("CFLUSH", -1);
        Assert.True(View.Read().Held);
        T18.Load(Simulator, "cpu", state, _guard);
        Assert.True(View.Read().Held);
        Release();
    }

    /// <summary>Lets the pipeline run empty and goes on in quite another state.</summary>
    public void MoveTo(CpuState state)
    {
        Drain();
        state.CopyTo(Reference.State);
        T18.Load(Simulator, "cpu", state, _guard);
        CheckSpecials();
        _ignoredFor = 0;
        Release();
    }

    /// <summary>Compares all of memory and all writes.</summary>
    public void CheckEnd()
    {
        Assert.Equal(ReferenceMemory.Writes.Count, Memory.Writes.Count);
        foreach (KeyValuePair<int, short> cell in ReferenceMemory.Cells)
        {
            Check(cell.Value, Memory[cell.Key], $"memory at {cell.Key}");
        }
    }

    private void CheckSpecials()
    {
        CpuState expected = Reference.State;
        CpuState actual = new CpuState();
        T18.Store(Simulator, "cpu", actual, _guard);
        Check(expected.Flags, actual.Flags, "FLAGS");
        Check(expected.Epc, actual.Epc, "EPC");
        Check(expected.Efl, actual.Efl, "EFL");
        Check(expected.Cause, actual.Cause, "CAUSE");
        Check(expected.Ivec, actual.Ivec, "IVEC");
        Check(expected.Cfg, actual.Cfg, "CFG");
        Check(expected.Scratch0, actual.Scratch0, "SCR0");
        Check(expected.Scratch1, actual.Scratch1, "SCR1");
        Check(string.Join(' ', expected.Guard), string.Join(' ', actual.Guard), "the page guard");
        Check(expected.GuardNext, actual.GuardNext, "NEXT of the page guard");
        // A reset empties the entries of the large guard and leaves the frames in their memory cells, where nobody asks for them any more.
        Check(string.Join(' ', FramesInUse(expected)), string.Join(' ', FramesInUse(actual)), "the frames of the page guard");
        Check(expected.Frame, actual.Frame, "FRAME of the page guard");
        Check(expected.Halted ? 1 : 0, actual.Halted ? 1 : 0, "HALTED");
    }

    private IEnumerable<int> FramesInUse(CpuState state)
    {
        return state.Frames.Select((int frame, int i) => _guard is null || state.Guard[i] != CpuState.NoPage ? frame : 0);
    }

    private void CheckWrites()
    {
        while (_checkedWrites < Memory.Writes.Count)
        {
            Demand(_checkedWrites < ReferenceMemory.Writes.Count, $"Unexpected write {Memory.Writes[_checkedWrites]}.");
            BusWrite expected = ReferenceMemory.Writes[_checkedWrites];
            BusWrite actual = Memory.Writes[_checkedWrites];
            Demand(expected == actual, $"Write number {_checkedWrites}: expected {expected}, got {actual}.");
            _checkedWrites++;
        }
    }

    private static int LowTrits(int value, int count)
    {
        return Enumerable.Range(0, count).Sum((int i) => T3.GetTrit(value, i) * T3.Pow3(i));
    }

    private void Check<T>(T expected, T actual, string what)
    {
        if (!Equals(expected, actual))
        {
            Assert.Fail(Explain($"{what}: expected {expected}, the gates have {actual}."));
        }
    }

    private void Demand(bool holds, string otherwise)
    {
        if (!holds)
        {
            Assert.Fail(Explain(otherwise));
        }
    }

    private string Explain(string problem)
    {
        return problem + " Last cycles:\n" + Trace;
    }

    /// <summary>Rules of docs/spec/05-circuits.md, section 4, that hold in every cycle.</summary>
    private void CheckPins(PipelineSnapshot now)
    {
        Demand(!Simulator.HasConflict, "Two drivers fight on the data bus.");
        int direction = Simulator.Read(_direction);
        Demand(!now.Held || direction == 0, "The bus is in use while STOPPED is +.");
        Demand(Simulator.Read(_space) != 0, "SPACE has no meaning.");
    }

    /// <summary>An interrupt must have been offered when it was accepted, and nothing that could switch it off may still be on its way.</summary>
    private void CheckInterruptRules(PipelineSnapshot now)
    {
        if (now.Execute.Interrupt && _accepted is null)
        {
            _accepted = _lastOffered;
            Demand(_accepted.HasValue, "An interrupt was accepted that nobody offered.");
            Demand(!(ReferenceMemory.Writes.Skip(_checkedWrites).Any((BusWrite w) => w.Port)), "An interrupt overtook a port write.");
        }
        _lastOffered = _offered;
    }

    /// <summary>
    /// An interrupt that stays on offer is taken as soon as the instruction in Execute is done. Instructions that may switch
    /// interrupts on or off do not put it off: the one after them waits in Decode until that is known.
    /// </summary>
    private void CountIgnoredInterrupt(Op op)
    {
        bool excused = _offered is null || Reference.State.I <= 0 || op is Op.Hlt or Op.Reti;
        _ignoredFor = excused ? 0 : _ignoredFor + 1;
        Demand(_ignoredFor <= 1, "An interrupt is kept waiting.");
    }

    private static string Describe(long cycle, PipelineSnapshot now)
    {
        string Show(StageView stage)
        {
            return stage.Interrupt ? "IRQ" : stage.Valid ? $"{stage.Address}:{Disassembler.Format(stage.Instruction, stage.Address)}" : "-";
        }
        List<string> notes = new List<string>();
        void Note(bool when, string text)
        {
            if (when)
            {
                notes.Add(text);
            }
        }
        Note(now.HazardStall, "hazard");
        Note(now.MulDivBusy, "muldiv");
        Note(now.MemoryWaits, "memwait");
        Note(now.FetchWaits, "fetchwait");
        Note(now.FetchIsStale, "stale");
        Note(now.PredictsTaken, "predict");
        Note(now.Redirects, $"goto {now.RedirectTarget}");
        Note(now.Trap.HasValue, $"trap {now.Trap}");
        Note(now.ForwardA != ForwardSource.Register, "A<" + now.ForwardA);
        Note(now.ForwardB != ForwardSource.Register, "B<" + now.ForwardB);
        Note(now.Bus != BusUse.Idle, "bus " + now.Bus);
        Note(now.Halted, "asleep");
        return $"{cycle,5} | {string.Join(" | ", now.Stages.Select(Show))} | {string.Join(", ", notes)}";
    }

    private static ModuleDef BuildBench(CpuOptions options)
    {
        ModuleBuilder b = new ModuleBuilder("CpuBench");
        Sig data = b.Wire("data_bus", 27);
        Sig ready = b.Wire("ready", 1, NetRole.Control, true);
        ModuleInstance cpu = b.Add(T18.Build(options), "cpu",
            ("READY", ready), ("IRQ", b.Input("IRQ", 1, NetRole.Control, true)), ("VEC", b.Input("VEC", 4)), ("HOLD", b.Input("HOLD", 1, NetRole.Control, true)), ("STOP", b.Input("STOP", 1, NetRole.Control, true)),
            ("CFLUSH", b.Input("CFLUSH", 1, NetRole.Control, true)), ("CDROP", b.Input("CDROP", 1, NetRole.Control, true)), ("CFG", b.Input("CFG", 5)), ("D", data));
        MacroDef memory = new MacroDef("BenchMemory",
        [
            new PortDef("A", PortDirection.In, 18), new PortDef("RW", PortDirection.In), new PortDef("SIZE", PortDirection.In), new PortDef("SPACE", PortDirection.In, 1, NetRole.Control, true),
            new PortDef("D", PortDirection.InOut, 27, NetRole.Data, false, true), new PortDef("READY", PortDirection.Out, 1, NetRole.Control, true),
        ], ["D"]);
        ModuleInstance ram = b.Add(memory, "memory", ("A", cpu["A"]), ("RW", cpu["RW"]), ("SIZE", cpu["SIZE"]), ("SPACE", cpu["SPACE"]), ("D", data));
        b.Drive(ready, ram["READY"]);
        b.Output("HLDA", cpu["HLDA"]);
        b.Output("STOPPED", cpu["STOPPED"]);
        b.Output("HALTED", cpu["HALTED"]);
        b.Output("RETIRE", cpu["RETIRE"]);
        return b.Build();
    }

    /// <summary>Answers after a number of wait states and checks that the CPU keeps its request steady meanwhile.</summary>
    private sealed class MemoryBehavior : IMacroBehavior
    {
        private readonly TestMemory _memory;
        private readonly Random? _random;
        private int _waits;
        private int _count;
        private (int Address, int Direction, int Size, int Space) _request;
        private MacroPort _address = null!;
        private MacroPort _direction = null!;
        private MacroPort _size = null!;
        private MacroPort _space = null!;
        private MacroPort _data = null!;
        private MacroPort _ready = null!;

        public MemoryBehavior(TestMemory memory, int waits, Random? random)
        {
            _memory = memory;
            _waits = waits;
            _random = random;
        }

        /// <summary>A reset ends whatever was going on.</summary>
        public void Abandon()
        {
            _count = 0;
        }

        public void Bind(MacroPins pins)
        {
            _address = pins["A"];
            _direction = pins["RW"];
            _size = pins["SIZE"];
            _space = pins["SPACE"];
            _data = pins["D"];
            _ready = pins["READY"];
        }

        public void Evaluate()
        {
            int direction = _direction.Read();
            bool ready = direction != 0 && _count >= _waits;
            _ready.Drive(ready ? 1 : -1);
            if (direction <= 0)
            {
                _data.Release();
                return;
            }
            _data.Enable();
            int size = _size.Read();
            for (int lane = 0; lane < 3; lane++)
            {
                // Rubbish until the answer is due, and on lanes nobody asked for.
                int value = 4444 + lane;
                if (ready && lane <= size + 1)
                {
                    int address = _address.Read();
                    int word = _memory.PeekPort(address);
                    value = _space.Read() > 0 ? _memory[T3.Wrap18((long)address + lane)] : lane == 0 ? T3.Lo(word) : T3.Hi(word);
                }
                _data.Drive(9 * lane, 9, value);
            }
        }

        public void ClockEdge()
        {
            int direction = _direction.Read();
            if (direction == 0)
            {
                Assert.True(_count == 0, "The CPU abandoned a bus transaction.");
                return;
            }
            (int Address, int Direction, int Size, int Space) request = (_address.Read(), direction, _size.Read(), _space.Read());
            Assert.True(_count == 0 || request == _request, $"The CPU changed its request from {_request} to {request}.");
            _request = request;
            if (_count < _waits)
            {
                _count++;
                return;
            }
            _count = 0;
            _waits = _random?.Next(0, 5) ?? _waits;
            if (request.Space < 0)
            {
                Assert.Equal(0, request.Size);
                if (direction > 0)
                {
                    _memory.ReadPort(request.Address);
                }
                else
                {
                    _memory.WritePort(request.Address, T3.Join(_data.Read(0, 9), _data.Read(9, 9)));
                }
            }
            else if (direction < 0)
            {
                Assert.InRange(request.Size, -1, 0);
                _memory.Write(request.Address, _data.Read(0, 9));
                if (request.Size == 0)
                {
                    _memory.Write(T3.Wrap18(request.Address + 1L), _data.Read(9, 9));
                }
            }
        }
    }
}
