namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>KILL is the last way out, so nothing that a program does may keep it from working.</summary>
public sealed class KillTests
{
    /// <summary>Takes all memory, piece by piece, and with an argument all places for programs as well. Then takes again what comes back.</summary>
    private const string Hog = """
        #include <stdio.h>
        #include <dos.h>
        int main(int argc, char **argv)
        {
            char *again[3];
            again[0] = "HOG";
            again[1] = NULL;
            if (argc > 1) {
                while (dos_spawn("C:\\T\\HOG.EXE", again, SPAWN_BACKGROUND, NULL) > 0) { }
            }
            for (;;) {
                for (int size = 100000; size > 0; size = size * 2 / 3) {
                    while (dos_alloc(size)) { }
                }
                dos_sleep(20);
            }
        }
        """;

    [Theory]
    [InlineData("")]
    [InlineData(" more")]
    public void Kill_works_when_a_program_has_taken_all_memory(string argument)
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\HOG.EXE", Hog));
        system.Run(@"\t\hog" + argument + " &");
        system.Session.RunFor(100_000_000);
        Assert.Contains("memory", system.Run("ps"), StringComparison.OrdinalIgnoreCase);      // no program can start
        // It may end before the shell shows its next prompt, and then the shell tells about it at once.
        Assert.Matches(@"^(\[\d+\] \\t\\hog has ended with code -11)?$", system.Run("kill hog"));
        AwaitTheEnd(system);
        Assert.DoesNotContain("HOG", system.Run("ps"));
        Assert.Matches(@"free +5\d{6}", system.Run("mem"));
    }

    /// <summary>The shell tells about it at the next prompt.</summary>
    private static void AwaitTheEnd(ShellSystem system)
    {
        system.Session.RunFor(5_000_000);
        system.Session.Type("\n");
        system.Expect("has ended with code -11");
        system.Session.RunFor(1_000_000);
    }

    [Fact]
    public void Kill_without_a_name_lists_the_programs_even_then()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\HOG.EXE", Hog));
        system.Run(@"\t\hog &");
        system.Session.RunFor(100_000_000);
        string output = system.Run("kill");
        Assert.Contains("KILL needs the number or the name of a program", output);
        string line = Assert.Single(output.Split('\n'), l => l.Contains("HOG"));
        Assert.DoesNotContain("SYSTEM", output);
        // 2026-12-25: whether HOG is gone before or after the next prompt depends on where its turn stands, so on the place of the kernel in the cache.
        string killed = system.Run("kill " + line.Trim().Split(' ')[0]);
        if (!killed.Contains("has ended with code -11"))
        {
            Assert.Equal("", killed);
            AwaitTheEnd(system);
        }
        Assert.DoesNotContain("HOG", system.Run("kill"));
    }

    [Fact]
    public void Small_commands_go_on_and_the_others_say_what_is_missing()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\HOG.EXE", Hog));
        system.Run(@"\t\hog &");
        system.Session.RunFor(100_000_000);
        Assert.Contains("TernDOS", system.Run("ver"));
        Assert.Contains("memory", system.Run("ver > x.txt"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("memory", system.Run("ver | more"), StringComparison.OrdinalIgnoreCase);
    }
}
