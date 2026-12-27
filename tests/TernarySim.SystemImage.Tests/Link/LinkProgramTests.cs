using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Link;

/// <summary>LINK.EXE on one computer, and on two with a cable between them.</summary>
public sealed class LinkProgramTests
{
    private const int Escape = 27;

    private static readonly string Letter = string.Concat(Enumerable.Range(1, 60).Select((int i) => $"{i}. The quick brown fox jumps over the lazy dog, says line {i * i}.\n"));

    [Fact]
    public void Without_a_command_it_shows_the_line_and_the_commands()
    {
        ShellSystem system = ShellSystem.Boot();
        string text = system.Run("link");
        Assert.Contains("In the serial socket: nothing", text);
        Assert.Contains("81 cycles per trit, up to 5144 trytes per second", text);
        Assert.Contains("LINK RECEIVE [folder]", text);
        Assert.StartsWith("LINK [TEST", system.Run("link /?"));
        Assert.Contains("Try HELP LINK", system.Run("link dance"));
    }

    [Theory]
    [InlineData("link test", "Nothing is plugged into the serial socket")]
    [InlineData("link echo", "Nothing is plugged into the serial socket")]
    [InlineData("link chat", "Nothing is plugged into the serial socket")]
    [InlineData("link receive", "Nothing is plugged into the serial socket")]
    [InlineData("link send c:\\readme.txt", "Nothing is plugged into the serial socket")]
    [InlineData("link send c:\\none.txt", "c:\\none.txt")]
    public void It_says_what_is_missing(string command, string answer)
    {
        Assert.Contains(answer, ShellSystem.Boot().Run(command));
    }

    [Theory]
    [InlineData("link test chip", SerialPlug.None)]
    [InlineData("link test", SerialPlug.Loopback)]
    public void The_test_finds_no_errors_on_a_good_line(string command, SerialPlug plug)
    {
        ShellSystem system = ShellSystem.Boot();
        LinkPair.CableOf(system).Plug = plug;
        string text = system.Run(command);
        Assert.Contains("729 came back, 0 wrong, 0 lost\nThe chip counted 0 damaged and 0 lost trytes", text);
        // 2026-12-26: was 49 to 51 hundred. The kernel fetches the trytes now: 4,790 to 4,920, depending on where its code happens to lie in the cache.
        Assert.Matches("(4[6-9]|50|51)[0-9]{2} trytes per second; the wire can carry 5144", text);
    }

    [Fact]
    public void The_test_goes_round_through_another_computer()
    {
        LinkPair pair = new LinkPair(ShellSystem.Boot(), ShellSystem.Boot());
        pair.Left.Session.Type("link test\n");
        pair.Expect(pair.Left, "Nobody answers. Type LINK ECHO");
        pair.Right.Session.Type("link echo\n");
        pair.Expect(pair.Right, "Esc ends");
        pair.Left.Session.Type("cls\nlink test\n");
        pair.Expect(pair.Left, "wire can carry");
        Assert.True(pair.Left.Screen.Contains("729 came back, 0 wrong, 0 lost\n", StringComparison.Ordinal), pair.Left.Screen);
        pair.Right.Session.Press(Escape);
        pair.Expect(pair.Right, "732 trytes went back");
    }

    [Fact]
    public void A_text_and_a_program_arrive_unchanged()
    {
        LinkPair pair = new LinkPair(ShellSystem.Boot((@"C:\T\LETTER.TXT", Letter)), ShellSystem.Boot((@"C:\T\LETTER.TXT", "old")));
        Transfer(pair, @"c:\t\letter.txt", @"c:\t");
        Assert.DoesNotContain("repeated", pair.Left.Screen);
        Transfer(pair, @"c:\bin\calc.exe", @"c:\t");
        AssertSame(pair, @"C:\T\LETTER.TXT", @"C:\T\LETTER.TXT");
        AssertSame(pair, @"C:\BIN\CALC.EXE", @"C:\T\CALC.EXE");
        Assert.Contains("42", pair.Right.Run(@"c:\t\calc 6*7"));
    }

