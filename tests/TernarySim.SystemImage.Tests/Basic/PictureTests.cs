using TernarySim.Core;

namespace TernarySim.SystemImage.Tests.Basic;

/// <summary>The graphics statements, and the samples in C:\SAMPLES. With BASIC_PICTURES set to a folder the pictures are saved there.</summary>
public sealed class PictureTests
{
    private const int Picture = 1_594_323 + 19_683;
    private const int Black = -9841;
    private const int White = 9841;

    private static int Pixel(BasicSystem system, int x, int y)
    {
        return system.Session.Computer.Memory.ReadTryte(Picture + (y * 243) + x);
    }

    private static BasicSystem Run(string program, params string[] input)
    {
        BasicSystem system = BasicSystem.Boot((@"C:\T\P.BAS", program));
        system.Session.Type("CLS\nBASIC P.BAS\n");
        system.Session.RunFor(60_000_000);
        foreach (string line in input)
        {
            system.Type(line, 20_000_000);
        }
        return system;
    }

    private static void Save(BasicSystem system, string name)
    {
        if (Environment.GetEnvironmentVariable("BASIC_PICTURES") is not string folder)
        {
            return;
        }
        using StreamWriter writer = new(Path.Combine(folder, name + ".ppm"));
        if (system.Session.Computer.Video.Mode == 2)
        {
            writer.Write("P3 648 486 26\n");
            for (int i = 0; i < 648 * 486; i++)
            {
                int colour = system.Session.Computer.Video.Palette[FinePixel(system, i % 648, i / 648) + 13] + 9841;
                writer.Write($"{colour / 729} {colour / 27 % 27} {colour % 27}\n");
            }
            return;
        }
        writer.Write("P3 243 162 26\n");
        for (int i = 0; i < 243 * 162; i++)
        {
            int pixel = system.Session.Computer.Memory.ReadTryte(Picture + i) + 9841;
            writer.Write($"{pixel / 729} {pixel / 27 % 27} {pixel % 27}\n");
        }
    }

    private static int FinePixel(BasicSystem system, int x, int y)
    {
        int tryte = system.Session.Computer.Memory.ReadTryte(1_505_750 + (y * 216) + (x / 3));
        for (int i = 0; i < x % 3; i++)
        {
            tryte = (int)Math.Round(tryte / 27.0);
        }
        return tryte - ((int)Math.Round(tryte / 27.0) * 27);
    }

