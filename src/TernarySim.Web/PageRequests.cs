using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Server.Circuits;
using TernarySim.Server.Debug;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Server.Web;

namespace TernarySim.Web;

/// <summary>
/// Answers what the page asks below /api, as DesignApi, DebugApi, FilesApi and BareApi of the server do. Settings, saved circuits and progress are kept by
/// the page itself. What needs a real computer (networks, cables between two computers, recordings of the oscilloscope) is refused with a sentence.
/// </summary>
internal sealed class PageRequests(MachineHost host, DriveC drive, FileStore files, SourceStore sources, TransistorSource transistors, string osFolder)
{
    private const int MaxNames = 2000;
    private const int MaxLines = 2000;
    private const int MaxExpression = 500;

    /// <returns>The status as in HTTP, and JSON or nothing.</returns>
    public async Task<(int Status, string Body)> Answer(string method, string address, string body)
    {
        try
        {
            int question = address.IndexOf('?', StringComparison.Ordinal);
            string path = question < 0 ? address : address[..question];
            string? answer = await Find(method, path, new Query(question < 0 ? "" : address[(question + 1)..]), body);
            return answer is null ? (204, "") : (200, answer);
        }
        catch (ApiException e)
        {
            return (e.Status, Json(new ErrorDto(e.Message), WireJson.Default.ErrorDto));
        }
        catch (Exception e) when (e is JsonException or FormatException)
        {
            return (400, Json(new ErrorDto("The request is not of the expected shape: " + e.Message), WireJson.Default.ErrorDto));
        }
        catch (Exception e)
        {
            return (500, Json(new ErrorDto(e.Message), WireJson.Default.ErrorDto));
        }
    }

