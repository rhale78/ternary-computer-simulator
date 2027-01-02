using TernarySim.Machine;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>A long output slides the picture through the free video memory. Nobody may notice: not the screen, not a program that writes to the page itself, not a picture.</summary>
public sealed class ScrollTests
{
    private const string Lines = """
        #include <stdio.h>
        #include <stdlib.h>
        int main(int argc, char **argv) { int n = atoi(argv[1]); for (int i = 1; i <= n; i++) printf("line %d\n", i); return 0; }
        """;

    private const int Home = 75_452;

    private static string[] Rows(ShellSystem system)
    {
        return [.. system.Screen.Split('\n').Select(row => row.TrimEnd())];
    }

    [Theory]
    [InlineData(20)]
    [InlineData(27)]
    [InlineData(60)]
    [InlineData(119)]
    [InlineData(120)]
    [InlineData(1000)]
    public void The_last_lines_are_on_the_screen(int count)
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\L.EXE", Lines));
        system.Run(@"t\l " + count);
        string[] rows = Rows(system);
        int prompt = Array.FindLastIndex(rows, row => row.StartsWith(@"C:\>", StringComparison.Ordinal));
        for (int i = 1; i <= Math.Min(count, 20); i++)
        {
            Assert.Equal($"line {count + 1 - i}", rows[prompt - i - (rows[prompt - 1].Length == 0 ? 1 : 0)]);
        }
        Assert.All(rows.Skip(prompt + 1), row => Assert.Equal("", row));
    }

    [Fact]
    public void A_long_output_moves_the_start_of_the_picture()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\L.EXE", Lines));
        system.Session.Type("t\\l 3000\n");
        HashSet<int> starts = [];
        system.Session.RunUntil(_ =>
        {
            starts.Add(system.Session.Computer.Video.Start);
            return starts.Count > 50;
        }, 100_000_000);
        Assert.True(starts.Count > 50, $"{starts.Count} places");
        Assert.All(starts, start => Assert.InRange(start, 16_403, Home));
    }

    /// <summary>The picture of mode 1 lies where pages slide. The text has to be out of there before the picture is made black.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_picture_leaves_the_text_as_it_was(int mode)
    {
        string picture = "#include <dos.h>\nint main(void) { dos_setmode(" + mode + "); dos_sleep(100); dos_setmode(0); return 0; }\n";
        ShellSystem system = ShellSystem.Boot((@"C:\T\L.EXE", Lines), (@"C:\T\G.EXE", picture));
        system.Session.Type("t\\l 50\n");                       // Run would clear the screen
        Assert.True(system.Session.RunUntil(_ => Rows(system).Any(row => row == "line 50") && Rows(system).Any(row => row == @"C:\>"), 100_000_000));
        Assert.NotEqual(Home, system.Session.Computer.Video.Start);
        string[] before = [.. Rows(system).Where(row => row.StartsWith("line ", StringComparison.Ordinal))];
        system.Session.Type("t\\g\n");
        Assert.True(system.Session.RunUntil(_ => system.Session.Computer.Video.Mode == mode, 100_000_000));
        Assert.True(system.Session.RunUntil(_ => system.Session.Computer.Video.Mode == 0 && Rows(system).Count(row => row == @"C:\>") == 1, 100_000_000), system.Screen);
        string[] after = [.. Rows(system).Where(row => row.StartsWith("line ", StringComparison.Ordinal))];
        Assert.Equal(before[^after.Length..], after);
        Assert.InRange(after.Length, 15, 25);
    }

    /// <summary>A job in the background prints on the screen of a program that writes to its page by itself.</summary>
    [Fact]
    public void A_job_in_the_background_does_not_take_the_page_away()
    {
        const string Writer = """
            #include <stdio.h>
            #include <dos.h>
            int main(void)
            {
                struct coninfo info;
                dos_coninfo(&info);
                for (int i = 0; i < 400; i++) { ((int *)info.page)[info.cols - 1] = '@' + 19683 * info.attr; dos_sleep(10); }
                return 0;
            }
            """;
        ShellSystem system = ShellSystem.Boot((@"C:\T\L.EXE", Lines), (@"C:\T\W.EXE", Writer));
        system.Session.Type("t\\l 2000 &\nt\\w\n");
        system.Session.RunUntil(_ => system.Screen.Contains('@'), 100_000_000);
        system.Session.RunFor(3_000_000);
        Assert.Contains("line ", system.Screen);
        Assert.Equal(Home, system.Session.Computer.Video.Start);
        system.Session.RunUntil(_ => system.Session.Computer.Video.Start < Home, 100_000_000);
        Assert.True(system.Session.Computer.Video.Start < Home || !system.Screen.Contains('@'));
    }

    /// <summary>It asks for the page once, lets another program print a lot, and then writes to where the page was.</summary>
    [Fact]
    public void A_program_that_knows_the_page_still_meets_the_screen()
    {
        const string Parent = """
            #include <stdio.h>
            #include <stdlib.h>
            #include <dos.h>
            int main(void)
            {
                struct coninfo info;
                dos_coninfo(&info);
                system("t\\l 400");
                ((int *)info.page)[3 * info.cols + 5] = '@' + 19683 * info.attr;
                for (int i = 0; i < 40; i++) printf("own %d\n", i);
                ((int *)info.page)[4 * info.cols + 6] = '#' + 19683 * info.attr;
                return 0;
            }
            """;
        ShellSystem system = ShellSystem.Boot((@"C:\T\L.EXE", Lines), (@"C:\T\P.EXE", Parent));
        system.Session.Type("t\\p\n");
        system.Session.RunUntil(_ => system.Screen.Contains("own 39", StringComparison.Ordinal) && Rows(system)[^3].StartsWith(@"C:\>", StringComparison.Ordinal) || system.Screen.Contains('#'), 400_000_000);
        Assert.Contains('#', system.Screen);
    }

    /// <summary>A program on the second screen shows a fine picture and uses the memory behind it, while the first one scrolls.</summary>
    [Fact]
    public void A_picture_on_another_screen_keeps_its_memory()
    {
        const string Picture = """
            #include <stdio.h>
            #include <dos.h>
            #include <graph.h>
            int main(void)
            {
                char *spare = (char *)GR_SPARE;
                int wrong = 0;
                gr_openfine();
                for (int i = 0; i < 59049; i++) spare[i] = i % 9000;
                dos_sleep(3000);
                for (int i = 0; i < 59049; i++) wrong += spare[i] != i % 9000;
                gr_close();
                printf("%d wrong", wrong);
                return 0;
            }
            """;
        ShellSystem system = ShellSystem.Boot((@"C:\T\L.EXE", Lines), (@"C:\T\F.EXE", Picture));
        system.Session.Type("t\\l 3000\n");
        system.Session.RunUntil(_ => system.Session.Computer.Video.Start < Home, 100_000_000);
        system.Session.Press(98, alt: true);
        system.Session.RunFor(500_000);
        system.Session.Type("t\\f\n");
        system.Expect("wrong", 400_000_000);
        Assert.Contains("0 wrong", system.Screen);
    }

    /// <summary>To another screen and back in the middle of an output.</summary>
    [Fact]
    public void Switching_the_screen_meanwhile_shows_the_right_one()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\L.EXE", Lines));
        system.Session.Type("t\\l 2000\n");
        system.Session.RunUntil(_ => system.Session.Computer.Video.Start < Home, 100_000_000);
        system.Session.Press(98, alt: true);
        system.Session.RunFor(3_000_000);
        Assert.Equal(Home + (2 * 4374), system.Session.Computer.Video.Start);
        system.Session.Press(96, alt: true);
        system.Session.RunFor(500_000);
        string[] rows = [.. Rows(system).Where(row => row.StartsWith("line ", StringComparison.Ordinal)).SkipLast(1)];          // the last one may be half written
        Assert.True(rows.Length >= 20, system.Screen);
        int first = int.Parse(rows[0][5..]);
        Assert.Equal(Enumerable.Range(first, rows.Length).Select(i => $"line {i}"), rows);
    }
}
