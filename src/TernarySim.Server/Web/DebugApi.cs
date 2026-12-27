using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Server.Debug;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Web;

/// <summary>Code, sources, stack, breakpoints and watch expressions.</summary>
public static class DebugApi
{
    private const int MaxLines = 2000;
    private const int MaxExpression = 500;
    private const int MaxStrings = 500;
    private const int MaxText = 300;

    public static void Map(WebApplication app, Services services)
    {
        Machine.MachineHost host = services.Host;
        SemaphoreSlim oneSearch = new SemaphoreSlim(1);
        app.MapGet("/api/disassembly", async (int? address, int? before, int? count) =>
        {
            CodeLine[] lines = await host.Inspect((DebugInfo debug) => debug.Disassembly(
                T3.Wrap18(address ?? 0), Math.Clamp(before ?? 0, 0, MaxLines), Math.Clamp(count ?? 50, 1, MaxLines)));
            return Answer.Json(lines, WireJson.Default.CodeLineArray);
        });
        app.MapGet("/api/explain", async (int? address) =>
            Answer.Json(await host.Inspect((DebugInfo debug) => InstructionCard.At(debug, T3.Wrap18(address ?? debug.ProgramCounter))), WireJson.Default.ExplainDto));
        app.MapGet("/api/trace/{id:long}", async (long id) =>
            Answer.Json(await host.Ask(() => host.Executed(id)) ?? throw ApiException.NotFound("This execution is too long ago."), WireJson.Default.ExecutedDto));
        app.MapGet("/api/strings", async (HttpContext context, int? from, int? count, string? packing, int? min) =>
        {
            Packing? wanted = null;
            if (!string.IsNullOrEmpty(packing))
            {
                wanted = PackedText.TryParse(packing, out Packing named) ? named : throw ApiException.Bad($"There is no packing '{packing}'.");
            }
            // It looks at every tryte several times, so one search at a time is enough.
            await oneSearch.WaitAsync(context.RequestAborted);
            try
            {
                return Answer.Json(await FindStrings(host, from ?? 0, Math.Clamp(count ?? 0, 0, MemorySystem.UpperSize), wanted, Math.Clamp(min ?? 4, 1, 1000)), WireJson.Default.StringsDto);
            }
            finally
            {
                oneSearch.Release();
            }
        });
        app.MapGet("/api/images", async () =>
            Answer.Json(await host.Inspect((DebugInfo debug) => debug.DescribeImages()), WireJson.Default.ImageDtoArray));
        app.MapGet("/api/stack", async () =>
            Answer.Json(await host.Inspect((DebugInfo debug) => debug.Stack()), WireJson.Default.StackFrameDtoArray));
        app.MapGet("/api/variable", async (string? image, string? type, int? address, int? from, int? count) =>
            Answer.Json(await host.Inspect((DebugInfo debug) => debug.Open(image ?? "", type ?? "", address ?? 0, from ?? 0, count ?? DebugInfo.MostParts)), WireJson.Default.PartsDto));
        // Without "watch" a name is an address, as in the condition of a breakpoint. With it, a name is the variable.
        app.MapGet("/api/evaluate", async (string? expression, bool? watch, string? image, string? file, int? line) =>
        {
            string text = expression ?? "";
            SourcePlace? place = image is not null && file is not null && line is not null ? new SourcePlace(image, file, line.Value) : null;
            EvaluateResult result = text.Length > MaxExpression
                ? new EvaluateResult(null, "The expression is too long.")
                : await host.Inspect((DebugInfo debug) => watch == true ? debug.Watch(text, place) : debug.Evaluate(text));
            return Answer.Json(result, WireJson.Default.EvaluateResult);
        });
        app.MapGet("/api/source", async (HttpContext context, string? image, string? file) =>
        {
            ProgramImage program = await host.Inspect((DebugInfo debug) => debug.Find(image ?? ""))
                ?? throw ApiException.NotFound("This program is not in memory any more.");
            // Only names from the symbol file count, so this cannot be used to look around on the disk.
            string name = program.Symbols?.Files.FirstOrDefault((string f) => f.Equals(file, StringComparison.OrdinalIgnoreCase))
                ?? throw ApiException.NotFound($"{program.Name} has no source file '{file}'.");
            try
            {
                SourceStore.Source source = await services.Sources.Load(program.Path, name)
                    ?? throw ApiException.NotFound($"The source file '{name}' was not found.");
                if (!source.IsSystem && !Watching.IsThisComputer(context.Connection.RemoteIpAddress))
                {
                    throw ApiException.NotFound($"'{name}' is a file of the person at the computer and is only shown there.");
                }
                return Answer.Json(new SourceDto(name, source.Text, DebugInfo.LinesOf(program, name)), WireJson.Default.SourceDto);
            }
            catch (InvalidDataException e)
            {
                throw ApiException.TooLarge(e.Message);
            }
        });
        app.MapGet("/api/breakpoints", async () =>
            Answer.Json(await host.Ask(host.DescribeBreakpoints), WireJson.Default.BreakpointDtoArray));
        app.MapPut("/api/breakpoints", async (HttpContext context) =>
        {
            BreakpointDto[] wanted = await Answer.Read(context, WireInput.Default.BreakpointDtoArray);
            if (wanted.Contains(null))
            {
                throw ApiException.Bad("The list has an entry that is no breakpoint.");
            }
            return Answer.Json(await host.Ask(() => host.SetBreakpoints(wanted)), WireJson.Default.BreakpointDtoArray);
        });
    }

    private static async Task<StringsDto> FindStrings(Machine.MachineHost host, int from, int count, Packing? packing, int least)
    {
        // The machine only waits for the copy.
        (short[] memory, HashSet<int> labels) = await host.Inspect((DebugInfo debug) =>
        {
            short[] copy = new short[count];
            host.Computer.Memory.ReadBlock(T3.Wrap18(from), copy);
            return (copy, debug.Labels());
        });
        List<FoundString> found = await Task.Run(() => StringFinder.Find(memory, from, packing, least, labels.Contains));
        FoundString[] first = found.Take(MaxStrings).ToArray();
        string?[] names = await host.Inspect((DebugInfo debug) => first.Select((FoundString f) => debug.At(f.Address) is null ? null : debug.NameWithOffset(f.Address)).ToArray());
        StringDto[] strings = first.Select((FoundString f, int i) => new StringDto(
            f.Address, f.Length, f.Packing is Packing named ? PackedText.Names[(int)named] : "self", Clip(f.Text), names[i])).ToArray();
        return new StringsDto(strings, found.Count, count);
    }

    private static string Clip(string text)
    {
        return text.Length <= MaxText ? text : text[..(char.IsHighSurrogate(text[MaxText - 1]) ? MaxText - 1 : MaxText)];
    }
}
