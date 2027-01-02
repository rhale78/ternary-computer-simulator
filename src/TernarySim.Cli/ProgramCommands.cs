using System.Globalization;
using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Storage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Cli;

/// <summary>The commands around one program: asm, cc and dis.</summary>
internal static class ProgramCommands
{
    public const string AsmUsage =
        """
        tern asm in.asm [more.asm ...] [-o out.exe] [--runtime] [--lib folder]

          -o         the program; its symbols go beside it as .sym. Default: the first source with .exe
          --runtime  add crt0 and the C library, for a program that starts at main
          --lib      the library folder, default os/lib
        """;

    public const string CcUsage =
        """
        tern cc in.c [more.c more.asm ...] [-o out.exe] [-S] [-B] [-O0 | -O2] [--shared] [--lib folder] [--time seconds]

          -o     the program; its symbols go beside it as .sym. Default: the first source with .exe
          -S     stop at the assembly of one source: to -o, or to the screen
          -B     check indexes and the heap while the program runs, as CC /B does on the machine
          -O0    no optimisation, code that follows the source line by line
          -O2    faster: tiny functions are written where they are called, last calls become jumps
          --shared  use the shared libraries of C:\STORE: the program is smaller and needs exactly
                 the versions that it was built with. Not with -B
          --lib  the library folder, default os/lib
          --time give up after so many seconds, default 60
        """;

    public const string DisUsage =
        """
        tern dis file.exe

          Prints the header and the code. Names come from file.sym beside it. For a program of the system
          they come from the folder symbols that tern build and the server write.
          Offsets count from the start of the image; trytes are shown in base 27.
        """;

    public static int Assemble(IReadOnlyList<string> arguments, TextWriter output, TextWriter errors)
    {
        CommandArguments parsed = CommandArguments.Parse(arguments, ["--runtime"], ["-o", "--lib"]).Expect(1, int.MaxValue);
        List<SourceText> sources = parsed.Positionals.Select(SourceFolders.Read).ToList();
        AssemblyOutput result;
        if (parsed.Has("--runtime"))
        {
            result = ProgramBuilder.Build(sources, SourceFolders.FindLibrary(parsed.Value("--lib")));
        }
        else
        {
            // Without the runtime a program can be assembled anywhere, so a missing library is no error.
            string library = parsed.Value("--lib") is string given ? SourceFolders.FindLibrary(given) : FindLibraryOrHere();
            result = Assembler.Assemble(sources, new AssemblerOptions { Include = SourceFolders.Includes(library) });
        }
        return Save(result, parsed, output, errors);
    }

