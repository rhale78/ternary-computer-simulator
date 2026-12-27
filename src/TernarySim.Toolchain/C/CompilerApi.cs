namespace TernarySim.Toolchain.C;

public sealed class CompilerOptions
{
    public IncludeLoader? Include { get; init; }

    public IReadOnlyDictionary<string, string> Defines { get; init; } = new Dictionary<string, string>();

    /// <summary>False gives plain code that follows the source statement by statement, with every variable in memory.</summary>
    public bool Optimize { get; init; } = true;

    /// <summary>
    /// Names that other source files of the program already use. A static function or variable of this file with one of
    /// these names gets a different name in the assembly.
    /// </summary>
    public IReadOnlySet<string>? TakenNames { get; init; }

    /// <summary>Adds the unit name to every static name, taken or not.</summary>
    public bool DecorateStatics { get; init; }

    /// <summary>Goes into the names of string literals and static locals, so that files assembled together do not clash.</summary>
    public string? UnitName { get; init; }

    /// <summary>Writes .note lines about variables and types for the debugger. The code is the same with and without.</summary>
    public bool Debug { get; init; }

    /// <summary>Checks every index into an array whose size is known: CC /B. A wrong one ends the program with a message.</summary>
    public bool Bounds { get; init; }

    /// <summary>Takes the checked malloc of os/lib/heap.c for the whole program and says in the .EXE header that it was built with checks.</summary>
    public bool CheckedProgram { get; init; }

    /// <summary>Goes in front of the numbers of structs in these lines, so that the C files of one program do not mix them up.</summary>
    public string StructPrefix { get; init; } = "";

    /// <summary>Ends the work early with an <see cref="OperationCanceledException"/>.</summary>
    public CancellationToken Stop { get; init; }
}

public sealed record CompilerOutput(bool Success, IReadOnlyList<Diagnostic> Diagnostics, string Assembly)
{
    /// <summary>Functions and variables other files can use.</summary>
    public IReadOnlyList<string> PublicSymbols { get; init; } = [];

    /// <summary>How many places of the source switch index checks off: stretches, functions and UNCHECKED(). 0 without <see cref="CompilerOptions.Bounds"/>.</summary>
    public int BoundsOff { get; init; }

    /// <summary>Names private to the file that still appear in the assembly.</summary>
    public IReadOnlyList<string> StaticSymbols { get; init; } = [];

    /// <summary>Names this file expects somebody else to define.</summary>
    public IReadOnlyList<string> ExternalSymbols { get; init; } = [];

    /// <summary>Every word inside asm("..."), because some of them may be names defined elsewhere.</summary>
    public IReadOnlyList<string> MentionedInAssembly { get; init; } = [];
}
