using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Isa;

namespace TernarySim.Server.Circuits;

public enum MomentStage
{
    Fetch,
    Decode,
    Execute,
    Memory,
    Writeback,
}

/// <summary>What the CPU does with its bus pins in one clock cycle.</summary>
/// <param name="Direction">1 reads, 0 leaves the bus alone, -1 writes.</param>
/// <param name="IsCode">Fetch asks, not Memory.</param>
/// <param name="IsPort">A port of a device is meant, not memory.</param>
/// <param name="Address">On the address pins.</param>
/// <param name="Trytes">How many trytes the instruction wants, 1 to 3.</param>
/// <param name="Value">On the data pins. Nothing to rely on while a read has no answer yet, and 0 for code.</param>
/// <param name="IsReady">The answer is there, or what is written has been taken.</param>
public readonly record struct BusCycle(int Direction, bool IsCode, bool IsPort, int Address, int Trytes, int Value, bool IsReady);

/// <summary>The clock cycle that the circuits stand in, as far as the words beside them need it. All of it is read from the wires.</summary>
/// <param name="Stage">Where the instruction is that the words are about.</param>
/// <param name="Instruction">That instruction, as it is on its way through the pipeline.</param>
/// <param name="State">What it works with. PC is its address.</param>
/// <param name="Bus">The pins.</param>
/// <param name="Accesses">The instruction in Memory loads, stores or uses a port.</param>
/// <param name="Data">What it loads or stores.</param>
/// <param name="Writes">Registers that the instruction in Writeback changes.</param>
/// <param name="Pipeline">All five stages.</param>
/// <param name="IsHeld">Nothing is fetched, because steps let one instruction in at a time.</param>
public sealed record CircuitMoment(
    MomentStage Stage, Instruction Instruction, CpuState State, BusCycle Bus, bool Accesses, int Data, (string Register, int Value)[] Writes, PipelineSnapshot Pipeline, bool IsHeld);