    /// <summary>A text on drive H has more bytes in Windows than trytes here, so its size in the directory is only a guess.</summary>
    [Fact]
    public void A_text_goes_from_shared_folder_to_shared_folder_byte_for_byte()
    {
        string[] folders = [Directory.CreateTempSubdirectory("ternarysim-link-").FullName, Directory.CreateTempSubdirectory("ternarysim-link-").FullName];
        string text = string.Concat(Enumerable.Range(1, 30).Select((int i) => $"{i}. Zwölf Trits, ± and ∓\n"));
        File.WriteAllText(Path.Combine(folders[0], "LETTER.TXT"), text);
        using HostFolder left = new HostFolder(folders[0]);
        using HostFolder right = new HostFolder(folders[1]);
        LinkPair pair = new LinkPair(ShellSystem.Boot(left), ShellSystem.Boot(right));
        Transfer(pair, @"h:\letter.txt", @"h:\");
        // On drive H the name decides whether a file is text, also while it is not complete.
        pair.Left.Run(@"copy c:\bin\calc.exe h:\");
        Transfer(pair, @"h:\calc.exe", @"h:\");
        foreach (string name in (string[])["LETTER.TXT", "CALC.EXE"])
        {
            Assert.Equal(File.ReadAllBytes(Path.Combine(folders[0], name)), File.ReadAllBytes(Path.Combine(folders[1], name)));
        }
    }

    [Fact]
    public void A_bad_line_costs_time_but_no_data()
    {
        Random random = new Random(3);
        int hits = 0;
        LinkPair pair = new LinkPair(ShellSystem.Boot((@"C:\T\LETTER.TXT", Letter)), ShellSystem.Boot())
        {
            Disturb = (int frame) =>
            {
                switch (random.Next(1500))
                {
                    case 0:
                        hits++;
                        return null;
                    case 1:
                        hits++;
                        return frame + (T3.GetTrit(frame, 4) > 0 ? -81 : 81);
                    case 2:
                        // Two wrong trits that the check trit does not notice.
                        hits++;
                        int tryte = T3.Lo(T3.Shr(frame, 1));
                        return SerialCable.Frame(T3.Lo(tryte + 1234));
                    default:
                        return frame;
                }
            },
        };
        Transfer(pair, @"c:\t\letter.txt", @"c:\t", 4_000_000_000);
        Assert.True(hits > 3, $"Only {hits} characters were disturbed.");
        AssertSame(pair, @"C:\T\LETTER.TXT", @"C:\T\LETTER.TXT");
    }

    /// <summary>With another busy program the sender and the receiver only get every second turn.</summary>
    [Fact]
    public void A_transfer_survives_a_busy_neighbour()
    {
        LinkPair pair = new LinkPair(ShellSystem.Boot((@"C:\T\LETTER.TXT", Letter)), ShellSystem.Boot((@"C:\T\SPIN.C", "int main(void) { while (1) { } }\n")));
        pair.Right.Run(@"cc c:\t\spin.c", 4_000_000_000);
        pair.Right.Run(@"c:\t\spin &");
        Transfer(pair, @"c:\t\letter.txt", @"c:\t", 4_000_000_000);
        AssertSame(pair, @"C:\T\LETTER.TXT", @"C:\T\LETTER.TXT");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ctrl_C_ends_both_sides_and_leaves_no_half_file(bool atTheSender)
    {
        LinkPair pair = new LinkPair(ShellSystem.Boot(), ShellSystem.Boot((@"C:\T\EDIT.EXE", "old")));
        pair.Right.Session.Type("link receive c:\\t\n");
        pair.Expect(pair.Right, "Waiting for LINK SEND");
        pair.Left.Session.Type("link send c:\\bin\\edit.exe\n");
        long start = pair.Carried;
        pair.RunUntil(() => pair.Carried > start + 5000);
        (atTheSender ? pair.Left : pair.Right).Session.Press('C', 'c', ctrl: true);
        pair.Expect(atTheSender ? pair.Left : pair.Right, "Stopped.");
        pair.Expect(atTheSender ? pair.Right : pair.Left, "The other side has stopped.");
        TfsVolume volume = pair.Right.CheckedVolume();
        Assert.Equal("old", volume.ReadText(@"C:\T\EDIT.EXE"));
        Assert.DoesNotContain("LINKPART", pair.Right.Run(@"dir c:\t"));
    }

    [Fact]
    public void The_sender_says_so_when_nobody_answers_or_both_send()
    {
        LinkPair pair = new LinkPair(ShellSystem.Boot(), ShellSystem.Boot());
        pair.Left.Session.Type("link send c:\\readme.txt\n");
        pair.Expect(pair.Left, "Nobody answers. Type LINK RECEIVE on the other computer");
        pair.Left.Session.Type("cls\nlink send c:\\readme.txt\n");
        pair.Right.Session.Type("link send c:\\readme.txt\n");
        pair.RunUntil(() => (pair.Left.Screen + pair.Right.Screen).Contains("The other side is sending as well", StringComparison.Ordinal));
    }

    [Fact]
    public void Pulling_the_cable_ends_a_transfer_with_a_reason()
    {
        LinkPair pair = new LinkPair(ShellSystem.Boot(), ShellSystem.Boot());
        pair.Right.Session.Type("link receive c:\\t\n");
        pair.Expect(pair.Right, "Waiting for LINK SEND");
        pair.Left.Session.Type("link send c:\\bin\\edit.exe\n");
        long start = pair.Carried;
        pair.RunUntil(() => pair.Carried > start + 3000);
        LinkPair.CableOf(pair.Left).Plug = SerialPlug.None;
        LinkPair.CableOf(pair.Right).Plug = SerialPlug.None;
        pair.Expect(pair.Left, "The connection is gone.");
        pair.Expect(pair.Right, "The connection is gone.");
    }

    [Fact]
    public void In_a_chat_each_side_sees_both_halves()
    {
        LinkPair pair = new LinkPair(ShellSystem.Boot(), ShellSystem.Boot());
        pair.Left.Session.Type("link chat\n");
        pair.Right.Session.Type("link chat\n");
        pair.RunUntil(() => pair.Left.Screen.Contains("The other side") && pair.Right.Screen.Contains("The other side"));
        pair.Left.Session.Type("Hello, is anybody there?\n");
        pair.Expect(pair.Right, "Hello, is anybody there?");
        pair.Right.Session.Type("Yes! Who is it?\n");
        pair.Expect(pair.Left, "Yes! Who is it?");
        string[] rows = pair.Left.Screen.Split('\n');
        Assert.Equal("Hello, is anybody there?", rows[1]);
        Assert.Equal("Yes! Who is it?", rows[13]);
        pair.Left.Session.Press(Escape);
        pair.Expect(pair.Left, @"C:\>");
    }

    private static void Transfer(LinkPair pair, string file, string folder, long maxCycles = 1_000_000_000)
    {
        pair.Left.Session.Type("cls\n");
        pair.Right.Session.Type($"cls\nlink receive {folder}\n");
        pair.Expect(pair.Right, "Waiting for LINK SEND");
        pair.Left.Session.Type($"link send {file}\n");
        pair.Expect(pair.Left, "trytes per second", maxCycles);
        pair.Expect(pair.Right, "Received", maxCycles);
        pair.RunUntil(() => pair.Right.Screen.TrimEnd().EndsWith(@"C:\>", StringComparison.Ordinal));
    }

    private static void AssertSame(LinkPair pair, string sent, string received)
    {
        short[] original = pair.Left.CheckedVolume().ReadFile(sent);
        Assert.NotEmpty(original);
        Assert.Equal(original, pair.Right.CheckedVolume().ReadFile(received));
    }
}
