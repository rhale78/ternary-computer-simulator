using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Basic;
using TernarySim.SystemImage.Tests.Edit;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Tide;

/// <summary>TIDE.EXE on a disk of its own, without the compiler. The keys are pressed and the screen is read as in the tests of EDIT.</summary>
internal static class TideSystem
{
    public const int Tab = 9;
    public const int Enter = 13;
    public const int Escape = 27;
    public const int End = 35;
    public const int Home = 36;
    public const int Up = 38;
    public const int Down = 40;

    private static readonly Lazy<AssemblyOutput> Program = new(() => BasicSystem.BuildProgram(Path.Combine("bin", "tide")));

    public static int Size => Program.Value.Program!.ToTrytes().Length;

    public static string HelpFile => Path.Combine(LibraryHost.OsFolder, "disk", "HELP", "TIDE.HLP");

    /// <summary>Starts TIDE with the program in C:\T\P.TCT.</summary>
    public static EditSystem Open(string program, params (string Path, string Text)[] files)
    {
        return Start("P", [(@"C:\T\P.TCT", program.ReplaceLineEndings("\n")), .. files]);
    }

    public static EditSystem Start(string arguments, params (string Path, string Text)[] files)
    {
        EditSystem system = EditSystem.Boot(volume =>
        {
            SystemBuilder.InstallProgram(volume, @"C:\BIN\TIDE.EXE", Program.Value);
            volume.WriteText(@"C:\HELP\TIDE.HLP", File.ReadAllText(HelpFile).ReplaceLineEndings("\n"));
            foreach ((string path, string text) in files)
            {
                volume.WriteText(path, text);
            }
        });
        system.Session.Type($"CD \\T\nTIDE {arguments}\n");
        system.Expect("Help");
        system.Settle();
        system.Session.RunFor(8_000_000);                           // it takes 5 to 6 million: the words of the language are read in the background
        return system;
    }

    public static EditSystem F(this EditSystem tide, int number, bool shift = false, bool ctrl = false)
    {
        return tide.Press(KeyMap.F1 + number - 1, shift: shift, ctrl: ctrl);
    }

    /// <summary>The row of the screen that has this text, or -1.</summary>
    public static int Row(this EditSystem tide, string text)
    {
        return Array.FindIndex(tide.Rows, row => row.Contains(text, StringComparison.Ordinal));
    }

    /// <summary>The attribute of a cell.</summary>
    public static int Colour(this EditSystem tide, int row, int column)
    {
        return tide.Session.Computer.Memory.ReadTryte(1594323 + HeadlessSession.TextPages + (2 * ((row * 80) + column)) + 1);
    }

    /// <summary>The program as it is on the disk after Ctrl+S.</summary>
    public static string Saved(this EditSystem tide)
    {
        tide.Press('S', '\u0013', ctrl: true);
        tide.Settle();
        return tide.CheckedVolume().ReadText(@"C:\T\P.TCT");
    }
}
