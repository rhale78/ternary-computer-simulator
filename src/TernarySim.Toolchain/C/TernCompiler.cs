namespace TernarySim.Toolchain.C;

/// <summary>
/// The Tern C compiler. One source file goes through these phases, each in its own file:
/// <list type="number">
/// <item>Lexer: characters to tokens</item>
/// <item>Preprocessor: #include, #define, #if</item>
/// <item>Parser: tokens to a tree, with the scopes</item>
/// <item>ExpressionBuilder: types, conversions and constant expressions, while the tree is built</item>
/// <item>Lowering: tree to a linear form with unlimited registers</item>
/// <item>Optimizer: the linear form, made shorter</item>
/// <item>Legalizer: the linear form, made to fit the machine</item>
/// <item>RegisterAllocator: unlimited registers to A B C D E X Y</item>
/// <item>CodeEmitter: T18 instructions and the stack frame</item>
/// <item>Peephole: small repairs on neighbouring instructions</item>
/// <item>AssemblyWriter: the text for the assembler</item>
/// </list>
/// </summary>
public static class TernCompiler
{
    /// <summary>The same lines as in os/lib/heap.h, and one for the header of the .EXE. os/bin/cc/main.c has them, too.</summary>
    private const string CheckedProgram = """
        .equ __checked, 1
        .equ malloc, __heap_malloc
        .equ calloc, __heap_calloc
        .equ realloc, __heap_realloc
        .equ free, __heap_free
        .equ _exit, __heap_exit
        """;

    private static readonly string[] CheckedHeap = ["__heap_malloc", "__heap_calloc", "__heap_realloc", "__heap_free", "__heap_exit"];

    private const int StackSize = 64 * 1024 * 1024;

    /// <summary>The function in os/lib/bounds.c that a failed index check calls.</summary>
    internal const string BadIndex = "__bad_index";

    public static CompilerOutput Compile(SourceText source, CompilerOptions options)
    {
        // Parser and optimiser walk the program recursively; deep nesting needs more stack than a pool thread has.
        CompilerOutput? output = null;
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                output = CompileHere(source, options);
            }
            catch (Exception error)
            {
                failure = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error);
            }
        }, StackSize);
        thread.Start();
        thread.Join();
        failure?.Throw();
        return output!;
    }

    private static CompilerOutput CompileHere(SourceText source, CompilerOptions options)
    {
        DiagnosticBag bag = new();
        string unitName = options.UnitName ?? NameOf(source.Path);
        TranslationUnit? unit = null;
        int boundsOff = 0;
        try
        {
            Preprocessor preprocessor = new(options, bag);
            List<Token> tokens = preprocessor.Run(source);
            Parser parser = new(tokens, bag, unitName, options.TakenNames, options.DecorateStatics, options.Stop, options.Bounds ? preprocessor.Bounds : null);
            unit = parser.Run();
            if (options.Bounds)
            {
                boundsOff = preprocessor.Bounds.Stretches + parser.BoundsOff;
                foreach (Token at in preprocessor.Bounds.Unused)
                {
                    bag.Warn(at, "no function follows this #pragma bounds off function");
                }
            }
        }
        catch (TooManyErrors)
        {
            bag.Items.Add(new Diagnostic(source.Path, 0, "too many errors; the rest is not shown", true));
        }
        catch (LimitException error)
        {
            return Failed(bag, source.Path, 0, error);
        }
        if (bag.ErrorCount > 0 || unit is null)
        {
            return new CompilerOutput(false, bag.Items, "");
        }
        DataImages images = new(unitName);
        AssemblyWriter writer = new(source, options.Optimize, options.Debug ? new DebugNotes(options.StructPrefix) : null);
        if (options.CheckedProgram)
        {
            writer.Verbatim(CheckedProgram);
        }
        foreach (string text in unit.Assembly)
        {
            writer.Verbatim(text);
        }
        foreach (FunctionDefinition definition in unit.Functions)
        {
            try
            {
                writer.Function(definition, CompileFunction(definition, images, options), images);
            }
            catch (LimitException error)
            {
                return Failed(bag, definition.Symbol.File, definition.Symbol.Line, error);
            }
        }
        writer.Data(unit, images);
        return new CompilerOutput(true, bag.Items, writer.ToString())
        {
            BoundsOff = boundsOff,
            PublicSymbols = unit.Symbols.Where(symbol => symbol is { IsDefined: true, IsStatic: false }).Select(symbol => symbol.Label).ToList(),
            StaticSymbols = unit.Symbols.Where(symbol => symbol is { IsDefined: true, IsStatic: true }).Select(symbol => symbol.Label).ToList(),
            MentionedInAssembly = [.. unit.MentionedInAssembly, .. options.CheckedProgram ? CheckedHeap : []],
            ExternalSymbols = [.. unit.Symbols.Where(symbol => symbol is { IsDefined: false, IsStatic: false, IsUsed: true }).Select(symbol => symbol.Label),
                .. images.CheckHelpers.Count > 0 ? [BadIndex] : Array.Empty<string>()],
        };
    }

    /// <summary>One limit reached ends the work; the messages found before it stay.</summary>
    private static CompilerOutput Failed(DiagnosticBag bag, string file, int line, LimitException error)
    {
        bag.Items.Add(new Diagnostic(error.File ?? file, error.File is null ? line : error.Line, error.Message, true));
        return new CompilerOutput(false, bag.Items, "");
    }

    private static CompiledFunction CompileFunction(FunctionDefinition definition, DataImages images, CompilerOptions options)
    {
        bool optimize = options.Optimize;
        IrFunction function = Lowering.Run(definition, images, optimize, options.Debug, options.Stop);
        Block?[] index = optimize ? Optimizer.Run(function) : Flow.Clean(function, false);
        Legalizer.Run(function, index, optimize);
        (bool X, bool Y) saved = RegisterAllocator.Run(function, index);
        List<CodeLine> lines = CodeEmitter.Run(function, saved, optimize);
        if (optimize)
        {
            Peephole.Run(function, lines);
        }
        return new CompiledFunction(function, lines);
    }

    /// <summary>The linear form of every function, for tests and for the curious.</summary>
    internal static string DescribeLinearForm(SourceText source, CompilerOptions options)
    {
        DiagnosticBag bag = new();
        TranslationUnit unit = new Parser(new Preprocessor(options, bag).Run(source), bag, "unit").Run();
        System.Text.StringBuilder text = new();
        foreach (FunctionDefinition definition in unit.Functions)
        {
            IrFunction function = Lowering.Run(definition, new DataImages("unit"), options.Optimize);
            if (options.Optimize)
            {
                Optimizer.Run(function);
            }
            text.Append(function);
        }
        return text.ToString();
    }

    private static string NameOf(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        return string.Concat(name.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_'));
    }
}

internal sealed record CompiledFunction(IrFunction Function, List<CodeLine> Lines);
