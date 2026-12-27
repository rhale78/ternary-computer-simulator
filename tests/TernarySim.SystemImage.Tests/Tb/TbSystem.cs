using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Basic;
using TernarySim.SystemImage.Tests.Edit;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Tb;

/// <summary>TB.EXE on a disk of its own. The keys are pressed and the screen is read as in the tests of EDIT.</summary>
internal static class TbSystem
{
    public const int F1 = KeyMap.F1;
    public const int Escape = 27;
    public const int Enter = 13;
    public const int Up = 38;
    public const int Down = 40;

    private static readonly Lazy<AssemblyOutput> Program = new(() => BasicSystem.BuildProgram(Path.Combine("bin", "tb")));

    /// <summary>Starts TB with the program in C:\T\P.BAS and waits until it is on the screen.</summary>
    public static EditSystem Open(string program, params (string Path, string Text)[] files)
    {
        return Start(@"C:\T\P.BAS", [(@"C:\T\P.BAS", program.Replace("\r\n", "\n")), .. files]);
    }

    public static EditSystem Start(string arguments, params (string Path, string Text)[] files)
    {
        EditSystem system = EditSystem.Boot(volume =>
        {
            SystemBuilder.InstallProgram(volume, @"C:\BIN\TB.EXE", Program.Value);
            volume.WriteText(@"C:\HELP\TB.HLP", File.ReadAllText(HelpFile).Replace("\r\n", "\n"));
            foreach ((string path, string text) in files)
            {
                volume.WriteText(path, text);
            }
        });
        system.Session.Type($"CD \\T\nTB {arguments}\n");
        system.Expect("Immediate");
        system.Settle();
        return system;
    }

    public static string HelpFile => Path.Combine(LibraryHost.OsFolder, "disk", "HELP", "TB.HLP");

    public static EditSystem F(this EditSystem tb, int number, bool shift = false, bool ctrl = false)
    {
        return tb.Press(F1 + number - 1, shift: shift, ctrl: ctrl);
    }

    /// <summary>Shift+F5, then waits for the end of the program.</summary>
    public static string RunToEnd(this EditSystem tb)
    {
        tb.F(5, shift: true);
        tb.Expect("Press any key");
        string output = tb.Screen;
        tb.Press(' ', ' ');
        tb.Expect("Immediate");
        return output;
    }

    /// <summary>The row of the screen that has this text, or -1.</summary>
    public static int Row(this EditSystem tb, string text)
    {
        return Array.FindIndex(tb.Rows, row => row.Contains(text, StringComparison.Ordinal));
    }

    /// <summary>The colour of the cell in the middle of a row.</summary>
    public static int Colour(this EditSystem tb, int row, int column = 70)
    {
        return tb.Session.Computer.Memory.ReadTryte(1594323 + HeadlessSession.TextPages + (2 * ((row * 80) + column)) + 1);
    }
}
