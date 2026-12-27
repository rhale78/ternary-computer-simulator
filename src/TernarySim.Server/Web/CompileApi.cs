using System.Text;
using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Server.Debug;
using TernarySim.Server.Protocol;
using TernarySim.Storage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Web;

/// <summary>Turns a source text from the editor into a program, and shows the way there.</summary>
public static class CompileApi
{
    private const int MaxListing = 20_000;

    /// <summary>Building the whole system takes 4 seconds, one program well below 1.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    public static void Map(WebApplication app, ServerOptions options, SharedFolder share)
    {
        CompileQueue queue = new CompileQueue(Patience);
        app.MapPost("/api/compile", async (HttpContext context) =>
        {
            CompileRequest request = await Answer.Read(context, WireInput.Default.CompileRequest);
            CompileResult result = await queue.Run(request, Path.Combine(options.OsFolder, "lib"), share, context.RequestAborted);
            return Answer.Json(result, WireJson.Default.CompileResult);
        });
    }

    public static CompileResult Compile(CompileRequest request, string library, SharedFolder share, CancellationToken stop = default)
    {
        bool isC = request.Language switch
        {
            "c" => true,
            "asm" => false,
            _ => throw ApiException.Bad($"There is no compiler for '{request.Language}'."),
        };
        string name = Path.GetFileNameWithoutExtension(request.Name).ToUpperInvariant();
        if (name.Length == 0)
        {
            name = "PROGRAM";
        }
        if (!TfsEntry.IsValidName(name + ".EXE"))
        {
            throw ApiException.Bad($"'{name}' cannot be a program name. Use at most 12 letters and digits.");
        }
        SourceText source = new SourceText(name + (isC ? ".C" : ".ASM"), request.Source);
        if (request.Save && ((string[])[source.Path, name + ".SYM", name + ".EXE"]).Any((string file) => share.TryResolve(@"H:\" + file) is null))
        {
            throw ApiException.Bad($"'{name}' cannot be the name of a file on drive H. Choose another one.");
        }
        string assembly = request.Source;
        if (isC)
        {
            assembly = TernCompiler.Compile(source, new CompilerOptions { Optimize = request.Optimize, Include = ProgramBuilder.LibraryIncludes(library), Stop = stop }).Assembly;
        }
        AssemblyOutput output = ProgramBuilder.Build([source], library, new AssemblerOptions { Stop = stop }, true, request.Optimize, onlyLibrary: true);
        DiagnosticDto[] messages = output.Diagnostics.Select((Diagnostic d) => new DiagnosticDto(d.File, d.Line, d.Message, d.IsError)).ToArray();
        if (!output.Success || output.Program is null || output.Symbols is null)
        {
            return new CompileResult(false, messages, assembly, [], 0, null);
        }
        string? saved = null;
        if (request.Save)
        {
            FileReplacement.Write(share.Root, Path.Combine(share.Root, source.Path), Encoding.UTF8.GetBytes(request.Source));
            FileReplacement.Write(share.Root, Path.Combine(share.Root, name + ".SYM"), Encoding.UTF8.GetBytes(output.Symbols.ToText()));
            FileReplacement.Write(share.Root, Path.Combine(share.Root, name + ".EXE"), TryteFile.ToBytes(output.Program.ToTrytes()));
            saved = $@"H:\{name}.EXE";
        }
        int size = output.Program.Image.Length + output.Program.BssSize;
        return new CompileResult(true, messages, assembly, List(output.Program, output.Symbols, source.Path), size, saved);
    }

    /// <summary>The user's own code with addresses from 0. The library is left out unless there is nothing else.</summary>
    private static CodeLine[] List(ExecutableFile program, SymbolFile symbols, string file)
    {
        List<CodeLine> own = new List<CodeLine>();
        List<CodeLine> all = new List<CodeLine>();
        short[] image = program.Image;
        int end = Math.Min(program.TextSize, image.Length);
        string? NameOf(int address)
        {
            return symbols.SymbolAt(address) is (string found, int offset) && offset == address ? found : null;
        }
        for (int at = 0; at < end && all.Count < MaxListing;)
        {
            Instruction instruction = Instruction.Decode(image[at], at + 1 < image.Length ? image[at + 1] : (short)0, at + 2 < image.Length ? image[at + 2] : (short)0);
            int length = instruction.IsLegal && at + instruction.Length <= image.Length ? instruction.Length : 1;
            string text = instruction.IsLegal ? Disassembler.Format(instruction, at, NameOf) : $".tryte {image[at]}";
            (string File, int Line)? line = symbols.LineAt(at);
            int[] trytes = image.AsSpan(at, length).ToArray().Select((short t) => (int)t).ToArray();
            CodeLine entry = new CodeLine(at, trytes, text, NameOf(at), line?.File, line?.Line, DebugInfo.TargetOf(instruction, at));
            all.Add(entry);
            if (line is not null && line.Value.File.Equals(file, StringComparison.OrdinalIgnoreCase))
            {
                own.Add(entry);
            }
            at += length;
        }
        return own.Count > 0 ? own.ToArray() : all.ToArray();
    }
}
