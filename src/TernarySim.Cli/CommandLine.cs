namespace TernarySim.Cli;

/// <summary>Finds the command. Exit codes: 0 done, 1 failed, 2 wrong usage.</summary>
internal static class CommandLine
{
    private const string Overview =
        """
        tern: tools for the TERN-1 balanced ternary computer

          tern asm    assemble a program
          tern cc     compile Tern C
          tern dis    disassemble a program
          tern build  build the ROM and the system disk from the os folder
          tern run    start the machine without a browser and print its screen
          tern bootable  put a program on a disk or into a ROM that starts it instead of TernDOS
          tern disk   look into a disk image or change it
          tern convert  turn files into other forms: texts, bytes, trits in bytes
          tern bench  measure how fast the engines run
          tern export write the processor as Verilog

        'tern help <command>' shows the details.
        """;

    private sealed record Command(string Usage, Func<IReadOnlyList<string>, TextWriter, TextWriter, int> Run);

    private static readonly Dictionary<string, Command> Commands = new()
    {
        ["asm"] = new Command(ProgramCommands.AsmUsage, ProgramCommands.Assemble),
        ["cc"] = new Command(ProgramCommands.CcUsage, ProgramCommands.Compile),
        ["dis"] = new Command(ProgramCommands.DisUsage, ProgramCommands.Disassemble),
        ["build"] = new Command(SystemCommands.BuildUsage, SystemCommands.Build),
        ["run"] = new Command(SystemCommands.RunUsage, SystemCommands.Run),
        ["bootable"] = new Command(BootableCommand.Usage, BootableCommand.Run),
        ["disk"] = new Command(DiskCommands.Usage, DiskCommands.Run),
        ["convert"] = new Command(ConvertCommand.Usage, ConvertCommand.Run),
        ["bench"] = new Command(BenchCommand.Usage, BenchCommand.Run),
        ["export"] = new Command(ExportCommands.Usage, ExportCommands.Run),
    };

    public static int Run(string[] arguments, TextWriter output, TextWriter errors)
    {
        if (arguments.Length == 0)
        {
            errors.WriteLine(Overview);
            return 2;
        }
        if (arguments[0] is "help" or "-h" or "--help" or "/?")
        {
            output.WriteLine(arguments.Length > 1 && Commands.TryGetValue(arguments[1], out Command? topic) ? topic.Usage : Overview);
            return 0;
        }
        if (!Commands.TryGetValue(arguments[0], out Command? command))
        {
            errors.WriteLine($"Unknown command '{arguments[0]}'.");
            errors.WriteLine();
            errors.WriteLine(Overview);
            return 2;
        }
        if (arguments.Skip(1).Any(argument => argument is "-h" or "--help"))
        {
            output.WriteLine(command.Usage);
            return 0;
        }
        try
        {
            return command.Run(arguments[1..], output, errors);
        }
        catch (UsageException error)
        {
            errors.WriteLine(error.Message);
            errors.WriteLine();
            errors.WriteLine(command.Usage);
            return 2;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            errors.WriteLine($"tern: {error.Message}");
            return 1;
        }
    }
}