    private async Task<string?> Find(string method, string path, Query query, string body)
    {
        if (query["path"].StartsWith("H:", StringComparison.OrdinalIgnoreCase))
        {
            throw NotHere();
        }
        switch ($"{method} {path}")
        {
            case "GET /design":
                return Json(host.DescribeDesign(), WireJson.Default.DesignDto);
            case "GET /cells":
                return Json(query["names"].Split(',', StringSplitOptions.RemoveEmptyEntries).Distinct().Take(MaxNames).Select(host.Circuits.Catalog.Describe).OfType<CellDto>().ToList(), WireJson.Default.ListCellDto);
            case "GET /find":
                return Json(host.Circuits.Catalog.Find(query["q"]), WireJson.Default.FindResultArray);
            case "GET /disassembly":
                return Json(await host.Inspect((DebugInfo debug) => debug.Disassembly(
                    T3.Wrap18(query.Number("address") ?? 0), Math.Clamp(query.Number("before") ?? 0, 0, MaxLines), Math.Clamp(query.Number("count") ?? 50, 1, MaxLines))), WireJson.Default.CodeLineArray);
            case "GET /explain":
                return Json(await host.Inspect((DebugInfo debug) => InstructionCard.At(debug, T3.Wrap18(query.Number("address") ?? debug.ProgramCounter))), WireJson.Default.ExplainDto);
            case "GET /strings":
                Packing? packing = query["packing"].Length == 0 ? null
                    : PackedText.TryParse(query["packing"], out Packing named) ? named : throw ApiException.Bad($"There is no packing '{query["packing"]}'.");
                return Json(await StringQuery.Run(host, query.Number("from") ?? 0, Math.Clamp(query.Number("count") ?? 0, 0, TernarySim.Machine.MemorySystem.UpperSize), packing,
                    Math.Clamp(query.Number("min") ?? 4, 1, 1000)), WireJson.Default.StringsDto);
            case "GET /images":
                return Json(await host.Inspect((DebugInfo debug) => debug.DescribeImages()), WireJson.Default.ImageDtoArray);
            case "GET /stack":
                return Json(await host.Inspect((DebugInfo debug) => debug.Stack()), WireJson.Default.StackFrameDtoArray);
            case "GET /variable":
                return Json(await host.Inspect((DebugInfo debug) => debug.Open(
                    query["image"], query["type"], query.Number("address") ?? 0, query.Number("from") ?? 0, query.Number("count") ?? DebugInfo.MostParts)), WireJson.Default.PartsDto);
            case "GET /evaluate":
                return Json(await Evaluate(query), WireJson.Default.EvaluateResult);
            case "GET /source":
                return Json(await Source(query["image"], query["file"]), WireJson.Default.SourceDto);
            case "GET /breakpoints":
                return Json(await host.Ask(host.DescribeBreakpoints), WireJson.Default.BreakpointDtoArray);
            case "PUT /breakpoints":
                BreakpointDto[] wanted = Read(body, WireInput.Default.BreakpointDtoArray);
                return wanted.Contains(null)
                    ? throw ApiException.Bad("The list has an entry that is no breakpoint.")
                    : Json(await host.Ask(() => host.SetBreakpoints(wanted)), WireJson.Default.BreakpointDtoArray);
            case "GET /bare/samples":
                return Json(BareWork.Samples(osFolder), WireJson.Default.BareSampleArray);
            case "POST /bare":
                if (drive.Disk is null)
                {
                    throw ApiException.Conflict("The system is still being prepared. Nothing was changed.");
                }
                return Json(await BareWork.Load(Read(body, WireInput.Default.BareRequest), host, files, sources, osFolder, CancellationToken.None), WireJson.Default.BareResult);
            case "POST /bare/leave":
                await host.Ask(() =>
                {
                    host.LeaveBare();
                    return true;
                });
                return null;
            case "GET /files":
                // Drive H is a folder of a real computer. Here there is none.
                return Json((await files.List(query["path"])).Where((FileEntryDto f) => f.Path != @"H:\").ToArray(), WireJson.Default.FileEntryDtoArray);
            case "GET /file":
                FileBytes shown = files.Read(Required(query), FileForms.Parse(query.Text("form")), true);
                bool text = shown.Form == "text";
                return Json(new FileContentDto(query["path"], shown.Bytes.Length, text ? Encoding.UTF8.GetString(shown.Bytes) : null, text ? null : Convert.ToBase64String(shown.Bytes), shown.Form),
                    WireJson.Default.FileContentDto);
            case "PUT /file":
                FileWriteRequest request = Read(body, WireInput.Default.FileWriteRequest);
                byte[] bytes = request.Base64 is not null ? Convert.FromBase64String(request.Base64)
                    : request.Text is not null ? Encoding.UTF8.GetBytes(request.Text)
                    : throw ApiException.Bad("The content is missing: neither text nor base64 is there.");
                await files.Write(Required(query), bytes, FileForms.Parse(query.Text("form")));
                return null;
            case "POST /folder":
                await files.MakeFolder(Required(query));
                return null;
            case "DELETE /file":
                await files.Delete(Required(query));
                return null;
        }
        if (method == "GET" && path.StartsWith("/cells/", StringComparison.Ordinal) && path.EndsWith("/transistors", StringComparison.Ordinal))
        {
            string name = Uri.UnescapeDataString(path["/cells/".Length..^"/transistors".Length]);
            CellDef? cell = host.Circuits.Catalog.TryGet(name);
            TransistorDto drawing = (cell is null ? null : transistors.Describe(cell)) ?? throw ApiException.NotFound($"There is no transistor circuit for '{name}'.");
            return Json(drawing, WireJson.Default.TransistorDto);
        }
        if (method == "GET" && path.StartsWith("/trace/", StringComparison.Ordinal) && long.TryParse(path["/trace/".Length..], out long id))
        {
            return Json(await host.Ask(() => host.Executed(id)) ?? throw ApiException.NotFound("This execution is too long ago."), WireJson.Default.ExecutedDto);
        }
        throw NotHere();
    }

    private static ApiException NotHere()
    {
        return new ApiException(501, "This works only with TernarySim on your own computer, not in the page without a server.");
    }

    /// <summary>The bytes of a file for a download, with the form that they have.</summary>
    public FileBytes Download(string path, string form)
    {
        return files.Read(path, FileForms.Parse(form.Length == 0 ? null : form), false);
    }

    private async Task<EvaluateResult> Evaluate(Query query)
    {
        string text = query["expression"];
        SourcePlace? place = query["image"].Length > 0 && query["file"].Length > 0 && query.Number("line") is int line ? new SourcePlace(query["image"], query["file"], line) : null;
        return text.Length > MaxExpression
            ? new EvaluateResult(null, "The expression is too long.")
            : await host.Inspect((DebugInfo debug) => query["watch"] == "true" ? debug.Watch(text, place) : debug.Evaluate(text));
    }

    private async Task<SourceDto> Source(string image, string file)
    {
        ProgramImage program = await host.Inspect((DebugInfo debug) => debug.Find(image)) ?? throw ApiException.NotFound("This program is not in memory any more.");
        string name = program.Symbols?.Files.FirstOrDefault((string f) => f.Equals(file, StringComparison.OrdinalIgnoreCase))
            ?? throw ApiException.NotFound($"{program.Name} has no source file '{file}'.");
        try
        {
            SourceStore.Source source = await sources.Load(program.Path, name) ?? throw ApiException.NotFound($"The source file '{name}' was not found.");
            return new SourceDto(name, source.Text, DebugInfo.LinesOf(program, name));
        }
        catch (InvalidDataException e)
        {
            throw ApiException.TooLarge(e.Message);
        }
    }

    private static string Required(Query query)
    {
        return string.IsNullOrWhiteSpace(query["path"]) ? throw ApiException.Bad("The path is missing.") : query["path"];
    }

    private static string Json<T>(T value, JsonTypeInfo<T> type)
    {
        return JsonSerializer.Serialize(value, type);
    }

    private static T Read<T>(string body, JsonTypeInfo<T> type)
    {
        return JsonSerializer.Deserialize(body, type) ?? throw ApiException.Bad("The request has no content.");
    }

    /// <summary>What stands behind the question mark. A name that is not there is an empty text.</summary>
    private sealed class Query
    {
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.Ordinal);

        public Query(string text)
        {
            foreach (string part in text.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int equals = part.IndexOf('=', StringComparison.Ordinal);
                _values[Plain(equals < 0 ? part : part[..equals])] = equals < 0 ? "" : Plain(part[(equals + 1)..]);
            }
        }

        public string this[string name] => _values.GetValueOrDefault(name, "");

        public string? Text(string name)
        {
            return _values.GetValueOrDefault(name) is string text && text.Length > 0 ? text : null;
        }

        public int? Number(string name)
        {
            return this[name].Length == 0 ? null : int.TryParse(this[name], out int number) ? number : throw ApiException.Bad($"'{this[name]}' is not a number.");
        }

        private static string Plain(string text)
        {
            return Uri.UnescapeDataString(text.Replace('+', ' '));
        }
    }
}
