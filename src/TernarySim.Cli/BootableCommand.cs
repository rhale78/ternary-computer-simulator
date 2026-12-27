using TernarySim.Core;
using TernarySim.Storage;
using TernarySim.SystemImage;
using TernarySim.SystemImage.Bare;

namespace TernarySim.Cli;

/// <summary>"tern bootable": a disk or a ROM that starts one program in place of TernDOS.</summary>
internal static class BootableCommand
{
    public const string Usage =
        """
        tern bootable file [-o target] [--rom] [--address n] [--start n]

          Makes a disk image whose boot sector loads this program and not TernDOS. Nothing else runs then.
          file       assembly, numbers or an .exe, as for tern run --bare
          -o         default: the name of the program with .tfs, or .trytes for a ROM
          --rom      make a ROM that takes the place of the BIOS; the program is copied to RAM and started
          --address  where the program goes, default 1000 or what a leading .org says
          --start    label or address of the first instruction, default _start or the first address

          Start it with: tern run program.tfs, or tern run --rom program.trytes
        """;

    public static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter errors)
    {
        CommandArguments parsed = CommandArguments.Parse(arguments, ["--rom"], ["-o", "--address", "--start"]).Expect(1, 1);
        string file = parsed.At(0)!;
        bool rom = parsed.Has("--rom");
        string target = parsed.Value("-o") ?? Path.ChangeExtension(file, rom ? ".trytes" : ".tfs");
        int? address = null;
        if (parsed.Value("--address") is string place)
        {
            address = T3.TryParse(place, out int number) ? number : throw new UsageException($"--address needs a number, not '{place}'.");
        }
        try
        {
            BareProgram program = BareCommand.Read(file, address, parsed.Value("--start"));
            if (rom)
            {
                TryteFile.Write(target, BootMedia.MakeRom(program));
            }
            else
            {
                DiskFile.Create(target, BootMedia.MakeDisk(program, SystemBuilder.BuildBoot(SourceFolders.FindOs(null))));
            }
            output.WriteLine($"{target}: starts {program.Name}, {program.Size} trytes from address {program.Base}");
            return 0;
        }
        catch (BareProgramException e)
        {
            return BareCommand.Refuse(e, errors);
        }
    }
}
