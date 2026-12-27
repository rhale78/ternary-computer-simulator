using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Circuits;

/// <summary>The live circuit behind the circuit views. Only the machine thread touches it.</summary>
public interface ICircuitSource
{
    ICircuitSimulator Simulator { get; }

    /// <summary>Instance path of the CPU in the design, '' when the design is the CPU itself.</summary>
    string CpuPath { get; }
}

/// <summary>A circuit that runs the computer's own programs on the computer's own memory.</summary>
public interface ICircuitEngine : ICircuitSource
{
    /// <summary>True: conduction of every transistor. False: truth tables of gates.</summary>
    bool Transistors { get; set; }

    /// <summary>The processor it was built with. The caches of the computer must have the size of these.</summary>
    CpuOptions Options { get; }

    /// <summary>Takes the state of the CPU over into the circuit.</summary>
    void Load();

    /// <summary>Somebody has moved a switch at the edge of the board. The wires show it at once, also between two clock edges.</summary>
    void SeeOutside();

    /// <summary>Lets the pipeline finish and gives the state of the CPU back.</summary>
    void Store();

    /// <summary>
    /// Gives the state of the CPU back as it was before the instruction that <see cref="Peek"/> shows, without running anything. Only an instruction
    /// that memory or a device has already noticed counts as done. For a machine that stands still.
    /// </summary>
    void Rewind();

    /// <summary>Watchpoint when the last <see cref="Store"/> or <see cref="Rewind"/> finished an access that a rule asks for. Nothing else will report it.</summary>
    StopReason StopOnLeaving { get; }

    /// <summary>Quarter of the clock cycle, 0 to 3, for the clock levels -, 0, +, 0.</summary>
    int Phase { get; }

    /// <summary>Clock cycles that were really computed since the start.</summary>
    long SimulatedCycles { get; }

    /// <summary>True: idle cycles of a sleeping CPU are jumped over. False: each one is computed.</summary>
    bool SkipIdleCycles { set; }

    StopReason StepPhase();

    StopReason StepCycle();

    /// <summary>
    /// Runs one instruction, or the entry of an interrupt, with nothing else in the pipeline. Younger ones that were already under way are fetched again later.
    /// </summary>
    StopReason StepInstruction();

    /// <summary>
    /// Brings the next instruction to Execute, alone, so that all views of the circuits show the one that <see cref="Peek"/> names. Younger ones that were
    /// under way are fetched again later. The instruction has not taken effect there, and <see cref="Rewind"/> takes back even the time.
    /// </summary>
    void Approach();

    /// <returns>Halted when the CPU sleeps at the end.</returns>
    StopReason Run(long cycles);

    /// <summary>Lets time pass for a sleeping CPU.</summary>
    StopReason Sleep(long cycles);

    /// <summary>The state before the oldest unfinished instruction, without disturbing the pipeline.</summary>
    void Peek(CpuState state);

    /// <summary>
    /// From now on <see cref="Moment"/> speaks of the next instruction until that has left the pipeline, also when younger ones have come in behind it.
    /// For a pipeline that is empty.
    /// </summary>
    void Follow();

    /// <summary>Describes the present clock cycle: the instruction in Execute, or the one that is nearest to it, and the bus.</summary>
    CircuitMoment Moment();

    /// <summary>The registers of the devices that are made of gates, read from the nets of the present cycle without disturbing them.</summary>
    BoardDevices ReadDevices();

    PipelineBlock DescribePipeline(Func<Instruction, int, string> disassemble);

    /// <summary>What the circuit counted since the last call, for the statistics.</summary>
    Counters TakeCounters();

    /// <summary>Entries in one bank of a cache, 243 or 729.</summary>
    int CacheEntries { get; }

    /// <param name="which">0 instructions, 1 data.</param>
    /// <param name="destination">3 banks of <see cref="CacheEntries"/> entries, each a tag tryte and a data tryte.</param>
    /// <returns>False when this circuit has no caches.</returns>
    bool CopyCache(int which, Span<short> destination);
}
