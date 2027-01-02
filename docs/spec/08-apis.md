# 08. C# seams between projects

Agreed signatures, so that parts can be written at the same time. Owners may add members freely. Renaming or removing something listed here needs a matching edit in this file.

## Core and Isa (done)

`T3`, `CpuState`, `ISectorStore`, `IHostFiles`, `HostError`; `InstructionSet`, `Instruction`, `Semantics`, `Disassembler`.

## Toolchain

```csharp
namespace TernarySim.Toolchain;
public sealed record SourceText(string Path, string Text);
public sealed record Diagnostic(string File, int Line, string Message, bool IsError);
public delegate SourceText? IncludeLoader(string name, string? includedFrom);

namespace TernarySim.Toolchain.Formats;
public sealed class ExecutableFile
{
    public required short[] Image { get; init; }        // text + data, linked at 0 (or at AbsoluteBase)
    public int EntryOffset { get; init; }
    public int TextSize { get; init; }
    public int BssSize { get; init; }
    public int StackSize { get; init; }
    public int[] Relocations { get; init; }             // image offsets of words
    public short[] ToTrytes();                          // the .EXE layout of 03-toolchain.md
    public static ExecutableFile Parse(ReadOnlySpan<short> trytes);
}
public sealed class SymbolFile                          // the .SYM layout
{
    public string ToText();
    public static SymbolFile Parse(string text);
    public (string File, int Line)? LineAt(int offset);
    public (string Name, int Offset)? SymbolAt(int offset);   // nearest symbol at or below
    public int? Find(string name);
    public IReadOnlyList<int> OffsetsOfLine(string file, int line);
}

namespace TernarySim.Toolchain.Asm;
public sealed class AssemblerOptions
{
    public int? AbsoluteBase { get; init; }             // ROM, boot sector, kernel
    public bool DropUnused { get; init; } = true;       // .func blocks nobody refers to
    public string EntrySymbol { get; init; } = "_start";
    public IncludeLoader? Include { get; init; }
}
public sealed record AssemblyOutput(bool Success, IReadOnlyList<Diagnostic> Diagnostics, ExecutableFile? Program, SymbolFile? Symbols);
public static class Assembler { public static AssemblyOutput Assemble(IReadOnlyList<SourceText> sources, AssemblerOptions options); }

namespace TernarySim.Toolchain.C;
public sealed class CompilerOptions
{
    public IncludeLoader? Include { get; init; }
    public IReadOnlyDictionary<string, string> Defines { get; init; }
    public bool Optimize { get; init; } = true;         // false: plain code that follows the source, for teaching
    public string? UnitName { get; init; }              // added to private names; default: the file name
    // TakenNames and DecorateStatics keep private names of several files apart; ProgramBuilder uses them.
}
public sealed record CompilerOutput(bool Success, IReadOnlyList<Diagnostic> Diagnostics, string Assembly);   // plus PublicSymbols, StaticSymbols, ExternalSymbols, MentionedInAssembly
public static class TernCompiler { public static CompilerOutput Compile(SourceText source, CompilerOptions options); }

namespace TernarySim.Toolchain;
public static class ProgramBuilder
{
    // .c and .asm sources in, one program out. libFolder holds crt0.asm, the headers and the library sources.
    public static AssemblyOutput Build(IReadOnlyList<SourceText> sources, string libFolder, AssemblerOptions? options = null, bool withRuntime = true, bool optimize = true);
    // The whole C library except crt0.asm as one assembly text: LIBC.ASM.
    public static CompilerOutput CompileLibrary(string libFolder);
}
```

## Machine

