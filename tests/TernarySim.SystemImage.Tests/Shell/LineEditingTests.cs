using System.Text;
using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>Typing a command line: editing against a model, history and Tab completion.</summary>
public sealed class LineEditingTests
{
    private const int Left = 37;
    private const int Up = 38;
    private const int Right = 39;
    private const int Down = 40;
    private const int End = 35;
    private const int Home = 36;
    private const int Delete = 46;
    private const int Backspace = 8;
    private const int Escape = 27;

    private static void Settle(ShellSystem system)
    {
        Assert.True(system.Session.RunUntil(s => s.KeysWaiting == 0));
        system.Session.RunFor(3_000_000);
    }

    /// <summary>What stands on the screen from the last prompt on, as one text.</summary>
    private static string Typed(ShellSystem system)
    {
        string[] rows = system.Screen.Split('\n');
        int first = Array.FindLastIndex(rows, r => r.StartsWith(@"C:\>", StringComparison.Ordinal));
        Assert.True(first >= 0, system.Screen);
        return string.Concat(rows.Skip(first).Select(r => r.PadRight(80))).TrimEnd()[4..];
    }

    /// <summary>A program in the background writes to the screen while a line is being typed.</summary>
    [Fact]
    public void OutputFromTheBackground_IsNotOverwritten_AndTheLineComesBack()
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type("dir \\bin\\c*.exe &\n");
        system.Expect("trytes free");
        Settle(system);
        string before = system.Screen;
        string output = before[before.IndexOf("Directory of", StringComparison.Ordinal)..].TrimEnd();
        system.Session.Type("echo mid");
        Settle(system);
        Assert.Contains(output, system.Screen);
        Assert.Equal("echo mid", Typed(system));
        system.Session.Type("dle\n");
        Settle(system);
        Assert.Contains(output, system.Screen);
        Assert.Contains("\nmiddle\n", system.Screen);
    }

    /// <summary>Random keys at the bottom of the screen, where every new row makes it scroll.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RandomEditing_AgreesWithAModel(int seed)
    {
        Random random = new(seed);
        ShellSystem system = ShellSystem.Boot();
        for (int i = 0; i < 24; i++)
        {
            system.Session.Type("\n");
        }
        Settle(system);
        StringBuilder line = new();
        int at = 0;
        for (int step = 0; step < 130; step++)
        {
            int what = random.Next(20);
            string before = $"step {step}, action {what}, cursor {at}, line '{line}'";
            if (what < 9)
            {
                // Lines grow to a few rows, and often end exactly at the edge of the screen.
                int count = random.Next(4) == 0 ? ((76 + 80 - (line.Length % 80)) % 80) : random.Next(1, 25);
                string text = string.Concat(Enumerable.Range(0, count).Select(_ => "abcdefgh jkl"[random.Next(12)]));
                if (line.Length + count < 300)
                {
                    system.Session.Type(text);
                    line.Insert(at, text);
                    at += count;
                }
            }
            else if (what == 9 && random.Next(3) == 0)
            {
                system.Session.Press(Escape);
                line.Clear();
                at = 0;
            }
            else if (what < 12)
            {
                system.Session.Press(Home);
                at = 0;
            }
            else if (what == 12)
            {
                system.Session.Press(End);
                at = line.Length;
            }
            else
            {
                int times = random.Next(1, 12);
                for (int i = 0; i < times; i++)
                {
                    switch (what)
                    {
                        case 13 or 14:
                            system.Session.Press(Left);
                            at = Math.Max(0, at - 1);
                            break;
                        case 15:
                            system.Session.Press(Right);
                            at = Math.Min(line.Length, at + 1);
                            break;
                        case 16 or 17:
                            system.Session.Press(Backspace);
                            if (at > 0)
                            {
                                line.Remove(--at, 1);
                            }
                            break;
                        default:
                            system.Session.Press(Delete);
                            if (at < line.Length)
                            {
                                line.Remove(at, 1);
                            }
                            break;
                    }
                }
            }
            Settle(system);
            Assert.True(line.ToString().TrimEnd() == Typed(system), $"{before}\nexpected '{line}'\nscreen:\n{system.Screen}");
            int start = Array.FindLastIndex(system.Screen.Split('\n'), r => r.StartsWith(@"C:\>", StringComparison.Ordinal)) * 80;
            Assert.True(start + 4 + at == system.Session.Computer.Video.Cursor, $"{before}\ncursor at {system.Session.Computer.Video.Cursor}");
        }
    }

    [Fact]
    public void ALineOfFullLength_IsKeptWhole_AndNothingBreaksBeyondIt()
    {
        ShellSystem system = ShellSystem.Boot();
        string text = string.Concat(Enumerable.Range(0, 60).Select(i => $"{i,8}"));
        system.Session.Type("echo " + text + "\n");
        Settle(system);
        string screen = string.Concat(system.Screen.Split('\n').Select(r => r.PadRight(80)));
        Assert.Equal(screen.IndexOf(text, StringComparison.Ordinal) + 551, screen.LastIndexOf(text, StringComparison.Ordinal));
        system.Session.Type("echo " + text + text + "\n");
        Settle(system);
        Assert.Equal("fine", system.Run("echo fine"));
    }

    [Fact]
    public void History_GoesBackAndForth_AndAnOldLineCanBeChanged()
    {
        ShellSystem system = ShellSystem.Boot();
        foreach (string word in new[] { "one", "two", "two", "three" })
        {
            system.Session.Type($"echo {word}\n");
        }
        Settle(system);
        string Go(params int[] keys)
        {
            foreach (int key in keys)
            {
                system.Session.Press(key);
            }
            Settle(system);
            return Typed(system);
        }
        Assert.Equal("echo three", Go(Up));
        Assert.Equal("echo one", Go(Up, Up));                       // the same line twice is kept once
        Assert.Equal("echo one", Go(Up, Up));                       // and the first one is the end
        Assert.Equal("echo two", Go(Down));
        Assert.Equal("", Go(Down, Down, Down));
        Assert.Equal("echo three", Go(98));                         // F3
        system.Session.Press(Backspace, ctrl: true);
        system.Session.Type("four");
        Assert.Equal("echo four", Go(Home, End));
        system.Session.Press('C', 'c', ctrl: true);
        Settle(system);
        Assert.Equal("", Typed(system));
        Assert.Equal("echo three", Go(Up));
    }

    [Fact]
    public void Tab_GoesThroughSeveralMatches_ForwardsAndBack()
    {
        ShellSystem system = ShellSystem.Boot(
            (@"C:\T\READ1.TXT", "1"), (@"C:\T\read2.txt", "2"), (@"C:\T\READER\X.TXT", "x"), (@"C:\T\OTHER.C", "o"));
        string Tab(string typed, int times = 1, bool back = false)
        {
            system.Session.Press(Escape);
            system.Session.Type(typed);
            for (int i = 0; i < times; i++)
            {
                system.Session.Press(9, '\t', shift: back);
            }
            Settle(system);
            return Typed(system);
        }
        Assert.Equal(@"type t\READ1.TXT", Tab(@"type t\re"));
        Assert.Equal(@"type t\read2.txt", Tab(@"type t\re", 2));
        Assert.Equal(@"type t\READER", Tab(@"type t\re", 3));
        Assert.Equal(@"type t\READ1.TXT", Tab(@"type t\re", 4));
        Assert.Equal(@"type t\READER", Tab(@"type t\re", 1, back: true));
        Assert.Equal(@"type /t/READ1.TXT", Tab(@"type /t/re"));
        Assert.Equal(@"cd t\READER", Tab(@"cd t\r"));
        Assert.Equal(@"copy t\READ1.TXT+t\OTHER.C", Tab(@"copy t\READ1.TXT+t\o"));
        Assert.Equal(@"sort<t\OTHER.C", Tab(@"sort<t\o"));
        Assert.Equal("CHKDSK", Tab("chk"));
        Assert.Equal("dir | SORT", Tab("dir | so"));
        Assert.Equal(@"type zzz", Tab("type zzz", 2));
    }
}
