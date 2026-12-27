using System.Runtime.CompilerServices;

namespace TernarySim.Toolchain;

/// <summary>
/// How much one source may ask for. The numbers are far above anything written by hand or by a sensible generator;
/// they are there so that a strange source gets a message instead of taking down the program that compiles it.
/// </summary>
internal static class Limits
{
    /// <summary>Statements, expressions and declarations inside each other. Other compilers promise 127 to 256.</summary>
    public const int Nesting = 1000;

    /// <summary>Pointers, arrays and parameters in one C type. Types that use each other twice would double without end.</summary>
    public const int TypeParts = 1000;

    /// <summary>
    /// C tokens read from all files and made by macros, longer texts counting as several. The largest file of the
    /// system has 12,000.
    /// </summary>
    public const int Tokens = 1_000_000;

    /// <summary>Files one source includes, repeats counted too: a file that includes itself twice doubles each time.</summary>
    public const int Includes = 2000;

    /// <summary>
    /// Registers and blocks of one C function before the real registers are handed out. That step compares every two
    /// of them, so this keeps it at some megabytes. The largest function of the system needs 442.
    /// </summary>
    public const int FunctionParts = 10_000;

    /// <summary>Instructions of one C function, some 50 times those of the largest one of the system.</summary>
    public const int FunctionInstructions = 50_000;

    /// <summary>Characters of assembly read from all files and made by macros. The largest program of the system has 1 million.</summary>
    public const int AssemblyText = 10_000_000;

    /// <summary>Operations to work out one assembler expression, with all the constants behind it.</summary>
    public const int ExpressionSteps = 1_000_000;

    /// <summary>
    /// For the phases behind the parsers, which walk trees that need no nesting in the source: a + a + a and so on.
    /// </summary>
    public static void CheckStack()
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            throw new LimitException("this is too long or too deeply nested for the compiler; split it into several statements or functions");
        }
    }
}

/// <summary>The source asks for more than <see cref="Limits"/> allows. The message goes to the user as it is.</summary>
internal sealed class LimitException(string message, string? file = null, int line = 0) : Exception(message)
{
    /// <summary>Null when the one who noticed does not know the place.</summary>
    public string? File { get; } = file;

    public int Line { get; } = line;
}
