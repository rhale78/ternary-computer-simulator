using System.Text.RegularExpressions;
using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage.Bare;

/// <summary>Makes a <see cref="BareProgram"/> out of assembly text, numbers or a finished program.</summary>
public static partial class BareReader
{
    private const int TryteTrits = 9;

    /// <param name="name">For messages and the listing.</param>
    /// <param name="text">Assembly.</param>
    /// <param name="address">Load address. Null: what a leading .org says, else <see cref="BareProgram.UsualAddress"/>.</param>
    /// <param name="start">Label or number. Null: _start, else the first address.</param>
    /// <param name="stop">Gives up.</param>
    /// <exception cref="BareProgramException">The text has mistakes.</exception>
    public static BareProgram FromAssembly(string name, string text, int? address = null, string? start = null, CancellationToken stop = default)
    {
        SourceText source = new SourceText(name, text);
        int first = address ?? LeadingOrigin(text) ?? BareProgram.UsualAddress;
        CheckAddress(first, 0);
        AssemblyOutput output = Assembler.Assemble([source], new AssemblerOptions { AbsoluteBase = first, Stop = stop });
        if (!output.Success || output.Program is null || output.Symbols is null)
        {
            throw new BareProgramException(output.Diagnostics);
        }
        ExecutableFile program = output.Program;
        if (program.Image.Length == 0)
        {
            throw new BareProgramException("There is no instruction in this text.");
        }
        int size = program.Image.Length + program.BssSize;
        CheckEnd(first, size, 0);
        return new BareProgram
        {
            Name = name,
            Pieces = [new BarePiece(first, program.Image)],
            Base = first,
            Size = size,
            Start = FindStart(start, output.Symbols, first, first + program.EntryOffset),
            Symbols = output.Symbols,
            Source = source,
            Messages = output.Diagnostics,
        };
    }

