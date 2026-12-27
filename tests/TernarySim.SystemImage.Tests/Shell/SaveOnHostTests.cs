using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Edit;
using TernarySim.SystemImage.Tests.Link;
using TernarySim.SystemImage.Tests.Network;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>Programs that replace a file on drive H. At every moment there is the old file or the new one.</summary>
public sealed class SaveOnHostTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-save-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    private void AssertAlone()
    {
        Assert.Equal(["OLD.TXT"], Directory.GetFiles(_folder).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData(@"copy c:\t\new.txt h:\old.txt", "new\n")]
    [InlineData(@"copy c:\t\new.txt+c:\t\more.txt h:\old.txt", "new\nmore\n")]
    [InlineData(@"type c:\t\new.txt > h:\old.txt", "new\n")]
    [InlineData(@"type c:\t\new.txt >> h:\old.txt", "old\nnew\n")]
    [InlineData(@"sort h:\old.txt > h:\old.txt", "old\n")]
    public void Commands(string command, string expected)
    {
        using WatchedFolder host = new(_folder, "OLD.TXT", "old\n");
        ShellSystem system = ShellSystem.Boot(host, (@"C:\T\NEW.TXT", "new\n"), (@"C:\T\MORE.TXT", "more\n"));
        system.Run(command);
        Assert.Equal(new[] { "old\n", expected }.Distinct(), host.Seen);
        AssertAlone();
    }

    [Fact]
    public void Edit()
    {
        using WatchedFolder host = new(_folder, "OLD.TXT", "old\n");
        EditSystem edit = EditSystem.Boot(volume => SystemBuilder.InstallProgram(volume, @"C:\BIN\EDIT.EXE", EditSystem.EditorProgram), host);
        edit.Session.Type("EDIT H:\\OLD.TXT\n");
        edit.Expect("old");
        edit.Type("very ").Press(KeyMap.F1 + 1);
        Assert.Contains("Saved.", edit.Screen);
        Assert.Equal(["old\n", "very old\n"], host.Seen);
        AssertAlone();
    }

    [Fact]
    public void LinkReceive()
    {
        using WatchedFolder host = new(_folder, "OLD.TXT", "old\n");
        LinkPair pair = new(ShellSystem.Boot((@"C:\T\OLD.TXT", "new\n")), ShellSystem.Boot(host));
        pair.Right.Session.Type("cls\nlink receive h:\\\n");
        pair.Expect(pair.Right, "Waiting for LINK SEND");
        pair.Left.Session.Type("cls\nlink send c:\\t\\old.txt\n");
        pair.Expect(pair.Right, "Received");
        Assert.Equal(["old\n", "new\n"], host.Seen);
        AssertAlone();
    }

    [Fact]
    public void NetCopy()
    {
        using WatchedFolder host = new(_folder, "OLD.TXT", "old\n");
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\OLD.TXT", "new\n")), ShellSystem.Boot(host));
        group.Stations[0].Session.Type("net share c:\\t\n");
        group.RunUntil(() => group.Stations[0].Session.KeysWaiting == 0);
        Assert.Contains("trytes", group.Run(2, @"net copy 1:old.txt h:\"));
        Assert.Equal(["old\n", "new\n"], host.Seen);
        AssertAlone();
    }

    [Fact]
    public void A_copy_that_does_not_fit_keeps_the_old_file()
    {
        using WatchedFolder host = new(_folder, "OLD.TXT", "old\n", new HostLimits { Growth = 5000, Spare = 0 });
        ShellSystem system = ShellSystem.Boot(host, (@"C:\T\BIG.TXT", new string('b', 9000)));
        Assert.Contains("disk is full", system.Run(@"copy c:\t\big.txt h:\old.txt"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("disk is full", system.Run(@"copy c:\t\big.txt h:\new.txt"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Is the disk full?", system.Run(@"type c:\t\big.txt > h:\old.txt"));
        Assert.Equal(["old\n"], host.Seen);
        AssertAlone();
    }

    /// <summary>Ctrl+C ends the program in the middle of writing, as a mistake in it would.</summary>
    [Fact]
    public void A_program_that_is_stopped_keeps_the_old_file()
    {
        using WatchedFolder host = new(_folder, "OLD.TXT", "old\n");
        ShellSystem system = ShellSystem.Boot(host, (@"C:\T\WRITER.EXE", """
            #include <stdio.h>
            #include <dos.h>
            int main(void)
            {
                FILE *f = fopen("H:\\OLD.TXT", "w");
                fputs("half", f);
                fflush(f);
                puts("Writing.");
                for (;;) {
                    dos_sleep(10);
                }
            }
            """));
        system.Session.Type("c:\\t\\writer\n");
        system.Expect("Writing.");
        system.Session.Press('C', '\u0003', ctrl: true);
        system.Session.RunFor(20_000_000);
        Assert.EndsWith(@"C:\>", system.Screen.TrimEnd());
        Assert.Equal(["old\n"], host.Seen);
        AssertAlone();
    }

    /// <summary>Drive H keeps the old file by itself, so a program that is stopped has nothing of its own to leave behind.</summary>
    [Fact]
    public void Tools_write_under_the_real_name()
    {
        using WatchedFolder host = new(_folder, "P.EXE", "old");
        ShellSystem system = ShellSystem.Boot(host, (@"C:\T\Q.C", "int main(void) { return 0; }\n"));
        File.WriteAllText(Path.Combine(_folder, "P.ASM"), "_start: MOV A, 1\n MOV B, 7\n INT 33\n");
        File.WriteAllText(Path.Combine(_folder, "P.SYM"), "old symbols");
        File.WriteAllText(Path.Combine(_folder, "Q.ASM"), "old assembly");
        Assert.Contains("6 trytes", system.Run(@"asm h:\p.asm"));
        system.Run(@"cc -S -o h:\q.asm c:\t\q.c");
        Assert.Equal([@"P.EXE", "P.SYM", "Q.ASM"], host.Created.Select(name => name.TrimStart('\\')).Order());
        Assert.Contains("_start", File.ReadAllText(Path.Combine(_folder, "P.SYM")));
        Assert.Contains("main:", File.ReadAllText(Path.Combine(_folder, "Q.ASM")));
        Assert.Equal(2, host.Seen.Count);
        Assert.DoesNotContain(Directory.GetFiles(_folder), name => name.Contains("$$$"));
    }

    [Theory]
    [InlineData("cc h:\\one.c h:\\two.c -o h:\\p.exe\n")]
    [InlineData("cc h:\\two.c -o h:\\p.exe\n")]
    public void Stopping_the_compiler_leaves_no_temporary_file(string command)
    {
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host);
        string body = string.Concat(Enumerable.Range(0, 400).Select(i => $"int f{i}(int a) {{ return a * {i} + 1; }}\n"));
        File.WriteAllText(Path.Combine(_folder, "ONE.C"), "int one(void) { return 1; }\n");
        File.WriteAllText(Path.Combine(_folder, "TWO.C"), body + "int main(void) { return 0; }\n");
        system.Session.Type(command);
        Assert.True(system.Session.RunUntil(_ => File.Exists(Spelled.Below(_folder, "TWO.$$$")), 400_000_000));
        system.Session.Press('C', '\u0003', ctrl: true);
        system.Session.RunFor(20_000_000);
        Assert.EndsWith(@"C:\>", system.Screen.TrimEnd());
        Assert.Contains("^C", system.Screen);
        Assert.Equal(["ONE.C", "TWO.C"], Directory.GetFiles(_folder).Select(Path.GetFileName).Order());
    }
}
