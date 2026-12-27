using System.Globalization;
using System.Text;
using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Shell;

public sealed class SheetTests
{
    private const int Home = 36, End = 35, Up = 38, Down = 40, Left = 37, Right = 39, Esc = 27, Enter = 13, Delete = 46;
    private const int F1 = 96, F2 = 97, F5 = 100, F7 = 102, F8 = 103;

    /// <summary>Lets SHEET make a .CSV of the cells and returns its lines.</summary>
    private static string[] Calculate(string cells)
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.SHT", "TERNSHEET 1\n" + cells));
        string text = system.Run(@"sheet \t\a.sht \t\a.csv", 4_000_000_000);
        TfsVolume volume = system.CheckedVolume();
        Assert.True(volume.Exists(@"C:\T\A.CSV"), text);
        return volume.ReadText(@"C:\T\A.CSV").TrimEnd('\n').Split('\n');
    }

    /// <summary>Column A holds the formulas, one in each row; the results come back in the same order.</summary>
    private static void Check(string others, params (string Formula, string Result)[] all)
    {
        StringBuilder cells = new();
        for (int i = 0; i < all.Length; i++)
        {
            cells.Append(CultureInfo.InvariantCulture, $"A{i + 1} ={all[i].Formula}\n");
        }
        string[] lines = Calculate(cells + others);
        string[] results = [.. all.Select((_, i) => i < lines.Length ? lines[i].Split(',')[0] : "")];
        Assert.Equal(string.Join("\n", all.Select(a => $"{a.Formula} -> {a.Result}")), string.Join("\n", all.Select((a, i) => $"{a.Formula} -> {results[i]}")));
    }

    [Fact]
    public void Formulas_follow_the_rules_of_arithmetic()
    {
        Check("B1 7\nB2 -2.5\nB3 hello\nB5 007\nB6 =1/0\nB7 '12\nC1 1\nC2 2\nC3 word\nC4 4\n",
            ("1+2*3", "7"), ("(1+2)*3", "9"), ("10-4-3", "3"), ("100/10/2", "5"), ("-3*-2", "6"), ("--4", "4"), ("2*-B2", "5"),
            ("0.1+0.2", "0.3"), ("0.1+0.2=0.3", "1"), ("1/3", "0.333333"), ("2/3", "0.666667"), ("-2/3", "-0.666667"), ("1/3*3", "0.999999"),
            (".5", "0.5"), ("1.0000005", "1.000001"), ("0.0000004", "0"), ("1/0", "#DIV"), ("B4+1", "1"), ("B5+1", "8"),
            ("B3+1", "#TEXT"), ("B7+1", "#TEXT"), ("B6+1", "#DIV"), ("B3", "hello"), ("\"a, b\"", "\"a"),
            ("75047317648", "75047317648"), ("75047317648+1", "#BIG"), ("300000*300000", "#BIG"), ("99999999999", "#BIG"), ("70000000000/0.5", "#BIG"),
            ("123456.789*1000", "123456789"), ("250000*250000", "62500000000"), ("1000000/7", "142857.142857"), ("5/0.000001", "5000000"),
            ("3<4", "1"), ("4<=3", "0"), ("3<>3", "0"), ("B3=\"HELLO\"", "1"), ("\"a\"<\"b\"", "1"), ("B4=0", "1"), ("B4=\"\"", "1"), ("9<B3", "1"),
            ("SUM(B1:B2)", "4.5"), ("SUM(C1:C4,10)", "17"), ("AVG(C1:C4)", "2.333333"), ("MIN(B1:C2)", "-2.5"), ("MAX(C4:B1)", "7"), ("COUNT(B1:C5)", "6"),
            ("sum(c1:c4)", "7"), ("MIN(D1:D9)", "0"), ("AVG(D1:D9)", "#DIV"), ("SUM(B1:B6)", "#DIV"), ("SUM(C1:C2)*SUM(C1:C2)", "9"),
            ("IF(B1>5,\"much\",\"little\")", "much"), ("IF(C1=0,0,B1/C1)", "7"), ("IF(D1=0,0,B1/D1)", "0"), ("IF(0,1)", ""), ("IF(B3,1,2)", "#TEXT"),
            ("1+", "#WRONG"), ("(1+2", "#WRONG"), ("FOO(1)", "#WRONG"), ("1 2", "#WRONG"), ("B1:B2", "#WRONG"), ("DA1", "#WRONG"), ("A2188", "#WRONG"), ("\"open", "#WRONG"), ("1..2", "#WRONG"));
    }

    /// <summary>Such numbers fit nowhere. One of 21 digits once wrote one tryte behind its buffer.</summary>
    [Fact]
    public void Numbers_with_too_many_digits_are_no_numbers()
    {
        string[] numbers = [.. Enumerable.Range(18, 7).SelectMany(n => new[] { new string('9', n), "-" + new string('9', n), new string('9', n) + ".5" })];
        ShellSystem system = ShellSystem.Boot((@"C:\T\N.CSV", string.Join('\n', numbers) + "\n"));
        system.Run(@"sheet \t\n.csv \t\n.sht", 4_000_000_000);
        string output = system.Run(@"sheet \t\n.sht \t\m.csv", 4_000_000_000);
        TfsVolume volume = system.CheckedVolume();
        Assert.True(volume.Exists(@"C:\T\M.CSV"), output);
        Assert.Equal(numbers, volume.ReadText(@"C:\T\M.CSV").TrimEnd('\n').Split('\n'));
    }

    [Fact]
    public void The_order_does_not_matter_and_circles_are_found()
    {
        string[] lines = Calculate("A1 =B1+C1\nB1 =C1*2\nC1 =A2\nA2 5\nA3 =A4\nA4 =A5+1\nA5 =A3\nA6 =A3+1\nA7 =A7\nA8 =SUM(A7:A9)\nA9 =2\nA10 =SUM(A10:A11)\n");
        Assert.Equal("15,10,5", lines[0]);
        Assert.All((int[])[2, 3, 4, 5, 6, 7, 9], i => Assert.Equal("#CIRC", lines[i]));
        Assert.Equal("2", lines[8]);
    }

    [Fact]
    public void A_chain_through_the_whole_table_does_not_need_the_stack()
    {
        StringBuilder cells = new();
        for (int i = 1; i < 2187; i++)
        {
            cells.Append(CultureInfo.InvariantCulture, $"A{i} =A{i + 1}+1\n");
        }
        string[] lines = Calculate(cells + "A2187 1\nCC2187 end\n");
        Assert.Equal("2187", lines[0]);
        Assert.Equal(2187, lines.Length);
        Assert.EndsWith(",end", lines[^1]);
    }

    [Fact]
    public void Csv_files_come_in_and_go_out()
    {
        ShellSystem system = ShellSystem.Boot(
            (@"C:\T\A.CSV", "name,\"a \"\"b\"\", c\",007\r\n\r\n=1+1,-3.50,\" x\"\r\nlast"),
            (@"C:\T\S.CSV", "a;1,5;c\nd;e;f\n"),
            (@"C:\T\WIDE.CSV", new string(',', 90) + "x\n"));
        system.Run(@"cd \t");
        system.Run("sheet a.csv a.sht");
        system.Run("sheet a.sht b.csv");
        system.Run("sheet s.csv s.sht");
        Assert.Contains("line 1", system.Run("sheet wide.csv w.sht"));
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal("TERNSHEET 1\nA1 name\nB1 a \"b\", c\nC1 007\nA3 '=1+1\nB3 -3.50\nC3  x\nA4 last\n", volume.ReadText(@"C:\T\A.SHT"));
        Assert.Equal("name,\"a \"\"b\"\", c\",007\n\n=1+1,-3.50,\" x\"\nlast\n", volume.ReadText(@"C:\T\B.CSV"));
        Assert.Equal("TERNSHEET 1\nA1 a\nB1 1,5\nC1 c\nA2 d\nB2 e\nC2 f\n", volume.ReadText(@"C:\T\S.SHT"));
        Assert.False(volume.Exists(@"C:\T\W.SHT"));
    }

    [Fact]
    public void Wrong_files_and_wrong_commands()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.SHT", "TERNSHEET 1\nA1 1\nnonsense\n"), (@"C:\T\B.SHT", "a letter\n"), (@"C:\T\C.SHT", "TERNSHEET 1\nWIDTH B 99\n"), (@"C:\T\OLD.CSV", "old"));
        system.Run(@"cd \t");
        Assert.Contains("line 3", system.Run("sheet a.sht old.csv"));
        Assert.Contains("line 1", system.Run("sheet b.sht old.csv"));
        Assert.Contains("line 2", system.Run("sheet c.sht old.csv"));
        Assert.Contains("File not found", system.Run("sheet none.sht old.csv"));
        Assert.Contains("HELP SHEET", system.Run("sheet a b c"));
        Assert.Contains("does not know", system.Run("sheet /x"));
        Assert.Contains("needs a screen", system.Run("sheet | more"));
        Assert.Equal("old", system.CheckedVolume().ReadText(@"C:\T\OLD.CSV"));
    }

    // ---- on the screen ----

    private static ShellSystem Open(string command, params (string, string)[] files)
    {
        ShellSystem system = ShellSystem.Boot(files);
        system.Session.Type(command + "\n");
        system.Expect("^Q Quit");
        return system;
    }

    private static string Line(ShellSystem system, int number) => system.Screen.Split('\n')[number].TrimEnd();

    private static void Settle(ShellSystem system) => system.Session.RunFor(30_000_000);

    private static void Control(ShellSystem system, char key)
    {
        system.Session.Press(key, (char)(key - 64), ctrl: true);
        Settle(system);
    }

    private static void Keys(ShellSystem system, params int[] keys)
    {
        foreach (int key in keys)
        {
            system.Session.Press(key);
        }
        Settle(system);
    }

    private static void GoTo(ShellSystem system, string cell)
    {
        Keys(system, F5);
        system.Session.Type(cell + "\n");
        Settle(system);
        Assert.StartsWith(" " + cell.ToUpperInvariant() + " ", Line(system, 1) + " ");
    }

    [Fact]
    public void Typing_copying_and_rows()
    {
        ShellSystem system = Open(@"sheet \new");
        system.Session.Type("10\n20\n30\n=SUM(A1:A3)\n");
        GoTo(system, "b1");
        system.Session.Type("=A1*$A$2\n");
        GoTo(system, "b1");
        Control(system, 'C');
        GoTo(system, "b2");
        Control(system, 'V');
        GoTo(system, "b3");
        Assert.DoesNotContain("600", system.Screen);
        Control(system, 'V');
        Assert.Contains("=A3*$A$2", Line(system, 1));
        Assert.Equal(["1", "10", "200"], Line(system, 3).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(["2", "20", "400"], Line(system, 4).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(["3", "30", "600"], Line(system, 5).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        // A row in the middle: the sum gets longer, $A$2 moves along.
        GoTo(system, "a2");
        Keys(system, F7);
        system.Session.Type("5\n");
        GoTo(system, "a5");
        Assert.Contains("=SUM(A1:A4)", Line(system, 1));
        Assert.EndsWith(" 65", Line(system, 7));
        GoTo(system, "b4");
        Assert.Contains("=A4*$A$3", Line(system, 1));
        // And away again. The row that everybody multiplies with goes, too.
        GoTo(system, "a2");
        Keys(system, F8);
        Keys(system, F8);
        GoTo(system, "b1");
        Assert.Contains("=A1*#REF", Line(system, 1));
        Assert.Contains("#REF", Line(system, 3));
        GoTo(system, "a3");
        Assert.Contains("=SUM(A1:A2)", Line(system, 1));
        Control(system, 'Z');
        GoTo(system, "b1");
        Assert.Contains("=A1*$A$2", Line(system, 1));
        Control(system, 'S');
        system.Expect("Saved");
        Control(system, 'Q');
        system.Expect(@"C:\>");
        Assert.Equal("TERNSHEET 1\nA1 10\nB1 =A1*$A$2\nA2 20\nB2 =A2*$A$2\nA3 30\nB3 =A3*$A$2\nA4 =SUM(A1:A3)\n", system.CheckedVolume().ReadText(@"C:\NEW.SHT"));
    }

    [Fact]
    public void Wrong_formulas_stay_in_the_line_and_nothing_is_lost_on_leaving()
    {
        ShellSystem system = Open(@"sheet \t\a", (@"C:\T\A.SHT", "TERNSHEET 1\nA1 12345678.123456\nB1 a long text that runs on\nA2 =A2\n"));
        Assert.StartsWith("   1  12345678 a long", Line(system, 3));
        Assert.Contains("a long text that runs on", Line(system, 3));
        Assert.Contains("A2 needs its own result", system.Screen);
        system.Session.Type("=1+*2\n");
        system.Expect("cannot be read from here on: *2");
        Keys(system, Esc);
        Assert.Contains("12345678.123456", Line(system, 1));
        // Changed, and a file that is there: asks, saves, leaves.
        GoTo(system, "a2");
        system.Session.Type("7\n");
        Settle(system);
        Assert.Contains("(changed)", Line(system, 0));
        Control(system, 'Q');
        system.Expect("Save it?");
        Keys(system, Esc);
        Assert.Contains("(changed)", Line(system, 0));
        Control(system, 'Q');
        system.Session.Type("y");
        system.Expect(@"C:\>");
        Assert.Contains("A2 7\n", system.CheckedVolume().ReadText(@"C:\T\A.SHT"));
    }

    [Fact]
    public void Blocks_widths_help_and_a_file_that_is_no_table()
    {
        ShellSystem system = Open(@"sheet \t\a", (@"C:\T\A.SHT", "TERNSHEET 1\nA1 1\nA2 2\nA3 3\nB2 =A2*2\n"), (@"C:\T\B.SHT", "a letter\n"));
        system.Session.Press(Down, shift: true);
        system.Session.Press(Right, shift: true);
        Settle(system);
        Assert.Contains("A1:B2   sum 7", system.Screen);
        Control(system, 'C');
        GoTo(system, "c3");
        Control(system, 'V');
        GoTo(system, "d4");
        Assert.Contains("=C4*2", Line(system, 1));
        Assert.EndsWith(" 4", Line(system, 6));
        Keys(system, Delete);
        Assert.DoesNotContain("=C4", Line(system, 1));
        for (int i = 0; i < 8; i++)
        {
            system.Session.Press(Left, ctrl: true);
        }
        Settle(system);
        GoTo(system, "d9");
        system.Session.Type("12345\n");
        Settle(system);
        Assert.EndsWith("#", Line(system, 11));
        Keys(system, F1);
        system.Expect("SHEET from to");
        Keys(system, Esc);
        Control(system, 'S');
        Assert.Contains("WIDTH D 2\n", system.CheckedVolume().ReadText(@"C:\T\A.SHT"));
        Control(system, 'O');
        system.Session.Type("\\t\\b.sht\n");
        system.Expect("line 1 is no part of a table");
        Assert.Contains("no name yet", Line(system, 0));
        Control(system, 'Q');
        system.Expect(@"C:\>");
        Assert.Equal("a letter\n", system.CheckedVolume().ReadText(@"C:\T\B.SHT"));
    }
}