    /// <summary>One tryte after the other, separated by blanks or new lines, with "address:" where a new place begins. ; starts a comment.</summary>
    /// <exception cref="BareProgramException">The text has mistakes.</exception>
    public static BareProgram FromNumbers(string name, string text, int? address = null, string? start = null)
    {
        List<(int Address, List<short> Trytes)> pieces = [];
        List<(int Address, int Line)> places = [];
        HashSet<int> taken = [];
        int next = address ?? BareProgram.UsualAddress;
        bool isNew = true;
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            int line = i + 1;
            string content = lines[i].Split(';')[0];
            // "1000 : 5" and "1000:5" mean the same.
            string spaced = content.Replace(":", ": ");
            foreach (string token in SpaceBeforeColon().Replace(spaced, ":").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (token[^1] == ':')
                {
                    next = ReadNumber(token[..^1], line);
                    isNew = true;
                    continue;
                }
                int value = ReadNumber(token, line);
                if (Math.Abs(value) > T3.TryteMax || DigitsOf(token) > TryteTrits)
                {
                    throw Wrong(name, line, $"{token} does not fit into a tryte, which holds -9841 to 9841. A word is two trytes, the low one first.");
                }
                CheckAddress(next, line);
                if (!taken.Add(next))
                {
                    throw Wrong(name, line, $"Address {next} has got a number already.");
                }
                if (isNew)
                {
                    pieces.Add((next, []));
                    isNew = false;
                }
                pieces[^1].Trytes.Add((short)value);
                places.Add((next, line));
                next++;
            }
        }
        if (pieces.Count == 0)
        {
            throw new BareProgramException("There are no numbers in this text.");
        }
        List<(int Address, List<short> Trytes)> inRam = pieces.Where(p => IsRam(p.Address)).ToList();
        if (inRam.Count == 0)
        {
            throw new BareProgramException("A program needs numbers in RAM, not only in video memory.");
        }
        int lowest = inRam.Min(p => p.Address);
        int end = inRam.Max(p => p.Address + p.Trytes.Count);
        SymbolFile symbols = new SymbolFile([name], places.Where(p => IsRam(p.Address)).OrderBy(p => p.Address)
            .Select(p => new LineRecord(p.Address - lowest, 0, p.Line)), []);
        return new BareProgram
        {
            Name = name,
            Pieces = pieces.Select(p => new BarePiece(p.Address, p.Trytes.ToArray())).ToArray(),
            Base = lowest,
            Size = end - lowest,
            Start = FindStart(start, symbols, lowest, inRam[0].Address),
            Symbols = symbols,
            Source = new SourceText(name, text),
        };
    }

    /// <exception cref="BareProgramException">It does not fit, or there is no such start.</exception>
    public static BareProgram FromExecutable(string name, ExecutableFile file, SymbolFile? symbols, int? address = null, string? start = null)
    {
        if (file.Libraries.Count > 0)
        {
            throw new BareProgramException($"{name} needs the shared library {file.Libraries[0].Name} {file.Libraries[0].Version}, and without TernDOS nobody loads it. Build the program without --shared.");
        }
        int first = address ?? BareProgram.UsualAddress;
        CheckAddress(first, 0);
        int size = file.Image.Length + file.BssSize;
        CheckEnd(first, size, 0);
        SymbolFile names = symbols ?? new SymbolFile([], [], []);
        return new BareProgram
        {
            Name = name,
            Pieces = [new BarePiece(first, file.RelocateTo(first))],
            Base = first,
            Size = size,
            Start = FindStart(start, names, first, first + file.EntryOffset),
            Symbols = names,
        };
    }

    /// <summary>True when the first thing in the text is a number or an address, which no line of assembly begins with.</summary>
    public static bool LooksLikeNumbers(string text)
    {
        foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            string[] tokens = line.Split(';')[0].Replace(":", ": ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length > 0)
            {
                return char.IsAsciiDigit(tokens[0][0]) || tokens[0][0] is '+' or '-';
            }
        }
        return false;
    }

    /// <summary>A program that begins with .org says itself where it belongs.</summary>
    private static int? LeadingOrigin(string text)
    {
        foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            string content = line.Split(';')[0].Trim();
            if (content.Length == 0 || content.StartsWith(".equ", StringComparison.OrdinalIgnoreCase) || content.Equals(".text", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            return content.StartsWith(".org", StringComparison.OrdinalIgnoreCase) && T3.TryParse(content[4..].Trim(), out int address) ? address : null;
        }
        return null;
    }

    private static int FindStart(string? start, SymbolFile symbols, int first, int usual)
    {
        string wanted = (start ?? "").Trim();
        if (wanted.Length == 0)
        {
            return usual;
        }
        if (T3.TryParse(wanted, out int address))
        {
            return address;
        }
        return symbols.Find(wanted) is int offset
            ? first + offset
            : throw new BareProgramException($"The program has no label {wanted} to start at.");
    }

    /// <summary>Signs alone are trits: +-0 is 6. A sign in front of digits is a sign.</summary>
    private static int ReadNumber(string token, int line)
    {
        bool isTrits = token.Length > 1 && token.All((char c) => c is '+' or '-' or '0') && (token.Length == TryteTrits || token.AsSpan(1).ContainsAny('+', '-'));
        if (T3.TryParse(isTrits ? "0t" + token.Replace('+', '1').Replace('-', 'T') : token, out int value))
        {
            return value;
        }
        throw Wrong("", line, $"'{token}' is not a number. Write 42, trits as +-0 or 0t1T0, or base 27 as 0z01M.");
    }

    private static int DigitsOf(string token)
    {
        return token.StartsWith("0t", StringComparison.OrdinalIgnoreCase) ? token.Length - 2 : 0;
    }

    internal static bool IsRam(int address)
    {
        return Math.Abs(address) <= MemorySystem.RamMax || address is >= MemorySystem.UpperMin and <= MemorySystem.UpperMax;
    }

    private static void CheckAddress(int address, int line)
    {
        if (!IsRam(address) && Math.Abs((long)address - MemorySystem.VramCentre) > MemorySystem.VramSize / 2)
        {
            throw Wrong("", line, $"There is no memory to write to at {address}. RAM goes from -{MemorySystem.RamMax} to {MemorySystem.RamMax}, the upper RAM from {MemorySystem.UpperMin} to {MemorySystem.UpperMax}.");
        }
    }

    private static void CheckEnd(int first, int size, int line)
    {
        bool upper = first >= MemorySystem.UpperMin;
        if (first + (long)size - 1 > (upper ? MemorySystem.UpperMax : MemorySystem.RamMax))
        {
            throw Wrong("", line, $"The program has {size} trytes and does not fit between {first} and the end of the {(upper ? "upper " : "")}RAM.");
        }
    }

    private static BareProgramException Wrong(string file, int line, string message)
    {
        return new BareProgramException([new Diagnostic(file, line, message, true)]);
    }

    [GeneratedRegex(@"\s+:")]
    private static partial Regex SpaceBeforeColon();
}
