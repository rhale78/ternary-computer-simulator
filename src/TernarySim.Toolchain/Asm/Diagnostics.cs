namespace TernarySim.Toolchain.Asm;

/// <summary>An error in the statement being processed. The message goes to the user as it is.</summary>
internal sealed class AsmException(string message) : Exception(message);

/// <summary>Thrown to leave the assembler once enough errors were reported.</summary>
internal sealed class TooManyErrorsException : Exception;

/// <summary>Collects messages against locations, and prints them in source order.</summary>
internal sealed class DiagnosticBag(AssemblyUnit unit)
{
    public const int Limit = 20;

    private readonly List<(int Location, string Message, bool IsError)> _entries = [];
    private int _warnings;

    public int Errors { get; private set; }

    public void Error(int location, string message)
    {
        _entries.Add((location, message, true));
        Errors++;
        if (Errors >= Limit)
        {
            throw new TooManyErrorsException();
        }
    }

    public void Warning(int location, string message)
    {
        if (_warnings < Limit)
        {
            _entries.Add((location, message, false));
            _warnings++;
        }
    }

    public List<Diagnostic> ToList()
    {
        List<Diagnostic> result = [];
        // Locations are numbered as the parser meets them, so this is source order. OrderBy is stable.
        foreach ((int index, string message, bool isError) in _entries.OrderBy(entry => entry.Location))
        {
            Location location = unit.Locations[index];
            string text = message;
            if (location.Macro >= 0)
            {
                text += $" (line {location.MacroLine} of macro {unit.MacroNames[location.Macro]})";
            }
            if (location.AsmLine > 0)
            {
                text += $" (line {location.AsmLine} of the generated assembly {unit.Files[location.AsmFile]})";
            }
            result.Add(new Diagnostic(unit.Files[location.File], location.Line, text, isError));
        }
        return result;
    }
}
