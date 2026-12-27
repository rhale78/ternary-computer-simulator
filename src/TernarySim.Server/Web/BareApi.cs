using System.Text;
using TernarySim.Core;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Storage;
using TernarySim.SystemImage;
using TernarySim.SystemImage.Bare;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Web;

/// <summary>Machine code without an operating system: load it, and go back to TernDOS.</summary>
public static class BareApi
{
    private const int MaxName = 60;

    /// <summary>Ordinary programs take some milliseconds. A few lines with macros in macros can ask for hours.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    public static void Map(WebApplication app, Services services, FileStore files)
    {
        MachineHost host = services.Host;
        app.MapGet("/api/bare/samples", () => Answer.Json(Samples(services.Options.OsFolder), WireJson.Default.BareSampleArray));
        app.MapPost("/api/bare", async (HttpContext context) =>
        {
            BareRequest request = await Answer.Read(context, WireInput.Default.BareRequest);
            if (services.Drive.Disk is null)
            {
                throw ApiException.Conflict("The system is still being prepared. Nothing was changed.");
            }
            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
            stop.CancelAfter(Patience);
            BareProgram program;
            BareMedia media;
            string path;
            try
            {
                (program, path) = await Task.Run(() => Read(request, files, services.Sources.ReadSymbols, stop.Token), stop.Token);
                media = BareMedia.Of(program, request.From, () => SystemBuilder.BuildBoot(services.Options.OsFolder));
            }
            catch (BareProgramException e)
            {
                return Answer.Json(new BareResult(false, e.Messages.Select(Describe).ToArray(), null), WireJson.Default.BareResult);
            }
            catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
            {
                throw ApiException.Bad($"Translating this program takes longer than {Patience.TotalSeconds} seconds, so it was given up.");
            }
            catch (InvalidDataException e)
            {
                throw ApiException.Bad(e.Message);
            }
            BareInfo info = await host.Ask(() =>
            {
                BareInfo loaded = host.LoadBare(program, path, media);
                if (program.Source is SourceText source)
                {
                    services.Sources.Give(path, source.Path, source.Text);
                }
                return loaded;
            });
            return Answer.Json(new BareResult(true, program.Messages.Select(Describe).ToArray(), info), WireJson.Default.BareResult);
        });
        app.MapPost("/api/bare/leave", async () =>
        {
            await host.Ask(() =>
            {
                host.LeaveBare();
                return true;
            });
            return Results.NoContent();
        });
    }

    private static (BareProgram Program, string Path) Read(BareRequest request, FileStore files, Func<string, string?> readSymbols, CancellationToken stop)
    {
        int? address = null;
        if (!string.IsNullOrWhiteSpace(request.Address))
        {
            address = T3.TryParse(request.Address.Trim(), out int number) ? number : throw new BareProgramException($"The load address '{request.Address}' is not a number.");
        }
        string? drivePath = string.IsNullOrWhiteSpace(request.Path) ? null : request.Path;
        string name = NameOf(drivePath ?? request.Name);
        byte[]? bytes = drivePath is not null ? files.Read(drivePath) : request.Base64 is not null ? Decode(request.Base64) : null;
        if (name.EndsWith(".EXE", StringComparison.OrdinalIgnoreCase))
        {
            if (bytes is null || bytes.Length % 2 != 0)
            {
                throw new BareProgramException($"{name} is not a program of this computer.");
            }
            short[] trytes = new short[bytes.Length / 2];
            Buffer.BlockCopy(bytes, 0, trytes, 0, bytes.Length);
            string? symbols = drivePath is not null ? readSymbols(drivePath) : null;
            // Its sources are found beside it, so it keeps its path.
            return (BareReader.FromExecutable(name, ExecutableFile.Parse(trytes), symbols is null ? null : SymbolFile.Parse(symbols), address, request.Start),
                drivePath ?? @"BARE\" + name);
        }
        string text = bytes is not null ? Encoding.UTF8.GetString(bytes) : request.Text ?? "";
        BareProgram program = BareReader.LooksLikeNumbers(text)
            ? BareReader.FromNumbers(name, text, address, request.Start)
            : BareReader.FromAssembly(name, text, address, request.Start, stop);
        return (program, @"BARE\" + name);
    }

    private static string NameOf(string? path)
    {
        string file = (path ?? "")[((path ?? "").LastIndexOfAny(['\\', '/', ':']) + 1)..].Trim();
        string name = string.Concat(file.Where((char c) => !char.IsControl(c)));
        return name.Length == 0 ? "PROGRAM.ASM" : name[..Math.Min(name.Length, MaxName)];
    }

    private static byte[] Decode(string base64)
    {
        try
        {
            return Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            throw ApiException.Bad("The content is not base64.");
        }
    }

    private static DiagnosticDto Describe(Diagnostic d)
    {
        return new DiagnosticDto(d.File, d.Line, d.Message, d.IsError);
    }

    /// <summary>The first line of each file is a comment that says what it does.</summary>
    private static BareSample[] Samples(string osFolder)
    {
        string folder = Path.Combine(osFolder, "bare");
        string[] order = ["ADD.ASM", "SUM.ASM", "HELLO.ASM", "DMA.ASM", "BLINK.ASM", "PAGES.ASM"];
        return Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*.ASM").OrderBy((string f) => (uint)Array.IndexOf(order, Path.GetFileName(f))).Select((string f) =>
            {
                string text = File.ReadAllText(f);
                return new BareSample(Path.GetFileName(f), text.Split('\n')[0].Trim(' ', ';', '\r'), text);
            }).ToArray()
            : [];
    }
}
