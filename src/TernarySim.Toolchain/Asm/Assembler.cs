using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Asm;

public sealed class AssemblerOptions
{
    /// <summary>Address of the first tryte, for the ROM, the boot sector and the kernel. Null builds a relocatable program.</summary>
    public int? AbsoluteBase { get; init; }

    /// <summary>Leave out .func blocks nobody refers to.</summary>
    public bool DropUnused { get; init; } = true;

    public string EntrySymbol { get; init; } = "_start";

    public IncludeLoader? Include { get; init; }

    /// <summary>Written into the header of the program.</summary>
    public int StackSize { get; init; } = ExecutableFile.DefaultStackSize;

    /// <summary>Ends the work early with an <see cref="OperationCanceledException"/>.</summary>
    public CancellationToken Stop { get; init; }
}

public sealed record AssemblyOutput(bool Success, IReadOnlyList<Diagnostic> Diagnostics, ExecutableFile? Program, SymbolFile? Symbols)
{
    /// <summary>How many places of the C sources switch index checks off, in a program built with them.</summary>
    public int BoundsOff { get; init; }
}

/// <summary>
/// Turns assembly text into a program, in four steps: the parser reads lines into items, unused .func blocks
/// are dropped, the layout chooses sizes and addresses, and the emitter writes trytes.
/// </summary>
public static class Assembler
{
    public static AssemblyOutput Assemble(IReadOnlyList<SourceText> sources, AssemblerOptions options)
    {
        AssemblyUnit unit = new();
        DiagnosticBag diagnostics = new(unit);
        ExecutableFile? program = null;
        SymbolFile? symbols = null;
        try
        {
            (program, symbols) = Run(sources, options, unit, diagnostics);
        }
        catch (TooManyErrorsException)
        {
            // The list is long enough to work with.
        }
        bool success = diagnostics.Errors == 0 && program is not null;
        return new AssemblyOutput(success, diagnostics.ToList(), success ? program : null, success ? symbols : null);
    }

    private static (ExecutableFile? Program, SymbolFile? Symbols) Run(IReadOnlyList<SourceText> sources, AssemblerOptions options, AssemblyUnit unit, DiagnosticBag diagnostics)
    {
        int baseAddress = options.AbsoluteBase ?? 0;
        Parser parser = new(unit, diagnostics, options);
        parser.ParseAll(sources);
        if (!parser.IsIncomplete)
        {
            new Reachability(unit, diagnostics).Run(options.EntrySymbol, !options.DropUnused);
        }
        if (diagnostics.Errors > 0)
        {
            return (null, null);
        }

        Evaluator evaluator = new(unit, options.AbsoluteBase is not null, options.Stop);
        Layout layout = new(unit, diagnostics, evaluator, baseAddress);
        if (!layout.Run(options.Stop))
        {
            return (null, null);
        }

        CheckRepeatedConstants(unit, diagnostics, evaluator);
        Emitter emitter = new(unit, diagnostics, evaluator, layout, baseAddress);
        ExecutableFile program = emitter.Emit(FindEntry(options, unit, diagnostics, baseAddress), FindSetting("__stack", options.StackSize, Layout.SizeLimit, "6561", unit, diagnostics, evaluator),
            FindSetting("__trusted", 0, 1, "1", unit, diagnostics, evaluator) != 0,
            FindSetting("__windows", 0, 1, "1", unit, diagnostics, evaluator) != 0,
            FindSetting("__checked", 0, 1, "1", unit, diagnostics, evaluator) != 0);
        return (program, emitter.DescribeSymbols());
    }

    /// <summary>
    /// What a program asks of the loader: more stack than usual with <c>.equ __stack, n</c>, and instructions and memory that ordinary programs
    /// may not use with <c>.equ __trusted, 1</c>. <c>.equ __windows, 1</c>, which gui_start() has, tells WIN that it brings its own windows.
    /// The C compiler writes <c>.equ __checked, 1</c> when it checks indexes.
    /// </summary>
    private static int FindSetting(string name, int usual, int limit, string example, AssemblyUnit unit, DiagnosticBag diagnostics, Evaluator evaluator)
    {
        if (unit.FindSymbol(name) is not Symbol { Kind: SymbolKind.Constant } size)
        {
            return usual;
        }
        try
        {
            Value value = evaluator.Evaluate(size.Expression);
            if (value.Bases == 0 && value.Number >= 0 && value.Number <= limit)
            {
                return value.Number;
            }
            diagnostics.Error(size.Location, value.Bases != 0
                ? $"{name} is a number and not an address: .equ {name}, {example}"
                : $"{name} takes 0 to {limit}, not {value.Number}.");
        }
        catch (AsmException error)
        {
            diagnostics.Error(size.Location, error.Message);
        }
        return usual;
    }

    private static int FindEntry(AssemblerOptions options, AssemblyUnit unit, DiagnosticBag diagnostics, int baseAddress)
    {
        if (unit.FindSymbol(options.EntrySymbol) is Symbol { Kind: SymbolKind.Label } entry)
        {
            return unit.Items(entry.Section)[entry.Item].Address - baseAddress;
        }
        // The ROM and the boot sector start where the hardware says, not where a label is.
        if (options.AbsoluteBase is null && unit.Locations.Count > 0)
        {
            diagnostics.Warning(0, $"There is no label {options.EntrySymbol}, so the program starts at its first instruction.");
        }
        return 0;
    }

    private static void CheckRepeatedConstants(AssemblyUnit unit, DiagnosticBag diagnostics, Evaluator evaluator)
    {
        foreach ((int number, ExprRange expression, int location) in unit.RepeatedConstants)
        {
            Symbol symbol = unit.Symbols[number];
            try
            {
                Value first = evaluator.Evaluate(symbol.Expression);
                Value second = evaluator.Evaluate(expression);
                if (first.Number != second.Number || first.Bases != second.Bases)
                {
                    diagnostics.Error(location, $"'{symbol.Name}' is already {first.Number}, set at {unit.Describe(symbol.Location)}, and cannot become {second.Number}.");
                }
            }
            catch (AsmException error)
            {
                diagnostics.Error(location, error.Message);
            }
        }
    }
}