```csharp
namespace TernarySim.Machine;
public sealed class MemorySystem
{
    public const int RamMax = 797161, RomCentre = -1594323, VramCentre = 1594323;
    public const int UpperCentre = 4782969, UpperMin = 2391485, UpperMax = 7174453;
    public short[] Ram { get; }   // index = address + RamMax
    public short[] Rom { get; }   // index = address - RomCentre + 9841
    public short[] Vram { get; }  // index = address - VramCentre + 88573
    public int ReadTryte(int address);
    public int ReadWord(int address);
    public void WriteTryte(int address, int value);
    public void WriteWord(int address, int value);
    public void ArraysChanged();                        // call it after writing to the arrays directly
}
public sealed record ComputerOptions
{
    public short[]? Rom { get; init; }                  // 19,683 trytes, or shorter and padded
    public ISectorStore? Disk { get; init; }
    public IHostFiles? HostFiles { get; init; }
    public TimeProvider Time { get; init; } = TimeProvider.System;
    public int WaitStates { get; init; } = 2;
    public int Switches { get; init; } = Computer.AllFeatures; // CFG after a reset
    public int? RandomSeed { get; init; }
}
public sealed class Computer
{
    public Computer(ComputerOptions options);
    public MemorySystem Memory { get; }
    public CpuState Cpu { get; }
    public InterruptController Interrupts { get; }
    public TimerDevice Timer { get; }
    public KeyboardDevice Keyboard { get; }             // Press(code, character, shift, ctrl, alt), Release(...)
    public MouseDevice Mouse { get; }                   // Update(col, row, px, py, buttons, wheel)
    public VideoDevice Video { get; }                   // Mode, Start, Cursor, Shape, Border, Palette, PictureTrytes(mode)
    public DiskController Disk { get; }
    public HostBridge Host { get; }
    public SerialPort Serial { get; }                   // Cable: Plug, Receive(tryte), TryTakeSent(out tryte), Waiting, Dropped, Damaged, Sent, Received
    public NetworkPort Network { get; }                 // Cable: Station, Receive(frame), TryTakeSent(out frame), Waiting, Dropped, Damaged, Sent, Received
    public ClockDevice Clock { get; }                   // Sync, Now, Difference, Battery, SyncNow(), SyncWhenDue()
    public SoundDevice Sound { get; }
    public SystemPort System { get; }                   // DebugText event, ProgramEvent event, PostCode, PowerRequest
    public int ReadPort(int port);
    public void WritePort(int port, int value);
    public void Advance(long cycles);                   // timer, disk, serial and network progress
    public bool InterruptPending { get; }
    public int InterruptVector { get; }                 // -10 - line
    public void Reset();
}
public enum StopReason { Budget, Breakpoint, Watchpoint, Halted, PowerOff, Reset, Trap }
public sealed class FastEngine
{
    public FastEngine(Computer computer);
    public BreakpointSet Breakpoints { get; }           // code addresses; data ranges for read, write, change; optional condition
    public StopReason Run(long maxCycles);              // while halted, time passes up to the next timer, disk, serial or network event; stops at once when only the host can wake the CPU
    public StopReason Step();                           // one instruction or interrupt
    public bool StepBack();                             // CPU and memory only, needs Recording
    public bool Recording { get; set; }
    public bool ExactTiming { get; set; }               // default true; false is faster and counts cycles roughly
    public bool StopOnFault { get; set; }               // Trap after an illegal instruction or division by zero
    public EngineStatistics Statistics { get; }
    public long CyclesUntilNextEvent { get; }           // how long a halted machine may sleep
    public IEnumerable<int> CachedAddresses(bool data); // trytes held by the instruction or the data cache
}
public static class Snapshot
{
    public static byte[] Save(Computer computer);       // version 2, reads 1 too; without disk contents, open host files, caches and branch history
    public static void Restore(Computer computer, ReadOnlySpan<byte> snapshot);
    public static void Copy(Computer from, Computer to); // the same without packing; the source is only read
}
```

## Hardware

```csharp
namespace TernarySim.Hardware;
public sealed record CpuOptions(bool FastAdder = false, bool LargeCache = true, bool EveryGate = false, bool LargeGuard = false);
public static class T18
{
    public static ModuleDef Build(CpuOptions options);
    public static IReadOnlyDictionary<string, string> Registers { get; }   // "A", "PC", "S", "IVEC" ... -> register path inside the CPU
    public static IMacroBehavior? CreateMacro(InstanceNode node);          // the cache memories; null for any other part
    // Load only while STOPPED is +; Store gives a consistent state only then. After a change of memory, hold CFLUSH at + for one cycle before releasing STOP.
    public static void Load(ICircuitSimulator simulator, string cpuPath, CpuState state);
    public static void Store(ICircuitSimulator simulator, string cpuPath, CpuState state);
}
public sealed class PipelineView                         // reads a running simulator, changes nothing
{
    public PipelineView(ICircuitSimulator simulator, string cpuPath);
    public PipelineSnapshot Read();                      // Stages (address, trytes, valid), stalls, ForwardA/B, guesses, caches, bus
}
public sealed class PipelineCounters                     // adds snapshots up: Cycles, Instructions, stalls, hits, CyclesPerInstruction
{
    public void Add(PipelineSnapshot now);
}
public static class Board
{
    public const string CpuPath = "u1";
    public static ModuleDef Build(CpuOptions options);   // the top module TERN1 (TERN1Fast with carry-select adders, TERN1Small with small caches, TERN1FastSmall with both)
    public static Design Elaborate(CpuOptions options);  // the same expanded, made once and shared
    public static IMacroBehavior CreateMacro(InstanceNode node, Computer computer);
}
public enum CircuitLevel { Gates, Transistors }
public sealed class GateEngine                           // the board running on the machine's memory and devices
{
    public GateEngine(Computer computer, CpuOptions options, CircuitLevel level = CircuitLevel.Gates);
    public Design Design { get; }
    public ICircuitSimulator Simulator { get; }
    public BreakpointSet Breakpoints { get; set; }       // may be the fast engine's set; then a stop of one engine is not repeated when the other goes on
    public bool IsLive { get; }                          // true: the circuit holds the state; false after Store and after Computer.Reset or Snapshot.Restore. Every step loads it when needed
    public void Load();                                  // Computer.Cpu, timer, interrupts -> registers, pipeline empty
    public bool Store();                                 // drain with HOLD, registers -> Computer. Call it before anyone else uses Computer.Cpu
    public void Observe(CpuState target);                // the registers as they are now, without draining
    public void Reset();                                 // resets the computer and presses the board's reset button
    public StopReason StepPhase();                       // a quarter cycle; Phase 0..3 = clock -, 0, +, 0
    public StopReason StepCycle();
    public StopReason StepInstruction();                 // until one leaves the pipeline or an interrupt is taken; Halted when nothing on the board can wake the CPU
    public StopReason Run(long maxCycles);
    public void CopyFrom(GateEngine other);              // every flip-flop, cache and transaction of another board of the same design; its computer must be a copy already
    public void WarmFrom(FastEngine engine);             // caches and branch history of the fast engine, after Load
    public bool SkipIdleCycles { get; set; }             // default true: Run does not compute the cycles spent in HLT one by one
    public PipelineView Pipeline { get; }                // what each stage holds, stalls, forwards, cache activity
    public IReadOnlyList<CacheSram> InstructionCache { get; }   // banks -, 0, +; also DataCache
}
```

