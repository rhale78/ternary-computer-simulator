using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Kernel;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>Commands that replace a file. When the new content does not get onto the disk as a whole, the old one stays.</summary>
public sealed class FullDiskTests
{
    private const string Old = @"C:\T\OLD.TXT";

    private static string Text(char letter, int sectors)
    {
        return new string(letter, sectors * 729);
    }

    private static ShellSystem Boot(int free, params (string Path, string Text)[] files)
    {
        return ShellSystem.Boot(volume =>
        {
            foreach ((string path, string text) in files)
            {
                volume.WriteText(path, text);
            }
            volume.WriteText(@"C:\FILL", Text('f', volume.FreeSectors - free));
        });
    }

    [Fact]
    public void Copy_over_a_file_that_the_disk_has_no_room_for_keeps_it()
    {
        ShellSystem system = Boot(4, (Old, Text('o', 9)), (@"C:\T\BIG.TXT", Text('b', 12)));
        string output = system.Run(@"copy \t\big.txt \t\old.txt");
        Assert.Contains("disk is full", output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("0 files copied", output);
        Assert.Equal(Text('o', 9), system.CheckedVolume().ReadText(Old));
        Assert.Contains("disk is full", system.Run(@"copy \t\big.txt \t\new.txt"), StringComparison.OrdinalIgnoreCase);
        TfsVolume volume = system.CheckedVolume();
        Assert.False(volume.Exists(@"C:\T\NEW.TXT"));
        Assert.Equal(4, volume.FreeSectors);
    }

    [Fact]
    public void Files_that_are_joined_replace_the_old_one_together_or_not_at_all()
    {
        ShellSystem system = Boot(4, (Old, Text('o', 9)), (@"C:\T\A.TXT", Text('a', 2)), (@"C:\T\B.TXT", Text('b', 5)), (@"C:\T\C.TXT", "c"));
        string output = system.Run(@"copy \t\a.txt+\t\b.txt+\t\c.txt \t\old.txt");
        Assert.Contains("disk is full", output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("0 files joined", output);
        Assert.Equal(Text('o', 9), system.CheckedVolume().ReadText(Old));
        Assert.Contains("2 files joined", system.Run(@"copy \t\a.txt+\t\c.txt \t\old.txt"));
        Assert.Equal(Text('a', 2) + "c", system.CheckedVolume().ReadText(Old));
    }

    [Fact]
    public void Output_that_does_not_fit_keeps_the_old_file()
    {
        ShellSystem system = Boot(1, (Old, "important"), (@"C:\T\BIG.TXT", Text('b', 12)));
        Assert.Contains("Is the disk full?", system.Run(@"type \t\big.txt > \t\old.txt"));
        Assert.Equal("important", system.CheckedVolume().ReadText(Old));
    }

    /// <summary>The assembly of CC -S, a program and a listing.</summary>
    [Fact]
    public void What_CC_and_ASM_have_no_room_for_leaves_the_old_file()
    {
        string old = Text('o', 1);
        ShellSystem system = Boot(3, (@"C:\T\P.C", string.Concat(Enumerable.Range(0, 100).Select((int i) => $"int f{i}(int a)\n{{\n    return a * {i};\n}}\n"))), (@"C:\T\Q.ASM", "_start: NOP\n" + string.Concat(Enumerable.Repeat("; nothing\n", 300))),
            (@"C:\T\P.ASM", old), (@"C:\T\Q.LST", old), (@"C:\T\R.ASM", "_start: NOP\n.data\n.space 3000\n"), (@"C:\T\R.EXE", old), (@"C:\T\R.SYM", old), (@"C:\T\Q.EXE", old), (@"C:\T\Q.SYM", old));
        system.Run(@"cd \t");
        foreach (string command in (string[])["cc p.c -S", "asm r.asm", "asm q.asm -l q.lst"])
        {
            Assert.Contains("disk is full", system.Run(command), StringComparison.OrdinalIgnoreCase);
        }
        TfsVolume volume = system.CheckedVolume();
        Assert.All((string[])["P.ASM", "Q.LST", "R.EXE", "R.SYM"], (string name) => Assert.Equal(old, volume.ReadText(@"C:\T\" + name)));
        Assert.Equal(9, volume.List(@"C:\T").Count());
    }

    [Fact]
    public void A_copy_that_is_interrupted_keeps_the_old_file()
    {
        // 2026-12-26: was 5000 and 4000 sectors, for which the disk has no room any more beside the system
        ShellSystem system = Boot(1300, (Old, "important"), (@"C:\T\BIG.TXT", Text('b', 1000)));
        system.Session.Type("copy \\t\\big.txt \\t\\old.txt\n");
        Assert.True(system.Session.RunUntil(s => s.KeysWaiting == 0 && s.Computer.Disk.SectorsWritten > 100, 100_000_000), system.Screen);
        system.Session.Press('C', '\u0003', ctrl: true);
        system.Session.RunFor(100_000_000);
        Assert.Contains("0 files copied", system.Screen);
        Assert.Equal("important", system.CheckedVolume().ReadText(Old));
    }

    [Fact]
    public void Copy_over_a_file_survives_a_power_cut_at_any_moment()
    {
        RecordingDisk? recorder = null;
        ShellSystem system = ShellSystem.Boot(volume =>
        {
            volume.WriteText(Old, Text('o', 9));
            volume.WriteText(@"C:\T\BIG.TXT", Text('b', 25) + "end");
            volume.WriteText(@"C:\FILL", Text('f', volume.FreeSectors - 27));
        }, disk => recorder = new RecordingDisk(disk));
        Assert.Contains("1 file copied", system.Run(@"copy \t\big.txt \t\old.txt"));
        Assert.Equal(Text('b', 25) + "end", system.CheckedVolume().ReadText(Old));
        recorder!.AfterEachWrite((volume, story) =>
        {
            string now = volume.ReadText(Old);
            Assert.True(now == Text('o', 9) || now == Text('b', 25) + "end", $"{story}: {now.Length} trytes, {now.Distinct().Count()} different");
        });
    }
}
