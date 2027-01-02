namespace TernarySim.Toolchain.Formats;

/// <summary>The two halves of a shared library: docs/spec/14-shared-libraries.md.</summary>
public enum LibraryPart
{
    /// <summary>Code and constants. They are in memory once, for all programs.</summary>
    Shared,

    /// <summary>Variables. Every program has its own.</summary>
    Own,
}

/// <summary>Where a name of a library is, counted from the beginning of its part.</summary>
public readonly record struct LibraryName(LibraryPart Part, int Offset);

/// <summary>A library that a program can be built with.</summary>
/// <param name="VariablesSize">Trytes of variables that every program gets, with and without a first value.</param>
/// <param name="Digest">See <see cref="LibraryFile.Digest"/>.</param>
/// <param name="Needs">Libraries that it uses itself. A program has to list them, too, because it has their variables.</param>
public sealed record LibraryReference(string Name, string Version, int Checksum, int VariablesSize, IReadOnlyDictionary<string, LibraryName> Names, byte[]? Digest = null, IReadOnlyList<string>? Needs = null);

/// <summary>A library that a program or another library needs, and the places in the image that wait for its address.</summary>
public sealed class LibraryUse
{
    public required string Name { get; init; }

    public required string Version { get; init; }

    public required int Checksum { get; init; }

    /// <summary>What nobody can forge, see <see cref="LibraryFile.Digest"/>.</summary>
    public byte[] Digest { get; init; } = new byte[LibraryFile.DigestSize];

    public required int VariablesSize { get; init; }

    /// <summary>Distances of calls and jumps. The loader adds the address of the shared part less that of the program.</summary>
    public int[] Calls { get; init; } = [];

    /// <summary>The loader adds the address of the shared part.</summary>
    public int[] Addresses { get; init; } = [];

    /// <summary>The loader adds the address of the variables that this program has of the library.</summary>
    public int[] Variables { get; init; } = [];
}

/// <summary>Two labels that every library has.</summary>
public static class SharedNames
{
    /// <summary>The base word, in the shared part: where the variables are that the running program has of this library.</summary>
    public static string Base(string library)
    {
        return "__base_" + library;
    }

    /// <summary>The first of the variables.</summary>
    public static string Variables(string library)
    {
        return "__variables_" + library;
    }

    /// <summary>Behind the last of them. It is the last source of the library, and tells a debugger where the variables end.</summary>
    public static string EndSource(string library)
    {
        return $"        .bss\n__end_{library}:\n";
    }

    /// <summary>Both, as the first source of the library.</summary>
    public static string Source(string library)
    {
        return $"        .text\n{Base(library)}:\n        .word 0\n        .data\n{Variables(library)}:\n        .text\n";
    }
}
