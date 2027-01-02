using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The programs in C:\BIN that belong to the shell.</summary>
public sealed class ToolTests
{
    [Fact]
    public void Chkdsk_FindsNothingOnAGoodDisk_AndDamageOnABadOne()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", new string('x', 2000)));
        string good = system.Run("chkdsk");
        Assert.Contains("No problems found", good);

        // Damage the allocation table behind the back of the kernel: a cluster that nobody owns.
        short[] sector = new short[729];
        system.Disk.ReadSector(54, sector);
        sector[^2] = -1;
        sector[^1] = 0;
        system.Disk.WriteSector(54, sector);
        string bad = system.Run("chkdsk");
        Assert.Contains("1 clusters are marked as used but belong to no file", bad);
        Assert.Contains("problems found", bad);
    }

    [Fact]
    public void Chkdsk_IsNotCaughtInACircleOfFolders()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\CIRCLE\X.TXT", "x"), (@"C:\T\Z.TXT", "z"));
        // The folder CIRCLE in T now leads back to T.
        int cluster = TfsVolume.Open(system.Disk).List(@"C:\").Single(e => e.Name == "T").Start;
        short[] sector = new short[729];
        system.Disk.ReadSector(cluster, sector);
        int entry = Enumerable.Range(0, 27).Select(i => i * TfsEntry.Length)
            .Single(at => sector[at] > 0 && TfsEntry.Read(sector.AsSpan(at, TfsEntry.Length)).Name == "CIRCLE");
        sector[entry + 17] = (short)T3.Lo(cluster);
        sector[entry + 18] = (short)T3.Hi(cluster);
        system.Disk.WriteSector(cluster, sector);
        string text = system.Run("chkdsk");
        Assert.DoesNotContain("overflow", text);
        Assert.Contains(@"C:\T\CIRCLE: cluster", text);
        Assert.Contains("belongs to another file, or the chain is a circle", text);
        Assert.Contains("2 clusters are marked as used but belong to no file", text);
    }

    [Fact]
    public void Tree_DrawsTheFolders()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A\B\X.TXT", "x"), (@"C:\T\C\Y.TXT", "y"));
        Assert.Equal("C:\\T\n├──A\n│  └──B\n└──C\n3 folders", system.Run(@"tree C:\T"));
        Assert.Contains("X.TXT", system.Run(@"tree \t /f"));
    }

    [Fact]
    public void Fc_ShowsDifferencesAndAgreesAgain()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "1\n2\n3\n4\n5\n6\n"), (@"C:\T\B.TXT", "1\n2\nnew\n4\n5\n6\n"));
        system.Run(@"cd \t");
        string text = system.Run("fc a.txt b.txt");
        Assert.Contains("    3: 3\n", text);
        Assert.Contains("    3: new\n", text);
        Assert.DoesNotContain("4: 4", text);
        Assert.Equal("The files are the same", system.Run("fc a.txt a.txt"));
        Assert.Contains("The files are the same", system.Run(@"fc c:\command.exe c:\command.exe"));
    }

    [Fact]
    public void Dump_ShowsThreeNotations()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "AB"));
        string text = system.Run(@"dump \t\a.txt");
        Assert.Matches(@"0 +65 +66 +AB\n +000011T0T +000011T10\n +02U? *", text.Replace(T3Text(65), "000011T0T").Replace(T3Text(66), "000011T10"));
    }

    private static string T3Text(int value)
    {
        return string.Concat(Enumerable.Range(0, 9).Select(i => "T01"[T3.GetTrit(value, 8 - i) + 1]));
    }

    [Fact]
    public void More_StopsAtEveryScreen()
    {
        string text = string.Concat(Enumerable.Range(1, 60).Select(i => $"line {i}\n"));
        ShellSystem system = ShellSystem.Boot((@"C:\T\L.TXT", text));
        system.Session.Type("type \\t\\l.txt | more\n");
        system.Expect("-- More --");
        Assert.Contains("line 24", system.Screen);
        Assert.DoesNotContain("line 25", system.Screen);
        system.Session.Type(" ");
        system.Expect("line 48\n-- More --");
        system.Session.Type("q");
        Assert.Equal("ok", system.Run("echo ok"));
    }

    /// <summary>24 rows fit on the first screen, whatever the size of the file.</summary>
    [Theory]
    [InlineData(48, 50)]
    [InlineData(27, 88)]
    [InlineData(25, 96)]
    [InlineData(24, 100)]
    [InlineData(2400, 1)]
    public void More_ShowsTheRightPercentage(int lines, int percent)
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\L.TXT", string.Concat(Enumerable.Repeat("x\n", lines))));
        system.Session.Type("more \\t\\l.txt\n");
        system.Expect("%) --");
        Assert.Contains($"-- More ({percent}%) --", system.Screen);
    }

    /// <summary>The lesson about memory protection waits for these words.</summary>
    [Fact]
    public void Outside_IsStoppedByThePageGuard_AndByNothingWithoutIt()
    {
        ShellSystem system = ShellSystem.Boot();
        string guarded = system.Run(@"c:\samples\outside");
        Assert.Contains("OUTSIDE was stopped: memory that is not its own", guarded);
        Assert.DoesNotContain("Nobody has stopped me", guarded);
        system.Session.Computer.Cpu.Cfg -= Computer.GuardSwitch;
        Assert.Contains("13. Nobody has stopped me", system.Run(@"c:\samples\outside"));
    }

    [Fact]
    public void Ps_And_Kill()
    {
        ShellSystem system = ShellSystem.Boot();
        string list = system.Run("ps");
        Assert.Matches(@"running .* PS", list);
        Assert.Equal(3, list.Split('\n').Count(l => l.EndsWith("COMMAND", StringComparison.Ordinal)));
        Assert.Contains("no such program", system.Run("kill nobody"));
        Assert.Contains("KILL alone lists them", system.Run("kill 9999"));
        Assert.Contains("free", system.Run("mem"));
    }

    [Fact]
    public void Debug_LoadsAProgramAndReadsItsCode()
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type("debug calc\nu entry 5\n");
        system.Expect("CALL");
        Assert.Matches(@"PUSH  B\n.*PUSH  A\n.*CALL", system.Screen);
        system.Session.Type("e base 72 105\nd base 2\ns base 9 72 105\n? 0t1T0*2\nq\n");
        system.Expect("0t110");
        Assert.Contains("Hi", system.Screen);
    }

    [Fact]
    public void Find_CountsAndNumbers()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "one\ntwo\nONE more\n"), (@"C:\T\B.TXT", "none\n"));
        system.Run(@"cd \t");
        Assert.Equal("---------- A.TXT\n[1]one\n---------- B.TXT\n[1]none", system.Run("find /n one *.txt"));
        Assert.Equal("2", system.Run("type a.txt | find /c /i \"one\""));
    }

    [Fact]
    public void Find_TakesALineOfAnyLengthAsOne()
    {
        string wide = new string('a', 725) + "needle" + new string('b', 3000);
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", $"one\n{wide}\nneedle\n{new string('c', 9000)}needle"));
        system.Run(@"cd \t");
        Assert.Equal("---------- A.TXT: 3", system.Run("find /c needle a.txt"));
        Assert.Equal("---------- A.TXT: 1", system.Run("find /c /v needle a.txt"));
        system.Run("find /n needle a.txt > out.txt");
        string[] lines = system.CheckedVolume().ReadText(@"C:\T\OUT.TXT").TrimEnd('\n').Split('\n');
        Assert.Equal(["---------- A.TXT", "[2]" + wide, "[3]needle", "[4]" + new string('c', 9000) + "needle"], lines);
    }
}