## Storage

```csharp
namespace TernarySim.Storage;
public static class TryteText { public static short[] Encode(string text); public static string Decode(ReadOnlySpan<short> trytes); }
public static class TryteFile { public static short[] Read(string path); public static void Write(string path, ReadOnlySpan<short> trytes); }   // host .EXE files: 2 bytes per tryte
public sealed class MemoryDisk : ISectorStore { public MemoryDisk(int sectors = 19683); public void Save(string path); public static MemoryDisk Load(string path); }
public sealed class DiskFile : ISectorStore, IDisposable { public DiskFile(string path, bool readOnly = false); public void Flush(); public static void Create(string path, ISectorStore source); }   // 2 bytes per tryte
public sealed class HostFolder : IHostFiles, IDisposable { public HostFolder(string root); public void CloseAll(); }   // CloseAll on reset: saves open text files
public sealed record TfsEntry(string Name, int Attributes, int Start, int Size, DateTime Stamp) { public bool IsDirectory { get; } }
public sealed class TfsVolume
{
    public static TfsVolume Format(ISectorStore store, string label);
    public static TfsVolume Open(ISectorStore store);
    public IReadOnlyList<TfsEntry> List(string path);
    public bool Exists(string path);
    public short[] ReadFile(string path);
    public void WriteFile(string path, ReadOnlySpan<short> data, DateTime? stamp = null);   // creates missing directories
    public string ReadText(string path);
    public void WriteText(string path, string text, DateTime? stamp = null);
    public void MakeDirectory(string path);
    public void Delete(string path);
    public void Rename(string from, string to);
    public void SetAttributes(string path, int attributes);
    public string Label { get; }
    public int TotalSectors { get; }
    public int FreeSectors { get; }
    public void InstallBoot(ReadOnlySpan<short> code);                                       // keeps the parameter block
    public void InstallKernel(ReadOnlySpan<short> image, int loadAddress, int entryAddress);
    public IReadOnlyList<string> Check();                                                     // consistency problems
}
public sealed class TfsException : IOException { public int Code { get; } }                    // error codes of 04-os.md
public sealed class AppDatabase : IDisposable { public AppDatabase(string path); }          // SQLite: settings, snapshots, progress, diagnostics
```

## SystemImage

```csharp
namespace TernarySim.SystemImage;
public sealed record SystemBuildResult(bool Success, IReadOnlyList<Diagnostic> Diagnostics, short[] Rom, MemoryDisk Disk, SymbolFile KernelSymbols, SymbolFile RomSymbols);   // also Bootable, FailedPrograms, ErrorText
public static class SystemBuilder { public static SystemBuildResult Build(string osFolder); }
public sealed class HeadlessSession                      // boots the machine without a browser, for tests and the CLI
{
    public HeadlessSession(short[] rom, ISectorStore disk, IHostFiles? hostFiles = null);
    public Computer Computer { get; }
    public FastEngine Engine { get; }
    public string Screen { get; }                        // 25 lines of the visible text page
    public void Type(string text);                       // \n is Enter; keys are fed as fast as the program reads them
    public void Press(int keyCode, char character = '\0', bool shift = false, bool ctrl = false, bool alt = false);
    public bool RunUntil(Func<HeadlessSession, bool> condition, long maxCycles = 400_000_000);
    public string ConsoleText(int console);              // console 0..2, visible or not
    public string Log { get; }                           // what the kernel wrote to the DEBUG port
    public bool RunUntilScreenContains(string text, long maxCycles = 400_000_000);
}
```
