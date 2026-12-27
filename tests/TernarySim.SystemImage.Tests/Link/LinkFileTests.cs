using TernarySim.Machine;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Link;

/// <summary>Files of awkward sizes, contents and names, and transfers that somebody interrupts.</summary>
public sealed class LinkFileTests
{
    private const string Target = @"C:\T\DATA.TXT";

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(242)]
    [InlineData(243)]
    [InlineData(244)]
    [InlineData(486)]
    [InlineData(20_000)]
    public void A_file_of_any_size_arrives(int size)
    {
        LinkPair pair = new LinkPair(ShellSystem.Boot((Target, Awkward(size))), ShellSystem.Boot());
        Send(pair, @"c:\t\data.txt");
        Finish(pair);
        Assert.Contains($"{size} of {size} trytes", pair.Left.Screen);
        Assert.DoesNotContain("repeated", pair.Left.Screen);
        AssertSame(pair, Target);
    }

    /// <summary>The data looks like the messages of the protocol, and the line loses some of it.</summary>
    [Fact]
    public void Data_that_looks_like_messages_survives_a_bad_line()
    {
        int count = 0;
        LinkPair pair = new LinkPair(ShellSystem.Boot((Target, Awkward(5000))), ShellSystem.Boot())
        {
            Disturb = (int frame) => ++count % 1301 == 0 ? null : frame,
        };
        Send(pair, @"c:\t\data.txt");
        Finish(pair);
        AssertSame(pair, Target);
    }

    [Fact]
    public void A_file_with_the_name_of_the_unfinished_one_arrives_too()
    {
        const string name = @"C:\T\LINKPART.TXT";
        LinkPair pair = new LinkPair(ShellSystem.Boot((name, Awkward(500))), ShellSystem.Boot((name, "old")));
        Send(pair, @"c:\t\linkpart.txt");
        Finish(pair);
        AssertSame(pair, name);
        Assert.Single(pair.Right.CheckedVolume().List(@"C:\T"));
    }

    /// <summary>The user hears about it before the whole file has gone over the line, and nothing is left behind.</summary>
    [Theory]
    [InlineData(@"md c:\t\data.txt", "is a directory here")]
    [InlineData(@"copy c:\readme.txt c:\t\data.txt & lock", "is read-only here")]
    public void A_name_that_cannot_be_replaced_is_refused_at_once(string before, string reason)
    {
        const string lockProgram = "#include <dos.h>\nint main(void) { return dos_setattr(\"c:\\\\t\\\\data.txt\", 3); }\n";
        LinkPair pair = new LinkPair(ShellSystem.Boot((Target, Awkward(20_000))), ShellSystem.Boot((@"C:\BIN\LOCK.EXE", lockProgram)));
        foreach (string command in before.Split(" & "))
        {
            pair.Right.Run(command);
        }
        Send(pair, @"c:\t\data.txt");
        pair.Expect(pair.Right, reason);
        pair.Expect(pair.Left, "The other side has stopped.");
        Assert.True(pair.Carried < 1000, $"{pair.Carried} characters went over the line.");
        Assert.DoesNotContain("LINKPART", pair.Right.Run(@"dir c:\t"));
    }

    [Fact]
    public void A_full_disk_ends_the_transfer_on_both_sides_and_keeps_the_old_file()
    {
        int free = TfsVolume.Open(ShellSystem.Boot().Disk).FreeSectors;
        LinkPair pair = new LinkPair(
            ShellSystem.Boot((Target, Awkward(20_000))),
            ShellSystem.Boot((Target, "old"), (@"C:\T\BIG.TXT", new string('x', 729 * (free - 12)))));
        Send(pair, @"c:\t\data.txt");
        pair.Expect(pair.Left, "The other side has stopped.");
        pair.RunUntil(() => pair.Right.Screen.TrimEnd().EndsWith(@"C:\>", StringComparison.Ordinal));
        Assert.Contains("full", pair.Right.Screen, StringComparison.OrdinalIgnoreCase);
        TfsVolume volume = pair.Right.CheckedVolume();
        Assert.Equal("old", volume.ReadText(Target));
        Assert.Equal(2, volume.List(@"C:\T").Count);
    }

    /// <summary>One computer is switched off and on in the middle. Its user types the command again, the other side is still waiting.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void A_sender_that_was_switched_off_can_start_again(int blocks)
    {
        LinkPair pair = new LinkPair(ShellSystem.Boot((Target, Awkward(20_000)), (@"C:\T\OTHER.TXT", Awkward(700))), ShellSystem.Boot());
        long begun = 0;
        Send(pair, @"c:\t\data.txt");
        pair.RunUntil(() => (begun = pair.Right.Screen.Contains("DATA.TXT") ? begun + 1 : 0) > 0 && pair.Carried > 250 * (blocks - 1));
        pair.Left.Session.Computer.Reset();
        pair.RunUntil(() => !pair.Left.Screen.Contains("of 20000"));
        pair.Expect(pair.Left, @"C:\>");
        pair.Left.Session.Type("link send c:\\t\\other.txt\n");
        Finish(pair);
        AssertSame(pair, @"C:\T\OTHER.TXT");
        Assert.Equal(["OTHER.TXT"], pair.Right.CheckedVolume().List(@"C:\T").Select((TfsEntry e) => e.Name));
    }

    [Fact]
    public void A_receiver_that_was_switched_off_leaves_the_sender_with_a_reason()
    {
        LinkPair pair = new LinkPair(ShellSystem.Boot((Target, Awkward(20_000))), ShellSystem.Boot());
        Send(pair, @"c:\t\data.txt");
        pair.RunUntil(() => pair.Carried > 2000);
        pair.Right.Session.Computer.Reset();
        pair.Expect(pair.Left, "The other side does not answer any more.");
    }

    /// <summary>
    /// The receiver is killed, or its computer is switched off. Nobody can tidy up at that moment, so the next receiver does. A file that only has the
    /// name of an unfinished one belongs to the user and stays.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_next_receiver_removes_what_a_killed_one_has_left(bool kill)
    {
        LinkPair pair = new LinkPair(
            ShellSystem.Boot((Target, Awkward(20_000)), (@"C:\T\OTHER.TXT", Awkward(700)), (@"C:\T\SHORT.C", "int x;")),
            ShellSystem.Boot((@"C:\T\LINKPART.C", "mine"), (Target, "old")));
        Send(pair, @"c:\t\data.txt", kill ? " &" : "");
        pair.RunUntil(() => pair.Carried > 3000);
        if (kill)
        {
            pair.Right.Session.Type("\nkill link\n");
            pair.Right.Session.RunFor(20_000_000);
            pair.Right.Session.Type("\n");
            pair.Expect(pair.Right, "link has ended");
            pair.Right.Session.Type("cls\n");
        }
        else
        {
            // Give the system time to write what it has.
            pair.Right.Session.RunFor(100_000_000);
            pair.Right.Session.Computer.Reset();
        }
        pair.RunUntil(() => pair.Right.Screen.TrimEnd().EndsWith(@"C:\>", StringComparison.Ordinal) && !pair.Right.Screen.Contains("of 20000"));
        Assert.Contains("LINKPART.TXT", pair.Right.Run(@"dir c:\t"));
        pair.Expect(pair.Left, "The other side does not answer any more.");
        foreach (string file in (string[])["OTHER.TXT", "SHORT.C"])
        {
            Send(pair, @"c:\t\" + file);
            Finish(pair);
        }
        TfsVolume volume = pair.Right.CheckedVolume();
        Assert.Equal(["DATA.TXT", "LINKPART.C", "OTHER.TXT", "SHORT.C"], volume.List(@"C:\T").Select((TfsEntry e) => e.Name).Order());
        Assert.All(volume.List(@"C:\T"), (TfsEntry e) => Assert.Equal(0, e.Attributes));
        Assert.Equal("mine", volume.ReadText(@"C:\T\LINKPART.C"));
        Assert.Equal("old", volume.ReadText(Target));
    }

    /// <summary>The same in a folder of the real computer. Only Windows has the system attribute, by which the receiver knows its file.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_next_receiver_removes_what_a_killed_one_has_left_on_drive_H(bool kill)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        string shared = Directory.CreateTempSubdirectory("ternarysim-link-").FullName;
        try
        {
            using HostFolder host = new HostFolder(shared);
            string[] mine = ["LINKPART.C", "LINKPAR2.C", "LINKPARK.TXT", "LINKPAR9.TXT", "LINKPART"];
            foreach (string name in mine)
            {
                File.WriteAllText(Path.Combine(shared, name), "mine");
            }
            File.SetAttributes(Path.Combine(shared, "LINKPAR9.TXT"), FileAttributes.System | FileAttributes.Hidden);
            LinkPair pair = new LinkPair(ShellSystem.Boot((Target, Awkward(20_000)), (@"C:\T\OTHER.TXT", Awkward(700)), (@"C:\T\SHORT.C", "int x;")), ShellSystem.Boot(host));
            Send(pair, @"c:\t\data.txt", kill ? " &" : "", @"h:\");
            pair.RunUntil(() => pair.Carried > 3000);
            if (kill)
            {
                pair.Right.Session.Type("\nkill link\n");
                pair.Right.Session.RunFor(20_000_000);
                pair.Right.Session.Type("\n");
                pair.Expect(pair.Right, "link has ended");
                pair.Right.Session.Type("cls\n");
            }
            else
            {
                pair.Right.Session.Computer.Reset();
                host.CloseAll();
            }
            pair.RunUntil(() => pair.Right.Screen.TrimEnd().EndsWith(@"C:\>", StringComparison.Ordinal) && !pair.Right.Screen.Contains("of 20000"));
            Assert.True(File.Exists(Path.Combine(shared, "LINKPART.TXT")));
            pair.Expect(pair.Left, "The other side does not answer any more.");
            foreach (string file in (string[])["OTHER.TXT", "SHORT.C"])
            {
                Send(pair, @"c:\t\" + file, "", @"h:\");
                Finish(pair);
            }
            Assert.Equal([.. mine.Append("OTHER.TXT").Append("SHORT.C").Order()], Directory.GetFiles(shared).Select(Path.GetFileName).Order());
            Assert.All(mine, (string name) => Assert.Equal("mine", File.ReadAllText(Path.Combine(shared, name))));
            Assert.Equal("int x;", File.ReadAllText(Path.Combine(shared, "SHORT.C")));
            Assert.Equal((FileAttributes)0, File.GetAttributes(Path.Combine(shared, "SHORT.C")) & (FileAttributes.System | FileAttributes.Hidden | FileAttributes.ReadOnly));
        }
        finally
        {
            Directory.Delete(shared, true);
        }
    }

    /// <summary>Messages of the protocol, then all sorts of characters.</summary>
    private static string Awkward(int size)
    {
        Random random = new Random(size);
        char[] text = new char[size];
        for (int i = 0; i < size; i++)
        {
            text[i] = (char)(random.Next(2) == 0 ? random.Next(9001, 9010) : random.Next(1, 9842));
        }
        return new string(text);
    }

    private static void Send(LinkPair pair, string file, string receiveHow = "", string folder = @"c:\t")
    {
        pair.Right.Session.Type($"cls\nlink receive {folder}{receiveHow}\n");
        pair.Expect(pair.Right, "Waiting for LINK SEND");
        pair.Left.Session.Type($"cls\nlink send {file}\n");
    }

    private static void Finish(LinkPair pair)
    {
        pair.Expect(pair.Left, "trytes per second", 4_000_000_000);
        pair.Expect(pair.Right, "Received");
        pair.RunUntil(() => pair.Right.Screen.TrimEnd().EndsWith(@"C:\>", StringComparison.Ordinal));
    }

    private static void AssertSame(LinkPair pair, string path)
    {
        Assert.Equal(pair.Left.CheckedVolume().ReadFile(path), pair.Right.CheckedVolume().ReadFile(path));
    }
}
