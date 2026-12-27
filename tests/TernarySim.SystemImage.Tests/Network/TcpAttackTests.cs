using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>A program with one connection, and a test on the other side that does not keep the rules.</summary>
public sealed class TcpAttackTests
{
    private const int Fin = 1;
    private const int Syn = 2;
    private const int Rst = 4;
    private const int Ack = 16;
    private const uint Theirs = 0xffffff00;         // so the numbers go over the end soon

    private const string Echo = """
        #include <stdio.h>
        #include <string.h>
        #include <dos.h>
        #include <inet.h>
        static struct tcp t;
        static char b[9000];
        int main(int argc, char **argv) {
            int listener = tcp_listen(80), n, all = 0;
            printf("ready\n");
            if (tcp_accept(listener, &t, -1) != 1) return 1;
            printf("connected\n");
            if (argc > 1) tcp_write(&t, b, 5000);
            while ((n = tcp_read(&t, b + all, 9000 - all)) > 0) {
                printf("<%.*s>", n < 20 ? n : 20, b + all);
                fflush(stdout);
                all += n;
            }
            printf("[%s %d]", n ? inet_error(n) : "end", all);
            printf(" closed %d\n", tcp_close(&t));
            return 0;
        }
        """;

    private readonly InetWire _wire = new(ShellSystem.Boot((@"C:\T\E.EXE", Echo)));
    private uint _ours;

