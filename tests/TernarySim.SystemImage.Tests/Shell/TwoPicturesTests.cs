using TernarySim.Core;
using TernarySim.Machine;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>gr_double() and gr_show() of graph.h.</summary>
public sealed class TwoPicturesTests(ITestOutputHelper log)
{
    private const int First = 19_683;
    private const int Second = -88_573;

    // The colours of KOI.C
    private const int White = (13 * 729) + (12 * 27) + 10;
    private const int Red = (13 * 729) - (3 * 27) - 11;
    private const int Gold = (13 * 729) + (7 * 27) - 9;
    private const int Ink = (-11 * 729) - (11 * 27) - 10;

    /// <summary>Draws with all functions, in one picture or in two, and shows the result until a key comes. Then a small one follows.</summary>
    private const string Drawing = """
        #include <graph.h>
        #include <conio.h>
        #include <dos.h>
        #include <stdio.h>
        #include <stdlib.h>
        char kept[3000];
        void draw(void) {
            gr_clear(GR_BLUE);
            gr_fill(10, 10, 60, 40, GR_RED);
            gr_line(0, 0, 242, 161, GR_WHITE);
            gr_hline(5, 100, 200, GR_CYAN);
            gr_vline(100, 5, 150, GR_CYAN);
            gr_box(90, 20, 50, 60, GR_YELLOW);
            gr_circle(180, 80, 40, GR_GREEN);
            gr_disc(60, 110, 30, GR_ORANGE);
            gr_text(10, 60, "Two pictures", GR_WHITE);
            gr_print(120, 140, "print", GR_WHITE, GR_GREY, NULL);
            gr_pixel(200, 10, gr_get(20, 20) + 1);
            gr_copy(0, 0, 80, 60, 150, 90);
            gr_save(40, 40, 50, 50, kept);
            gr_draw(190, 0, 50, 50, kept);
            *gr_address(242, 0) = GR_PINK;
        }
        int main(int argc, char **argv) {
            gr_show();
            if (gr_open() < 0) return 1;
            int two = atoi(argv[1]) ? gr_double(1) : 0;
            draw();
            gr_show();
            getch();
            gr_double(0);
            gr_show();
            getch();
            gr_double(1);
            gr_open();
            gr_disc(100, 100, 20, GR_RED);
            getch();
            int fine = gr_openfine() < 0 ? 9 : gr_double(1);
            gr_disc(100, 100, 20, 5);
            gr_show();
            getch();
            gr_close();
            printf("two %d, fine %d\n", two, fine);
            return 0;
        }
        """;

    private static short[] Picture(ShellSystem system, int start)
    {
        short[] picture = new short[243 * 162];
        system.Session.Computer.Memory.ReadBlock(MemorySystem.VramCentre + start, picture);
        return picture;
    }

    private static void Next(ShellSystem system)
    {
        system.Session.Type("x");
        system.Session.RunFor(6_000_000);
    }

    [Fact]
    public void Everything_is_drawn_unseen_and_looks_the_same()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\DRAWS.EXE", Drawing));
        VideoDevice video = system.Session.Computer.Video;
        system.Session.Type("\\t\\draws 0\n");
        Assert.True(system.Session.RunUntil(_ => video.Mode == 1));
        system.Session.RunFor(6_000_000);
        Assert.Equal(First, video.Start);
        short[] expected = Picture(system, First);
        Assert.True(expected.Distinct().Count() > 8);
        for (int i = 0; i < 4; i++)
        {
            Next(system);
        }
        system.Expect("two 0, fine 0");

