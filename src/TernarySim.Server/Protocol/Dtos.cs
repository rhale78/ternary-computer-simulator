using System.Text.Json;
using System.Text.Json.Serialization;
using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Server.Machine;

namespace TernarySim.Server.Protocol;

// REST shapes of web/src/net/protocol.ts. Properties the browser declares with '?' are left out when null.

/// <param name="Doc">What the pin is for, in one or two sentences. Left out where nobody has written it down.</param>
public sealed record PortDto(
    string Name,
    string Direction,
    int Width,
    string Role,
    bool Binary,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Doc);

public sealed record CellTotals(int Gates, int Flops, int Transistors);

public sealed record NetDto(int Id, string Name, int Width, string Role, bool Binary, int Offset);

public sealed record InstanceDto(string Name, string Cell, string Title, string Kind, Dictionary<string, int[][]> Connections);

public sealed record AliasDto(int[][] Target, int[][] Source);

public sealed record CellDto
{
    public required string Name { get; init; }

    public required string Title { get; init; }

    public required string Summary { get; init; }

    public required string Doc { get; init; }

    public required string Kind { get; init; }

    public required PortDto[] Ports { get; init; }

    public required CellTotals Totals { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NetDto[]? Nets { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, int>? PortNets { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InstanceDto[]? Instances { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AliasDto[]? Aliases { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? VectorOf { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Symbol { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Inputs { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int[]? Table { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Value { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Part { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PartValue { get; init; }
}

public sealed record DesignDto(
    string Hash,
    string Top,
    string Cpu,
    int Gates,
    int Flops,
    int Nets,
    int Transistors,
    int Depth,
    double MaxHz,
    string[] CriticalPath,
    double GateHz,
    double TransistorHz);

public sealed record TransistorNode(int Id, string Name, string Kind, int? Level, string Meaning);

public sealed record TransistorDevice(
    int Id, string Name, string Type, string Threshold, string Group, int Gate, int Drain, int Source,
    double X, double Y, bool Mirrored, bool Rotated);

public sealed record TransistorWire(int Node, double[] Points);

public sealed record TransistorDot(int Node, double X, double Y);

public sealed record TransistorPin(int Node, string Name, double X, double Y, string Side);

public sealed record TransistorLabel(string Text, double X, double Y, int Node, string Side);

public sealed record TransistorBlock(string Text, double X1, double Y1, double X2, double Y2);

public sealed record TransistorState(int[] Levels, int[] On);

public sealed record TransistorDto(
    string Cell, double Width, double Height, TransistorNode[] Nodes, TransistorDevice[] Devices, TransistorWire[] Wires,
    TransistorDot[] Dots, TransistorPin[] Pins, TransistorLabel[] Labels, TransistorBlock[] Blocks, TransistorState[] States);

public sealed record FindResult(string Path, string Cell, string Title, string Kind);

public sealed record CodeLine(int Address, int[] Trytes, string Text, string? Label, string? File, int? Line, int? Target);

public sealed record FunctionDto(string Name, int Address);

/// <param name="Kind">A name of <see cref="TernarySim.Toolchain.Formats.DataKinds"/>.</param>
/// <param name="Count">How many of them in a row.</param>
public sealed record DataGroupDto(string Kind, int Count);

/// <summary>What stands in memory from this address on: the groups in order, and all of them so many times. The name is null for data without one.</summary>
public sealed record DataDto(string? Name, int Address, int Repeat, DataGroupDto[] Groups);

public sealed record ImageDto(string Id, string Name, string Path, int? Pid, int Base, int Size, string[] Files, FunctionDto[] Functions, DataDto[] Data);

public sealed record SourceLineDto(int Line, int[] Addresses);

public sealed record SourceDto(string File, string Text, SourceLineDto[] Lines);

/// <param name="Variables">Null when the program says nothing about this function, and for calls far down.</param>
public sealed record StackFrameDto(string Function, int Address, string? File, int? Line, int FramePointer, int[] Arguments, VariableDto[]? Variables = null);

/// <summary>A variable, or a part of one, and what is known about it at this moment.</summary>
/// <param name="Image">The program that knows the type.</param>
/// <param name="Type">As in C: int, char *, struct node[3].</param>
/// <param name="Code">The type for the page and for /api/variable: see docs/toolchain/file-formats.md.</param>
/// <param name="Role">parameter, local, static, global, or part.</param>
/// <param name="State">known; unset: no value yet; nowhere: not in memory or a register at this point; lost: its register was used by a called function.</param>
/// <param name="Value">For everything but structs and arrays. A float is the word it is stored in.</param>
/// <param name="Address">Null when it is not in memory.</param>
/// <param name="Register">The register that holds it, in the function that runs now.</param>
/// <param name="Parts">How many parts can be seen with /api/variable: elements, members, or what a pointer points to.</param>
/// <param name="Text">The characters of a text up to the 0 at its end.</param>
/// <param name="IsCut">The text goes on.</param>
/// <param name="Target">What a pointer points to, if that has a name.</param>
/// <param name="Contents">For structs and arrays a number that becomes another one when anything inside changes. Null for very large ones.</param>
public sealed record VariableDto(
    string Image, string Name, string Type, string Code, string Role, string State, int? Value, int? Address, string? Register, int Parts, int[]? Text, bool IsCut, string? Target,
    int? Contents = null);

public sealed record PartsDto(VariableDto[] Items, int Total);

public sealed record BreakpointDto
{
    public int Id { get; init; }

    public bool Enabled { get; init; } = true;

    public string Kind { get; init; } = "code";

    public int Address { get; init; }

    public int Length { get; init; } = 1;

    public string Condition { get; init; } = "";

    public string? File { get; init; }

    public int? Line { get; init; }

    public int Hits { get; init; }

    public string? Error { get; init; }
}

/// <param name="Variable">Set when the expression names one place in the program and not a sum.</param>
public sealed record EvaluateResult(double? Value, string? Error, VariableDto? Variable = null);

public sealed record FileEntryDto(string Name, string Path, bool Directory, long Size, string Modified, bool ReadOnly);

/// <param name="Form">What the content is: text, bytes, trytes (two bytes each) or trits (a .TRB file).</param>
public sealed record FileContentDto(string Path, long Size, string? Text, string? Base64, string Form);

public sealed record FileWriteRequest
{
    public string? Text { get; init; }

    public string? Base64 { get; init; }
}

public sealed record CompileRequest
{
    public string Language { get; init; } = "c";

    public string Name { get; init; } = "";

    public string Source { get; init; } = "";

    public bool Optimize { get; init; } = true;

    public bool Save { get; init; }
}

public sealed record DiagnosticDto(string File, int Line, string Message, bool IsError);

public sealed record CompileResult(bool Success, DiagnosticDto[] Diagnostics, string Assembly, CodeLine[] Listing, int Size, string? SavedAs);

/// <summary>
/// A program for the bare machine: Path names a file on drive C or H; otherwise Text or Base64 is its content and Name its name.
/// Address and Start are numbers as people write them; Start may be a label.
/// </summary>
public sealed record BareRequest(string? Name, string? Text, string? Base64, string? Path, string? Address, string? Start, BareStart From = BareStart.Memory);

/// <param name="Program">Null when it could not be loaded; then nothing has changed.</param>
public sealed record BareResult(bool Success, DiagnosticDto[] Diagnostics, BareInfo? Program);

public sealed record BareSample(string Name, string Title, string Text);

/// <param name="Length">Trytes, the end included.</param>
/// <param name="Packing">A name of docs/spec/09-packed-text.md, or "self" for a text that names its own packings.</param>
/// <param name="Text">At most 300 characters of it.</param>
/// <param name="Symbol">The nearest name before it, with the distance.</param>
public sealed record StringDto(int Address, int Length, string Packing, string Text, string? Symbol);

/// <param name="Strings">The first ones, lowest address first.</param>
/// <param name="Total">How many there are.</param>
/// <param name="Searched">Trytes that were looked at.</param>
public sealed record StringsDto(StringDto[] Strings, int Total, int Searched);

public sealed record SnapshotRequest(string? Name);

/// <summary>
/// Keep: the name under which the present moment is saved before it is replaced; only the last one saved this way stays. Null saves nothing.
/// Run: whether the machine runs afterwards. Null leaves that as it is.
/// </summary>
public sealed record LoadRequest(string? Keep, bool? Run);

/// <summary>Automatic: saved by loading another one, not by the user.</summary>
public sealed record SnapshotDto(long Id, string Name, string Created, long Size, string Preview, bool Automatic);

/// <summary>Kept: the file in the folder backups of the data folder that has the drive from before.</summary>
public sealed record DriveRestored(string Kept);

public sealed record BenchRequest(string? Program, Features[]? Features);

public sealed record BenchResult(string Program, Features Features, Counters Counters);

public sealed record ErrorDto(string Error);

public sealed record Features
{
    public bool Pipeline { get; init; } = true;

    public bool Forwarding { get; init; } = true;

    public bool Prediction { get; init; } = true;

    public bool Icache { get; init; } = true;

    public bool Dcache { get; init; } = true;

    public int WaitStates { get; init; } = 2;

    public bool FastAdder { get; init; }

    /// <summary>Caches with 729 entries in each bank, which keep the upper RAM too; false: 243, for the RAM only. Like the adder a part of the processor, not a bit of CFG.</summary>
    public bool LargeCache { get; init; } = true;

    /// <summary>A page guard with 81 entries in memory cells; false: 27 in flip-flops. Like the caches a part of the processor.</summary>
    public bool LargeGuard { get; init; }

    /// <summary>Video controller and memory chips made of gates instead of quick parts. Programs notice no difference; only the circuit is another one.</summary>
    public bool EveryGate { get; init; }

    /// <summary>Whether the math chip U25 is in its socket. False makes programs calculate with float.c, for comparing.</summary>
    public bool MathChip { get; init; } = true;

    /// <summary>The page guard. The kernel switches it on when it starts, so this is not a switch of the board. Null: leave it as it is.</summary>
    public bool? Guard { get; init; }

    public static Features FromCfg(int cfg)
    {
        return new Features
        {
            Pipeline = T3.GetTrit(cfg, 0) > 0,
            Forwarding = T3.GetTrit(cfg, 1) > 0,
            Prediction = T3.GetTrit(cfg, 2) > 0,
            Icache = T3.GetTrit(cfg, 3) > 0,
            Dcache = T3.GetTrit(cfg, 4) > 0,
        };
    }

    /// <summary>The processor that these settings ask for.</summary>
    public CpuOptions ToCpu()
    {
        return new CpuOptions(FastAdder, LargeCache, EveryGate, LargeGuard);
    }

    /// <summary>The switches of the board, which the CFG special register starts with. The guard is not among them.</summary>
    public int ToCfg()
    {
        return (Pipeline ? 1 : 0) + (Forwarding ? 3 : 0) + (Prediction ? 9 : 0) + (Icache ? 27 : 0) + (Dcache ? 81 : 0);
    }
}

/// <summary>One message from the browser. Which properties are filled depends on <see cref="T"/>.</summary>
public sealed class ClientMessage
{
    public string T { get; set; } = "";

    public string[]? Blocks { get; set; }

    public double Fps { get; set; }

    public WatchItem[]? Items { get; set; }

    public MemoryWindow[]? Windows { get; set; }

    public string? Unit { get; set; }

    public int? Count { get; set; }

    public int Address { get; set; }

    public bool On { get; set; }

    public double Hz { get; set; }

    public string? Mode { get; set; }

    public Features? Features { get; set; }

    public int Code { get; set; }

    public int Char { get; set; }

    public bool Down { get; set; }

    public bool Shift { get; set; }

    public bool Ctrl { get; set; }

    public bool Alt { get; set; }

    public string? Text { get; set; }

    public int Col { get; set; }

    public int Row { get; set; }

    public int Px { get; set; }

    public int Py { get; set; }

    public int Buttons { get; set; }

    public int Wheel { get; set; }

    public string? Name { get; set; }

    public int Value { get; set; }

    public int[]? Values { get; set; }

    /// <summary>What is connected to the header J10: a level for each contact, null for an open one.</summary>
    public int?[]? Levels { get; set; }

    /// <summary>The contact that the first of the levels belongs to. The others follow, and all that are not named stay as they are.</summary>
    public int First { get; set; }

    /// <summary>These wires belong to the browser: they come off when it leaves.</summary>
    public bool Held { get; set; }
}

public sealed record WatchItem(int Id, string Path, string Kind);

public sealed record MemoryWindow(int Id, int Address, int Count);

/// <summary>Viewer: this browser runs on another computer and may only watch; then the path of the shared folder is left out.</summary>
public sealed record HelloEvent(string T, int Version, string DesignHash, string Share, string Build, bool Viewer);

public sealed record TextEvent(string T, string Text);

public sealed record NoticeEvent(string T, string Level, string Text);

public sealed record ProgramEvent(string T, string Kind, ProgramInfo Program);

public sealed record BreakpointsEvent(string T, BreakpointDto[] Items);

public sealed record FilesChangedEvent(string T, string Path);

public sealed record ProgramInfo(int Pid, string Name, string Path, int Console);

public sealed record LessonProgress(int Step, bool Done, string Updated);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, NumberHandling = JsonNumberHandling.Strict)]
[JsonSerializable(typeof(ClientMessage))]
[JsonSerializable(typeof(CellDto))]
[JsonSerializable(typeof(List<CellDto>))]
[JsonSerializable(typeof(DesignDto))]
[JsonSerializable(typeof(TransistorDto))]
[JsonSerializable(typeof(FindResult[]))]
[JsonSerializable(typeof(CodeLine[]))]
[JsonSerializable(typeof(ImageDto[]))]
[JsonSerializable(typeof(SourceDto))]
[JsonSerializable(typeof(StackFrameDto[]))]
[JsonSerializable(typeof(PartsDto))]
[JsonSerializable(typeof(BreakpointDto[]))]
[JsonSerializable(typeof(EvaluateResult))]
[JsonSerializable(typeof(ExplainDto))]
[JsonSerializable(typeof(ExecutedDto))]
[JsonSerializable(typeof(BareResult))]
[JsonSerializable(typeof(StringsDto))]
[JsonSerializable(typeof(BareSample[]))]
[JsonSerializable(typeof(FileEntryDto[]))]
[JsonSerializable(typeof(FileContentDto))]
[JsonSerializable(typeof(FileWriteRequest))]
[JsonSerializable(typeof(CompileRequest))]
[JsonSerializable(typeof(CompileResult))]
[JsonSerializable(typeof(SnapshotRequest))]
[JsonSerializable(typeof(SnapshotDto))]
[JsonSerializable(typeof(DriveRestored))]
[JsonSerializable(typeof(SnapshotDto[]))]
[JsonSerializable(typeof(BenchRequest))]
[JsonSerializable(typeof(BenchResult[]))]
[JsonSerializable(typeof(ErrorDto))]
[JsonSerializable(typeof(CaptureDto))]
[JsonSerializable(typeof(CaptureMissedDto))]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(Dictionary<string, LessonProgress>))]
[JsonSerializable(typeof(LessonProgress))]
[JsonSerializable(typeof(SnapshotNotes))]
[JsonSerializable(typeof(HelloEvent))]
[JsonSerializable(typeof(TextEvent))]
[JsonSerializable(typeof(NoticeEvent))]
[JsonSerializable(typeof(ProgramEvent))]
[JsonSerializable(typeof(BreakpointsEvent))]
[JsonSerializable(typeof(FilesChangedEvent))]
[JsonSerializable(typeof(StatusBlock))]
[JsonSerializable(typeof(CpuBlock))]
[JsonSerializable(typeof(PipelineBlock))]
[JsonSerializable(typeof(StatsBlock))]
[JsonSerializable(typeof(OsBlock))]
[JsonSerializable(typeof(TraceBlock))]
[JsonSerializable(typeof(DevicesBlock))]
internal sealed partial class WireJson : JsonSerializerContext
{
}

/// <summary>What browsers send. Here a null where none may be is a mistake of the sender and is refused.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, NumberHandling = JsonNumberHandling.Strict, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(ClientMessage))]
[JsonSerializable(typeof(BreakpointDto[]))]
[JsonSerializable(typeof(CompileRequest))]
[JsonSerializable(typeof(SnapshotRequest))]
[JsonSerializable(typeof(BareRequest))]
[JsonSerializable(typeof(LoadRequest))]
[JsonSerializable(typeof(BenchRequest))]
[JsonSerializable(typeof(FileWriteRequest))]
[JsonSerializable(typeof(CaptureRequest))]
internal sealed partial class WireInput : JsonSerializerContext
{
}