    public static int Compile(IReadOnlyList<string> arguments, TextWriter output, TextWriter errors)
    {
        CommandArguments parsed = CommandArguments.Parse([.. arguments.Select(argument => argument is "/B" or "/b" or "-b" ? "-B" : argument)], ["-S", "-O0", "-O2", "-B", "--shared"], ["-o", "--lib", "--time"]).Expect(1, int.MaxValue);
        int seconds = 60;
        if (parsed.Value("--time") is string time && (!int.TryParse(time, NumberStyles.None, CultureInfo.InvariantCulture, out seconds) || seconds is < 1 or > 86_400))
        {
            throw new UsageException("--time needs a number of seconds from 1 to 86400.");
        }
        using TimeLimit stop = new TimeLimit(TimeSpan.FromSeconds(seconds));
        try
        {
            return Compile(parsed, output, errors, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsOver)
        {
            errors.WriteLine($"error: compiling took longer than {seconds} second{(seconds == 1 ? "" : "s")} and was given up; split long functions, or allow more time with --time");
            return 1;
        }
    }

    private static int Compile(CommandArguments parsed, TextWriter output, TextWriter errors, CancellationToken stop)
    {
        string library = SourceFolders.FindLibrary(parsed.Value("--lib"));
        List<SourceText> sources = parsed.Positionals.Select(SourceFolders.Read).ToList();
        if (parsed.Has("-S"))
        {
            if (sources.Count != 1)
            {
                throw new UsageException("-S takes one source.");
            }
            CompilerOutput compiled = CompileOne(sources[0], library, !parsed.Has("-O0"), parsed.Has("-O2"), parsed.Has("-B"), stop);
            SourceFolders.Print(compiled.Diagnostics, errors);
            if (!compiled.Success)
            {
                return 1;
            }
            if (parsed.Value("-o") is string target)
            {
                File.WriteAllText(target, compiled.Assembly);
            }
            else
            {
                output.Write(compiled.Assembly);
            }
            return 0;
        }
        IReadOnlyList<SharedLibrary>? shared = null;
        if (parsed.Has("--shared"))
        {
            if (parsed.Has("-B"))
            {
                throw new UsageException("-B brings a malloc of its own, and a shared library cannot use it. Leave out -B or --shared.");
            }
            SharedLibrarySet set = SharedLibraryBuilder.BuildAll(Path.GetDirectoryName(Path.GetFullPath(library))!);
            SourceFolders.Print(set.Diagnostics, errors);
            if (set.Libraries.Count == 0)
            {
                errors.WriteLine("error: there are no shared libraries: the folder store beside the library folder has the plans for them");
                return 1;
            }
            shared = set.Libraries;
        }
        AssemblyOutput result = ProgramBuilder.Build(sources, library, new AssemblerOptions { Stop = stop }, shared: shared, optimize: !parsed.Has("-O0"), checks: parsed.Has("-B") ? _ => true : null, faster: parsed.Has("-O2"));
        int code = Save(result, parsed, output, errors);
        if (code == 0 && result.BoundsOff > 0)
        {
            output.WriteLine($"index checks are switched off in {result.BoundsOff} place{(result.BoundsOff == 1 ? "" : "s")}.");
        }
        return code;
    }

    public static int Disassemble(IReadOnlyList<string> arguments, TextWriter output, TextWriter errors)
    {
        string path = CommandArguments.Parse(arguments, [], []).Expect(1, 1).At(0)!;
        short[] trytes = TryteFile.Read(path);
        ExecutableFile program = ExecutableFile.Parse(trytes);
        SymbolFile? symbols = SourceFolders.SymbolsOf(path, trytes);

        output.WriteLine($"; {Path.GetFileName(path)}: entry {program.EntryOffset}, text {program.TextSize}, data {program.Image.Length - program.TextSize}, "
            + $"bss {program.BssSize}, stack {program.StackSize}, relocations {program.Relocations.Length}");
        if (symbols is null)
        {
            output.WriteLine($"; There are no names: {Path.ChangeExtension(Path.GetFileName(path), ".sym")} is not beside it, and no folder symbols of a system knows it.");
        }
        // Calls of a library count as if the library and the program stood at the same place; only the loader knows better.
        Dictionary<int, string> intoLibrary = [];
        foreach (LibraryUse use in program.Libraries)
        {
            output.WriteLine($"; needs {use.Name} {use.Version}");
            foreach ((int[] places, string part, bool isDistance) in ((int[], string, bool)[])[(use.Calls, "", true), (use.Addresses, "", false), (use.Variables, "variables of ", false)])
            {
                foreach (int place in places)
                {
                    int value = T3.Join(program.Image[place], program.Image[place + 1]) + (isDistance ? place + 2 : 0);
                    intoLibrary[place] = $"{part}{use.Name}+{value}";
                }
            }
        }
        string? NameOf(int offset)
        {
            return symbols?.SymbolAt(offset) is (string name, int start) && start == offset ? name : null;
        }

        short[] image = program.Image;
        (string File, int Line)? lastLine = null;
        int position = 0;
        while (position < program.TextSize)
        {
            if (NameOf(position) is string label)
            {
                output.WriteLine($"{label}:");
            }
            (string File, int Line)? line = symbols?.LineAt(position);
            if (line is not null && line != lastLine)
            {
                output.WriteLine($"; {line.Value.File}:{line.Value.Line}");
            }
            lastLine = line;

            Instruction instruction = Instruction.Decode(image[position], At(image, position + 1), At(image, position + 2));
            int length = instruction.IsLegal ? instruction.Length : 1;
            if (position + length > program.TextSize)
            {
                length = 1;
            }
            string shown = string.Join(' ', image.Skip(position).Take(length).Select(tryte => T3.ToBase27(tryte, 3)));
            string text = instruction.IsLegal && length == instruction.Length
                ? Disassembler.Format(instruction, position, NameOf)
                : $".tryte {image[position]}";
            if (length == 3 && intoLibrary.TryGetValue(position + 1, out string? where))
            {
                text = $"{text,-24}; {where}";
            }
            output.WriteLine($"{position,7}  {shown,-11}  {text}");
            position += length;
        }
        return 0;
    }

    private static short At(short[] image, int index)
    {
        return index < image.Length ? image[index] : (short)0;
    }

    private static string FindLibraryOrHere()
    {
        try
        {
            return SourceFolders.FindLibrary(null);
        }
        catch (DirectoryNotFoundException)
        {
            return Directory.GetCurrentDirectory();
        }
    }

    private static CompilerOutput CompileOne(SourceText source, string library, bool optimize, bool faster, bool checks, CancellationToken stop)
    {
        return TernCompiler.Compile(source, new CompilerOptions
        {
            Include = SourceFolders.Includes(library),
            Optimize = optimize,
            Faster = faster,
            Bounds = checks,
            CheckedProgram = checks,
            Stop = stop,
            UnitName = Path.GetFileNameWithoutExtension(source.Path),
        });
    }

    private static int Save(AssemblyOutput result, CommandArguments arguments, TextWriter output, TextWriter errors)
    {
        SourceFolders.Print(result.Diagnostics, errors);
        if (!result.Success || result.Program is null)
        {
            return 1;
        }
        string target = arguments.Value("-o") ?? Path.ChangeExtension(arguments.At(0)!, ".exe");
        short[] trytes = result.Program.ToTrytes();
        TryteFile.Write(target, trytes);
        if (result.Symbols is not null)
        {
            File.WriteAllText(Path.ChangeExtension(target, ".sym"), result.Symbols.ToText());
        }
        output.WriteLine($"{target}: {trytes.Length} trytes, text {result.Program.TextSize}, "
            + $"data {result.Program.Image.Length - result.Program.TextSize}, bss {result.Program.BssSize}");
        foreach (LibraryUse use in result.Program.Libraries)
        {
            output.WriteLine($"  needs {use.Name} {use.Version}, which has {use.VariablesSize} trytes of variables for each program");
        }
        return 0;
    }
}