        system.Session.Type("\\t\\draws 1\n");
        Assert.True(system.Session.RunUntil(_ => video.Mode == 1));
        while (video.Start == First)
        {
            Assert.All(Picture(system, First), pixel => Assert.Equal(-9841, pixel));
            system.Session.RunFor(3_000);
        }
        Assert.Equal(Second, video.Start);
        Assert.Equal(expected, Picture(system, Second));
        Next(system);
        Assert.Equal(First, video.Start);
        Assert.Equal(expected, Picture(system, First));
        // gr_open() ends it: one picture again, and what is drawn is seen at once.
        Next(system);
        Assert.Equal(First, video.Start);
        Assert.Equal(9477 - 351 - 13, (int)Picture(system, First)[(100 * 243) + 100]);
        Next(system);
        Assert.Equal(2, video.Mode);
        Next(system);
        system.Expect("two 1, fine 0");
    }

    /// <summary>The sample shows what it is about: with two pictures the fish are always there, with one often not.</summary>
    [Fact]
    public void The_koi_swim_without_flickering_with_two_pictures()
    {
        ShellSystem system = ShellSystem.BootInMachineTime((@"C:\T\KOI.EXE", File.ReadAllText(Path.Combine(LibraryHost.OsFolder, "samples", "KOI.C"))));
        VideoDevice video = system.Session.Computer.Video;
        system.Session.Type("\\t\\koi\n");
        Assert.True(system.Session.RunUntil(_ => video.Start == Second));
        (int whole, int changes) = LookAtFish(system);
        log.WriteLine($"two pictures: {whole} of 300 looks saw all fish, {changes / 3.0:0.0} pictures a second");
        Save(system, "koi");
        Assert.Equal(300, whole);
        Assert.InRange(changes, 40, 180);
        system.Session.Type(" ");
        system.Session.RunFor(3_000_000);
        Assert.Equal(First, video.Start);
        (int seen, changes) = LookAtFish(system);
        log.WriteLine($"one picture: {seen} of 300 looks saw all fish");
        Save(system, "koi1");
        Assert.InRange(seen, 0, 240);
        Assert.Equal(0, changes);
        system.Session.Press(27, (char)27);
        system.Expect(@"C:\>");
    }

    /// <summary>Nobody should do that, but it must end, and only ever show one of the two places.</summary>
    [Fact]
    public void Threads_that_all_turn_the_pictures_do_no_harm()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\MANY.EXE", """
            #include <thread.h>
            #include <dos.h>
            #include <graph.h>
            #include <stdio.h>
            int strange;
            int turn(void *how) {
                for (int i = 0; i < 90; i++) {
                    int place = dos_flip((int)how == 2 ? i % 2 : i % 7 != (int)how);
                    if (place != 1594323 + 19683 && place != 1594323 - 88573 && place != E_INVALID) strange++;
                    if (i % 30 == 29) dos_setmode(1);
                }
                return 0;
            }
            int main(void) {
                int t[4];
                gr_open();
                for (int i = 0; i < 4; i++) t[i] = thread_start(turn, (void *)i);
                for (int i = 0; i < 4; i++) thread_join(t[i]);
                gr_close();
                printf("strange %d\n", strange);
                return 0;
            }
            """.ReplaceLineEndings("\n")));
        VideoDevice video = system.Session.Computer.Video;
        system.Session.Type("\\t\\many\n");
        Assert.True(system.Session.RunUntil(_ => video.Start == Second));
        for (int i = 0; i < 20_000 && video.Mode == 1; i++)
        {
            Assert.Contains(video.Start, new[] { First, Second });
            system.Session.RunFor(20_000);
        }
        system.Expect("strange 0");
        Assert.Contains("still here", system.Run("echo still here"), StringComparison.Ordinal);
    }

    [Fact]
    public void Cc_on_the_machine_compiles_the_sample()
    {
        ShellSystem system = ShellSystem.Boot();
        string text = system.Run(@"cc c:\samples\koi.c -o c:\t\koi.exe", 2_000_000_000);
        log.WriteLine(text);
        log.WriteLine(system.Run(@"dir c:\t"));
        system.Session.Type("c:\\t\\koi\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Start == Second), text);
        system.Session.Press(27, (char)27);
        system.Expect(@"C:\>");
    }

    /// <summary>300 looks in three seconds: how often were the fish there, all of them? They are known by their colours.</summary>
    private static (int Whole, int Changes) LookAtFish(ShellSystem system)
    {
        VideoDevice video = system.Session.Computer.Video;
        List<int> fish = [];
        int changes = 0;
        int start = video.Start;
        for (int i = 0; i < 300; i++)
        {
            for (int part = 0; part < 5; part++)
            {
                system.Session.RunFor(10_000);
                changes += video.Start == start ? 0 : 1;
                start = video.Start;
            }
            short[] picture = Picture(system, start);
            fish.Add(picture.Skip(243 * 11).Count(pixel => pixel is White or Red or Gold or Ink));
        }
        // They cover each other now and then, but never by half.
        return (fish.Count(pixels => pixels > fish.Max() / 2), changes);
    }

    /// <summary>With TWO_PICTURES set to a folder the picture on the screen is saved there.</summary>
    private static void Save(ShellSystem system, string name)
    {
        if (Environment.GetEnvironmentVariable("TWO_PICTURES") is string folder)
        {
            IEnumerable<string> pixels = Picture(system, system.Session.Computer.Video.Start).Select(p => p + 9841).Select(p => $"{p / 729} {p / 27 % 27} {p % 27}");
            File.WriteAllText(Path.Combine(folder, name + ".ppm"), "P3 243 162 26\n" + string.Join('\n', pixels));
        }
    }

    /// <summary>They would draw into the hidden picture of the other program, and nobody would see why nothing happens.</summary>
    [Fact]
    public void Samples_say_so_when_another_program_has_the_picture()
    {
        string[] names = ["LIFE", "MANDEL", "PAINT", "PASCAL", "SORTS", "FINE", "KOI"];
        string folder = Path.Combine(LibraryHost.OsFolder, "samples");
        ShellSystem system = ShellSystem.Boot([.. names.Select(name => ($@"C:\T\{name}.EXE", File.ReadAllText(Path.Combine(folder, name + ".C"))))]);
        VideoDevice video = system.Session.Computer.Video;
        system.Session.Type("\\t\\koi\n");
        Assert.True(system.Session.RunUntil(_ => video.Start == Second));
        system.Session.Press(97, alt: true);
        system.Session.RunFor(10_000_000);
        List<string> silent = [];
        foreach (string name in names)
        {
            system.Session.Type($"cls\n\\t\\{name}\n");
            system.Session.RunFor(20_000_000);
            if (!system.Session.Screen.Contains("Another program has the graphics", StringComparison.Ordinal))
            {
                silent.Add(name);
                system.Session.Press(27, (char)27);
                system.Session.RunFor(5_000_000);
            }
        }
        Assert.Empty(silent);
    }

    [Fact]
    public void A_program_that_gets_no_second_picture_draws_in_the_first_one()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\DRAWS.EXE", Drawing));
        VideoDevice video = system.Session.Computer.Video;
        system.Session.Press(97, alt: true);
        system.Session.RunFor(10_000_000);
        system.Session.Type("\\t\\draws 0\n");
        Assert.True(system.Session.RunUntil(_ => video.Mode == 1));
        system.Session.RunFor(6_000_000);
        short[] expected = Picture(system, First);
        system.Session.Press(96, alt: true);
        system.Session.RunFor(1_000_000);
        system.Session.Type("\\t\\draws 1\n");
        Assert.True(system.Session.RunUntil(_ => video.Mode == 1));
        system.Session.RunFor(6_000_000);
        Assert.Equal(First, video.Start);
        Assert.Equal(expected, Picture(system, First));
        for (int i = 0; i < 4; i++)
        {
            Next(system);
        }
        system.Expect("two 0, fine 0");
    }
}