    private void Send(uint sequence, int flags, string data = "", uint? acknowledgement = null, int window = 4288, byte[]? options = null)
    {
        _wire.Send(Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40000, 80, Theirs + sequence, acknowledgement ?? _ours, flags, System.Text.Encoding.Latin1.GetBytes(data), window, options));
    }

    private void Connect(string arguments = "", byte[]? options = null)
    {
        _wire.System.Session.Type($"\\t\\e {arguments}\n");
        _wire.System.Expect("ready");
        Send(0, Syn, options: options);
        Datagram answer = _wire.Receive();
        Assert.Equal((Syn + Ack, Theirs + 1), (answer.Flags, answer.Get4(8)));
        Assert.Equal([2, 4, 2, 24], answer.Body[20..]);
        _ours = answer.Get4(4) + 1;
        Send(1, Ack);
        _wire.System.Expect("connected");
    }

    /// <summary>The machine has everything before this number.</summary>
    private void ExpectAck(uint sequence, int flags = Ack)
    {
        Datagram answer = _wire.Receive();
        Assert.Equal((flags, Theirs + sequence), (answer.Flags, answer.Get4(8)));
    }

    private void Finish(uint sequence, string shown, int length)
    {
        Send(sequence, Fin + Ack);
        ExpectAck(sequence + 1);
        ExpectAck(sequence + 1, Fin + Ack);
        _ours++;
        Send(sequence + 1, Ack);
        _wire.System.Expect($"[end {length}] closed 0");
        Assert.Contains(shown + "[end", _wire.System.Screen.Replace("\n", ""));
        Assert.Null(_wire.TryReceive());
        _wire.AssertAlive();
    }

    [Fact]
    public void Pieces_that_overlap_and_come_in_any_order()
    {
        Connect();
        Send(6, Ack, "fghij");
        ExpectAck(1);
        Send(20, Ack, "tuv");
        ExpectAck(1);
        Send(9, Ack, "ijklm");
        ExpectAck(1);
        Send(1, Ack, "abcdefg");                    // closes the first gap
        ExpectAck(14);
        _wire.System.Expect("<abcdefghijklm>");
        Send(3, Ack, "XXXXXXXXXXXnopqrsTUVwx");     // the first 11 are old: only what is new counts
        ExpectAck(25);
        Finish(25, "<abcdefghijklm><nopqrsTUVwx>", 24);
    }

    [Fact]
    public void Segments_outside_of_the_window_change_nothing()
    {
        Connect();
        Send(1, Ack, "abc");
        ExpectAck(4);
        foreach (uint far in new uint[] { 4 + 4288 + 600, 100_000, 0x7fffffff, 0x80000004, 0xf0000000, 0xffffff00 })
        {
            Send(far, Ack, "evil");
            ExpectAck(4);
            Send(far, Rst + Ack);
            Send(far, Rst);
            Assert.Null(_wire.TryReceive(1_000_000));
            Send(far, Fin + Ack, "evil");
            ExpectAck(4);
            Send(far, Syn);
            ExpectAck(4);
        }
        Finish(4, "<abc>", 3);
    }

    [Fact]
    public void Resets_and_openings_that_only_nearly_fit()
    {
        Connect();
        Send(50, Rst);                              // in the window, but not the next number: a guess
        ExpectAck(1);
        Send(50, Syn + Ack);
        ExpectAck(1);
        Send(1, Ack, "x", acknowledgement: _ours + 5);        // confirms what was never sent
        ExpectAck(1);
        Send(1, 0, "no ack");
        Send(1, Fin);
        Assert.Null(_wire.TryReceive(1_000_000));
        Send(1, Ack, "ok");
        ExpectAck(3);
        Send(3, Rst);
        _wire.System.Expect("<ok>[the other side has broken off 2] closed -43");
        Assert.Null(_wire.TryReceive());
        _wire.AssertAlive();
    }

    [Fact]
    public void An_end_that_comes_early_or_in_two_places()
    {
        Connect();
        Send(4, Fin + Ack, "def");
        ExpectAck(1);
        Send(2, Fin + Ack);                         // now it is to end earlier. The first word counts
        ExpectAck(1);
        Send(1, Ack, "abcdefghijk");                // and more than there can be
        ExpectAck(8);
        ExpectAck(8, Fin + Ack);
        _ours++;
        Send(8, Ack);
        _wire.System.Expect("<abcdef>[end 6] closed 0");
        _wire.AssertAlive();
    }

    [Fact]
    public void More_than_fits_is_not_taken()
    {
        Connect();
        _wire.System.Session.RunFor(1_000_000);
        // 5000 bytes at once although only 4288 were allowed; the first is missing, so nothing can be read
        for (uint at = 501; at < 5001; at += 500)
        {
            Send(at, Ack, new string('x', 500));
        }
        while (_wire.TryReceive(1_000_000) is { } answer)
        {
            Assert.Equal(Theirs + 1, answer.Get4(8));
        }
        Send(1, Ack, new string('y', 500));
        ExpectAck(4289);
        _wire.System.Expect("<yyyyyyyyyyyyyyyyyyyy>");
        ExpectAck(4289);                            // there is room again
        Finish(4289, "", 4288);
    }

    [Theory]
    [InlineData(new byte[] { 2, 4, 0, 0 }, 64)]                         // segments of nothing
    [InlineData(new byte[] { 2, 4, 255, 255 }, 536)]
    [InlineData(new byte[] { 2, 0, 0, 100 }, 536)]                      // an option without a length would never end
    [InlineData(new byte[] { 2, 9, 0, 100 }, 536)]
    [InlineData(new byte[] { 1, 1, 1, 2 }, 536)]
    [InlineData(new byte[] { 3, 1, 2, 4, 0, 100, 0, 0 }, 536)]
    [InlineData(new byte[] { 1, 1, 2, 4, 0, 100, 0, 0 }, 100)]
    public void The_size_of_segments_is_read_with_care(byte[] options, int size)
    {
        Connect("send", options);
        Assert.Equal(size, _wire.Receive().TcpData.Length);
    }

    /// <summary>A window of nothing: the machine asks now and then with one byte, and neither floods nor gives up.</summary>
    [Fact]
    public void A_closed_window_is_asked_about()
    {
        _wire.System.Session.Type("\\t\\e send\n");
        _wire.System.Expect("ready");
        Send(0, Syn, window: 0);
        _ours = _wire.Receive().Get4(4) + 1;
        Send(1, Ack, window: 0);
        int probes = 0;
        for (int i = 0; i < 8; i++)
        {
            Datagram? probe = _wire.TryReceive(100_000_000);
            Assert.NotNull(probe);
            Assert.Equal((_ours, 1), (probe.Get4(4), probe.TcpData.Length));
            probes++;
            Send(1, Ack, window: 0);
        }
        Assert.Equal(8, probes);
        Send(1, Ack, window: 1000);
        uint sent = 0;
        while (_wire.TryReceive(30_000_000) is { } data)
        {
            Assert.InRange(data.Get4(4) - _ours, 0u, sent);
            Assert.InRange(data.Get4(4) - _ours + (uint)data.TcpData.Length, 1u, sent + 1000);
            sent = Math.Max(sent, data.Get4(4) - _ours + (uint)data.TcpData.Length);
            Send(1, Ack, acknowledgement: _ours + sent, window: 1000);
        }
        Assert.Equal(5000u, sent);
    }

    /// <summary>What is lost is sent again: after three equal ACKs at once, otherwise after a time that doubles.</summary>
    [Fact]
    public void Lost_segments_come_again()
    {
        Connect("send");
        uint[] first = [.. Enumerable.Range(0, 4).Select(_ => _wire.Receive().Get4(4) - _ours)];
        Assert.Equal([0u, 536u, 1072u, 1608u], first);
        long start = _wire.System.Session.Computer.Cpu.Cycles;
        Send(1, Ack);
        Send(1, Ack);
        Send(1, Ack);
        Assert.Equal(_ours, _wire.Receive().Get4(4));
        Assert.True(_wire.System.Session.Computer.Cpu.Cycles - start < 1_000_000);           // 0.2 seconds
        List<long> times = [];
        while (times.Count < 4)
        {
            Datagram again = _wire.Receive(100_000_000);
            if (again.Get4(4) == _ours)
            {
                times.Add(_wire.System.Session.Computer.Cpu.Cycles);
            }
        }
        long[] waits = [.. times.Zip(times.Skip(1), (one, two) => two - one)];
        Assert.InRange((double)waits[1] / waits[0], 1.7, 2.3);
        Assert.InRange((double)waits[2] / waits[1], 1.7, 2.3);
    }

    [Fact]
    public void Random_segments_do_no_harm()
    {
        Connect("send");
        Random random = new(4);
        for (int i = 0; i < 1500; i++)
        {
            uint sequence = (uint)(random.Next(3) switch { 0 => random.Next(-10, 5000), 1 => random.Next(-100_000, 100_000), _ => random.Next() });
            uint acknowledgement = _ours + (uint)(random.Next(3) switch { 0 => random.Next(-10, 5010), 1 => random.Next(-100_000, 100_000), _ => random.Next() });
            int flags = random.Next(64);
            if ((flags & Rst) != 0 && sequence < 5000)
            {
                flags -= Rst;                       // the right number would end the test
            }
            byte[] options = new byte[4 * random.Next(11)];
            random.NextBytes(options);
            Send(sequence, flags, new string((char)random.Next(256), random.Next(3) == 0 ? 0 : random.Next(500)), acknowledgement, random.Next(65536), options);
            _wire.System.Session.RunFor(random.Next(60_000));
            while (NetworkGroup.CableOf(_wire.System).TryTakeSent(out _))
            {
            }
        }
        _wire.AssertAlive();
        Assert.DoesNotContain("was stopped", _wire.System.Screen);
        _wire.System.Session.Press(67, ctrl: true);
        _wire.System.Session.RunFor(20_000_000);
        _wire.System.Session.Type("cls\n");
        _wire.System.Session.Type("ver\n");
        _wire.System.Expect("TernDOS");
    }

    /// <summary>Many begin and never finish. The next honest one still gets in.</summary>
    [Fact]
    public void Half_open_connections_do_not_block_for_ever()
    {
        _wire.System.Session.Type("\\t\\e\n");
        _wire.System.Expect("ready");
        for (int i = 0; i < 3; i++)
        {
            _wire.Send(Datagram.Tcp("10.18.0.3", InetWire.Machine, 1000 + i, 80, 7, 0, Syn, []), from: 3);
        }
        while (_wire.TryReceive(150_000_000) is { } answer && answer.To == "10.18.0.3")
        {
        }
        Send(0, Syn);
        Datagram open;
        do
        {
            open = _wire.Receive();
        }
        while (open.To != InetWire.Peer);
        _ours = open.Get4(4) + 1;
        Send(1, Ack);
        _wire.System.Expect("connected");
    }
}