    /// <summary>Before the first FLIP everything is seen at once, afterwards only what is finished. SCREEN 1 goes back to that.</summary>
    [Fact]
    public void Flip_shows_only_finished_pictures()
    {
        BasicSystem system = BasicSystem.Boot((@"C:\T\P.BAS", """
            SCREEN 1
            FLIP
            FOR i = 1 TO 30
              CLS
              FOR y = 0 TO 150 STEP 10
                LINE (0, y)-(242, y + 9), i, BF
              NEXT
              FLIP
            NEXT
            SCREEN 1
            CIRCLE (100, 80), 20, 77, F
            SLEEP
            SCREEN 2
            FLIP
            SCREEN 0
            PRINT "the end"
            FLIP
            """.ReplaceLineEndings("\n")));
        TernarySim.Machine.Computer computer = system.Session.Computer;
        system.Session.Type("CLS\nBASIC P.BAS\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Start < 0));
        HashSet<int> seen = [];
        while (seen.Count < 29)      // SCREEN 1 clears the last one as soon as it is there
        {
            int start = 1_594_323 + computer.Video.Start;
            int number = computer.Memory.ReadTryte(start);
            for (int y = 0; y < 160; y += 5)
            {
                Assert.Equal(number, computer.Memory.ReadTryte(start + (y * 243) + 242));
            }
            seen.Add(number);
            system.Session.RunFor(20_000);
            Assert.True(computer.Cpu.Cycles < 1_500_000_000, $"only {seen.Count} pictures");
        }
        system.Session.RunFor(20_000_000);
        Assert.Equal(19_683, computer.Video.Start);
        Check(system, (100, 80, 77), (0, 0, Black));
        system.Session.Type("x");
        system.Expect("the end");
        system.Expect("Drawing needs SCREEN 1 or SCREEN 2 first");
    }

    private static void Check(BasicSystem system, params (int X, int Y, int Colour)[] expected)
    {
        Assert.Equal(1, system.Session.Computer.Video.Mode);
        Assert.All(expected, e => Assert.Equal((e.X, e.Y, e.Colour), (e.X, e.Y, Pixel(system, e.X, e.Y))));
    }

    [Fact]
    public void Steps_draw_get_and_put()
    {
        BasicSystem system = Run("""
            SCREEN 1
            LINE (10, 10)-STEP(20, 5), 100, B
            PSET STEP(5, 0), 101
            PSET (100, 50): DRAW "C200 R10 D10 NL5 BU5 S8 R3 S4 M100,80 M+5,-5"
            PSET (50, 100): DRAW "C300 A1 R10 A0 BM60,100 U4 R4 D4 L4 BE2 P301,300"
            DIM a%(200), b(100), c%(3)
            GET (10, 10)-(30, 15), a%
            PUT (150, 10), a%
            LINE (150, 100)-(170, 105), 7, BF
            PUT (150, 100), a%, -9841
            GET (59, 95)-(65, 101), b: PUT (200, 95), b(), PSET
            ON ERROR GOTO small
            GET (0, 0)-(50, 50), c%
            END
            small: PSET (0, 0), ERR
            SLEEP
            """);
        Save(system, "draw");
        Check(system, (10, 10, 100), (30, 15, 100), (20, 12, Black), (35, 15, 101), (105, 50, 200), (110, 60, 200), (105, 60, 200), (104, 60, Black),
            (116, 55, 200), (117, 55, Black), (100, 80, 200), (105, 75, 200), (50, 90, 300), (50, 100, 300), (60, 96, 300), (64, 98, 300), (62, 98, 301),
            (150, 10, 100), (170, 15, 100), (160, 12, Black), (150, 100, 100), (160, 102, 7), (201, 96, 300), (203, 98, 301), (0, 0, 5));
    }

    [Fact]
    public void Views_and_windows()
    {
        BasicSystem system = Run("""
            SCREEN 1
            CALL Dot(3, 3)
            VIEW (20, 20)-(120, 100), 5, 6
            CALL Dot(1, 2)
            LINE (0, 50)-(200, 50), 7
            WINDOW (-1, -1)-(1, 1)
            PSET (0, 0), 8: PSET (1, 1), 9
            LINE (-.5, 0)-STEP(0, .5), 10
            CIRCLE (0, 0), .2, 11
            IF POINT(1, 1) = 9 THEN PSET (-1, -1), 12
            WINDOW
            VIEW SCREEN (130, 0)-(200, 100)
            LINE (0, 30)-(242, 30), 13
            PAINT (135, 80), 14
            VIEW
            PSET (1, 1), 15
            SLEEP
            SUB Dot (x, y)
              PSET (x, y), 4
            END SUB
            """);
        Save(system, "view");
        Check(system, (3, 3, 4), (20, 20, 5), (19, 19, 6), (121, 101, 6), (21, 22, 4), (20, 70, 7), (120, 70, 7), (121, 70, 6), (122, 70, Black),
            (70, 60, 8), (120, 20, 9), (45, 60, 10), (45, 40, 10), (45, 39, 5), (80, 60, 11), (20, 100, 12), (129, 30, Black), (130, 30, 13), (201, 30, Black),
            (200, 100, 14), (201, 100, Black), (1, 1, 15));
    }

    [Fact]
    public void Fine_pictures()
    {
        BasicSystem system = Run("""
            SCREEN 2
            PSET (647, 485): PSET (1, 0), 3
            LINE (100, 100)-(200, 200), 5, B
            PAINT (150, 150), 6, 5
            CIRCLE (400, 300), 50, -4: PAINT (400, 300), 7
            PALETTE 6, RGB(13, 0, 0)
            LOCATE 60, 1: PRINT "Hi";
            DIM a(500)
            GET (95, 95)-(125, 115), a: PUT (301, 11), a, 6
            IF POINT(150, 150) = 6 THEN PSET (0, 1), 2
            SLEEP
            """);
        Assert.Equal(2, system.Session.Computer.Video.Mode);
        (int X, int Y, int Colour)[] expected =
        [
            (647, 485, 13), (1, 0, 3), (100, 150, 5), (101, 101, 6), (199, 199, 6), (201, 150, -13), (450, 300, -4), (400, 340, 7), (0, 1, 2),
            (306, 16, 5), (331, 16, 5), (320, 20, -13), (301, 11, -13),
        ];
        Assert.All(expected, e => Assert.Equal((e.X, e.Y, e.Colour), (e.X, e.Y, FinePixel(system, e.X, e.Y))));
        Assert.Equal(13 * 729, system.Session.Computer.Video.Palette[6 + 13]);
        system.Type(" ");
        Assert.Equal(0, system.Session.Computer.Video.Mode);
        Assert.NotEqual(13 * 729, system.Session.Computer.Video.Palette[6 + 13]);
        Assert.Contains("BASIC P.BAS\nC:\\T>", system.Screen);
    }

    [Fact]
    public void Points_lines_boxes_and_circles()
    {
        BasicSystem system = Run("""
            SCREEN 1
            PSET (0, 0): PSET (242, 161), 5
            LINE (10, 10)-(20, 10), 100
            LINE -(20, 20), 101
            LINE (30, 30)-(40, 40), 200, B
            LINE (60, 40)-(50, 30), 201, BF
            CIRCLE (100, 80), 20, 300
            CIRCLE (150, 80), 10, 301, F
            PAINT (100, 80), 302, 300
            PAINT (35, 35), 202
            COLOR 77: PSET (5, 5)
            IF POINT(5, 5) = 77 AND POINT(-1, 0) = 0 THEN PSET (6, 5), 78
            SLEEP
            """);
        Save(system, "shapes");
        Assert.Equal(1, system.Session.Computer.Video.Mode);
        (int X, int Y, int Colour)[] expected =
        [
            (0, 0, White), (242, 161, 5), (10, 10, 100), (15, 10, 100), (20, 15, 101), (30, 30, 200), (40, 35, 200),
            (35, 35, 202), (31, 31, 202), (39, 39, 202), (41, 41, Black), (50, 30, 201), (60, 40, 201), (55, 35, 201), (120, 80, 300), (100, 60, 300),
            (100, 80, 302), (100, 61, 302), (114, 92, 302), (121, 80, Black), (150, 80, 301), (160, 80, 301), (161, 80, Black),
            (5, 5, 77), (6, 5, 78),
        ];
        Assert.All(expected, e => Assert.Equal((e.X, e.Y, e.Colour), (e.X, e.Y, Pixel(system, e.X, e.Y))));
        system.Type(" ");
        Assert.Equal(0, system.Session.Computer.Video.Mode);
        Assert.Contains("BASIC P.BAS\nC:\\T>", system.Screen);
    }

    [Fact]
    public void Text_and_input_in_a_picture()
    {
        BasicSystem system = Run("""
            SCREEN 1
            FOR i = 1 TO 25: PRINT "line"; i: NEXT
            LOCATE 1, 1: INPUT "Name"; n$
            LOCATE 1, 30: PRINT "Hi "; n$;
            SLEEP
            SCREEN 0
            PRINT "It was "; n$
            """, "Adx\b\n");
        Save(system, "text");
        system.Type(" ").Expect("It was Ad\n");
    }

    /// <summary>A text with a line end in it begins where LOCATE has said.</summary>
    [Fact]
    public void A_text_of_two_lines_in_a_picture()
    {
        BasicSystem system = Run("""
            SCREEN 1
            PRINT "a long line before this"
            LOCATE 5, 10: PRINT "H" + CHR$(10) + "H";
            PRINT "H";
            SLEEP
            """);
        bool Ink(int row, int column) => Enumerable.Range(0, 48).Any(i => Pixel(system, (column * 6) + (i % 6), (row * 8) + (i / 6)) == White);
        Assert.Equal((true, true, true), (Ink(4, 9), Ink(5, 0), Ink(5, 1)));
        Assert.Equal((false, false, false), (Ink(4, 8), Ink(4, 10), Ink(5, 2)));
    }

    [Fact]
    public void A_spiral_is_painted_to_its_end()
    {
        BasicSystem system = Run("""
            SCREEN 1
            FOR i = 0 TO 70 STEP 10
              LINE (i, i)-(240 - i, i): LINE -(240 - i, 160 - i): LINE -(i, 160 - i): LINE -(i, i + 10): LINE -(i + 10, i + 10)
            NEXT
            PAINT (5, 5), 55
            SLEEP
            """);
        Save(system, "spiral");
        int inside = 0;
        for (int i = 0; i < 243 * 162; i++)
        {
            inside += Pixel(system, i % 243, i / 243) == 55 ? 1 : 0;
        }
        Assert.True(inside > 15000, $"{inside} points are painted");
        Assert.Equal(Black, Pixel(system, 242, 161));
    }

    [Fact]
    public void Colours_and_places_on_the_text_screen()
    {
        BasicSystem system = Run("""
            CLS
            COLOR 5, -12: LOCATE 5, 10: PRINT "red";
            COLOR 13: PRINT "white"
            PRINT POS
            """);
        Assert.Equal(new string(' ', 9) + "redwhite", system.Screen.Split('\n')[4]);
        int page = 1_594_323 + system.Session.Computer.Video.Start;
        int Attribute(int row, int col) => system.Session.Computer.Memory.ReadTryte(page + (2 * ((80 * row) + col)) + 1);
        Assert.Equal(5 + (27 * -12), Attribute(4, 9));
        Assert.Equal(13 + (27 * -12), Attribute(4, 12));
        Assert.Equal(Attribute(20, 20), Attribute(6, 0));      // the shell has its colours back
    }

    // --- samples ---

    private static BasicSystem Sample(string name, string typed = "", long cycles = 60_000_000)
    {
        BasicSystem system = BasicSystem.Boot(
            (@"C:\T\S.BAS", File.ReadAllText(Path.Combine(BasicSystem.SampleFolder, name + ".BAS"))),
            (@"C:\README.TXT", "One two, three.\nThree TWO two!\n"));
        system.Session.Type("CLS\nBASIC S.BAS\n" + typed);
        Assert.True(system.Session.RunUntil(s => s.KeysWaiting == 0, 1_000_000_000));
        system.Session.RunFor(cycles);
        return system;
    }

    [Fact]
    public void Sample_guess()
    {
        BasicSystem system = Sample("GUESS");
        int low = 1;
        int high = 100;
        for (int i = 1; i <= 7 && !system.Screen.Contains("Yes!"); i++)
        {
            int middle = (low + high) / 2;
            system.Type($"{middle}\n");
            string answer = system.Screen.TrimEnd().Split('\n')[^2];
            low = answer == "Too small." ? middle + 1 : low;
            high = answer == "Too large." ? middle - 1 : high;
        }
        Assert.Contains("Yes! You needed", system.Screen);
        Assert.EndsWith("C:\\T>", system.Screen.TrimEnd());
    }

    [Fact]
    public void Sample_table()
    {
        string screen = Sample("TABLE").Screen;
        Assert.Contains("\n    7    7  14  21  28  35  42  49  56  63  70\n", screen);
        Assert.Contains("\n   - x - = +   - x 0 = 0   - x + = -\n", screen);
    }

    [Fact]
    public void Sample_garden()
    {
        BasicSystem system = Sample("GARDEN", cycles: 22_000_000);
        Save(system, "garden");
        Assert.Equal(1, system.Session.Computer.Video.Mode);
        Assert.Equal(T3.Wrap9((13 * 729) + (12 * 27) + 2), Pixel(system, 210, 22));
        Assert.Equal(T3.Wrap9((-7 * 729) + (7 * 27) - 9), Pixel(system, 18, 130));
        system.Session.RunFor(100_000_000);
        system.Type("  ").Expect("C:\\T>");
    }

    [Fact]
    public void Sample_roses()
    {
        BasicSystem system = Sample("ROSES", cycles: 150_000_000);
        Save(system, "roses");
        Assert.Equal(2, system.Session.Computer.Video.Mode);
        Assert.Equal(13, FinePixel(system, 5, 5));
        int before = system.Session.Computer.Video.Palette[13];
        system.Session.RunFor(5_000_000);
        Assert.NotEqual(before, system.Session.Computer.Video.Palette[13]);
        system.Type(" ").Expect("C:\\T>");
    }

    [Fact]
    public void Sample_chimes()
    {
        BasicSystem system = Sample("CHIMES", cycles: 120_000_000);
        Save(system, "chimes");
        Assert.Equal(T3.Wrap9((10 * 729) + (5 * 27) - 9), Pixel(system, 121, 122));
        system.Type(" ").Expect("C:\\T>");
    }

    [Fact]
    public void Sample_pantry()
    {
        BasicSystem system = Sample("PANTRY");
        Assert.Contains("  2  Rice              1       4   buy 3", system.Screen);
        system.Type("2\n").Type("4\n");
        Assert.Contains("  2  Rice              4       4\n", system.Screen);
        system.Type("0\n").Expect("The list is kept in PANTRY.DAT.");
        system.Type("CLS\nBASIC S.BAS\n");
        Assert.Contains("  2  Rice              4       4\n", system.Screen);
    }

    [Fact]
    public void Sample_findbug_is_wrong_and_can_be_repaired()
    {
        Assert.Contains("Mean   41\nMiddle 44\n", Sample("FINDBUG").Screen);
        string text = File.ReadAllText(Path.Combine(BasicSystem.SampleFolder, "FINDBUG.BAS")).ReplaceLineEndings("\n").Replace("last - 2\n      IF", "last - 1\n      IF");
        Assert.Contains("Mean   41\nMiddle 40\n", Run(text).Screen);
    }

    [Fact]
    public void Sample_sine()
    {
        BasicSystem system = Sample("SINE", cycles: 100_000_000);
        Save(system, "sine");
        Assert.Equal(T3.Wrap9((13 * 729) + (13 * 27) - 13), Pixel(system, 60, 20));
        Assert.Equal(T3.Wrap9((-13 * 729) + (13 * 27) + 13), Pixel(system, 0, 20));
        system.Type(" ").Expect("C:\\T>");
    }

    [Fact]
    public void Sample_primes()
    {
        string screen = Sample("PRIMES", cycles: 100_000_000).Screen;
        Assert.Contains("    2    3    5    7   11   13", screen);
        Assert.Contains("There are 303 primes up to 2000\n", screen);
    }

    [Fact]
    public void Sample_hanoi()
    {
        string screen = Sample("HANOI", "3\n").Screen;
        Assert.Contains("  1. disk 1 from A to C    2  0  1\n", screen);
        Assert.Contains("  7. disk 1 from A to C    0  0  3\n 7 moves; 2 ^ disks - 1 is 7\n", screen);
    }

    [Fact]
    public void Sample_words()
    {
        string screen = Sample("WORDS", "\n").Screen;
        Assert.Contains("C:\\README.TXT has 2 lines and 6 words.\n", screen);
        Assert.Contains("E    5  ********************", screen);
    }

    [Fact]
    public void Sample_weigh()
    {
        string screen = Sample("WEIGH", "100\n365\n0\n").Screen;
        Assert.Contains(" 100 is 0++-0+ in balanced ternary.\n  left:  the thing + 9  = 109\n  right: 81 + 27 + 1  = 109\n", screen);
        Assert.Contains("only 364 grams", screen);
        Assert.Contains("Good bye.\n", screen);
    }

    [Fact]
    public void Sample_draw()
    {
        BasicSystem system = Sample("DRAW");
        for (int i = 0; i < 10; i++)
        {
            system.Press(39);
        }
        system.Type("c");
        for (int i = 0; i < 10; i++)
        {
            system.Press(40);
        }
        system.Session.Computer.Mouse.Update(10, 10, 50, 100, 1);
        system.Session.RunFor(1_000_000);
        system.Session.Computer.Mouse.Update(20, 12, 90, 120, 1);
        system.Session.RunFor(1_000_000);
        system.Session.Computer.Mouse.Update(20, 12, 90, 120, 0);
        system.Session.RunFor(1_000_000);
        Save(system, "draw");
        Assert.Equal(T3.Wrap9((13 * 729) - (13 * 27) - 13), Pixel(system, 70, 110));
        Assert.Equal(White, Pixel(system, 131, 81));
        Assert.Equal(T3.Wrap9((13 * 729) - (13 * 27) - 13), Pixel(system, 141, 95));
        system.Type("q").Expect("C:\\T>");
    }
}
