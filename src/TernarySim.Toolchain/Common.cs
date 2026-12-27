namespace TernarySim.Toolchain;

/// <summary>One source file, already read. The path is only used for messages and debug information.</summary>
public sealed record SourceText(string Path, string Text);

/// <summary>A message about one source line. Warnings have <see cref="IsError"/> false.</summary>
public sealed record Diagnostic(string File, int Line, string Message, bool IsError)
{
    public override string ToString()
    {
        return $"{File}({Line}): {(IsError ? "error" : "warning")}: {Message}";
    }
}

/// <summary>Finds an included file. Returns null when it does not exist.</summary>
public delegate SourceText? IncludeLoader(string name, string? includedFrom);
