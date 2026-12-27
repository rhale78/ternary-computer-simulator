using TernarySim.Server.Network.Gateway;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>The TCP of the gateway toward the machine, segment by segment and then over a bad line.</summary>
public class MachineTcpTests
{
    private static readonly uint Theirs = 0xFFFFFFF0;    // so that the numbers pass through 0 early
    private static readonly uint Ours = 0xFFFFFE00;

    private readonly TestClock _clock = new TestClock();
    private readonly List<TcpSegment> _sent = new List<TcpSegment>();

    [Fact]
    public void It_opens_only_after_the_outside_has_answered()
    {
        MachineTcp tcp = Begin();
        Assert.Empty(_sent);
        tcp.Handle(Syn());    // sent again, because nothing came
        _clock.Now += TimeSpan.FromSeconds(3);
        tcp.Tick();
        Assert.Empty(_sent);
        tcp.Accept();
        TcpSegment answer = Take();
        Assert.Equal((TcpFlags.Syn | TcpFlags.Ack, Ours, Theirs + 1), (answer.Flags, answer.Sequence, answer.Acknowledged));
        Assert.Equal((80, 1025, 536, 65535), (answer.From, answer.To, answer.SegmentSize, answer.Window));
        Assert.False(tcp.IsOpen);
        tcp.Handle(Segment(TcpFlags.Ack, 0, 0));
        Assert.True(tcp.IsOpen);
        Assert.Empty(_sent);
    }

    [Fact]
    public void A_lost_answer_is_sent_again_and_not_for_ever()
    {
        MachineTcp tcp = Begin();
        tcp.Accept();
        TcpSegment first = Take();
        _clock.Now += TimeSpan.FromSeconds(1.1);
        tcp.Tick();
        Assert.Equivalent(first, Take());
        tcp.Handle(Syn());
        Assert.Equivalent(first, Take());
        for (int i = 0; i < 40; i++)
        {
            _clock.Now += TimeSpan.FromSeconds(1);
            tcp.Tick();
        }
        Assert.True(tcp.IsClosed);
        Assert.Equal(TcpFlags.Reset, _sent[^1].Flags & TcpFlags.Reset);
        Assert.InRange(_sent.Count, 3, 10);
    }

    [Fact]
    public void Data_from_the_machine()
    {
        MachineTcp tcp = Open();
        tcp.Handle(Segment(TcpFlags.Ack, 0, 0, "abc"));
        Assert.Equal((TcpFlags.Ack, Ours + 1, Theirs + 4, 65533), State(Take()));
        // Again, because the acknowledgement was lost: acknowledged, not taken twice. The same with something new behind it.
        tcp.Handle(Segment(TcpFlags.Ack, 0, 0, "abc"));
        Assert.Equal(Theirs + 4, Take().Acknowledged);
        tcp.Handle(Segment(TcpFlags.Ack, 0, 0, "abcde"));
        Assert.Equal(Theirs + 6, Take().Acknowledged);
        // Too early: something is missing before it. It has to come again.
        tcp.Handle(Segment(TcpFlags.Ack, 7, 0, "h"));
        Assert.Equal(Theirs + 6, Take().Acknowledged);
        Assert.Equal("abcde"u8.ToArray(), tcp.Read(100));
        Assert.Empty(tcp.Read(100));
    }

    [Fact]
    public void The_window_closes_when_the_outside_takes_nothing_and_opens_again()
    {
        MachineTcp tcp = Open();
        byte[] piece = new byte[536];
        uint at = 0;
        int window = 65535;
        while (window > 0)
        {
            tcp.Handle(Segment(TcpFlags.Ack, at, 0, piece[..Math.Min(536, window)]));
            TcpSegment answer = Take();
            at = answer.Acknowledged - Theirs - 1;
            Assert.Equal(Math.Min(65535, GatewayLimits.Waiting - (int)at), answer.Window);
            window = answer.Window;
        }
        Assert.Equal((uint)GatewayLimits.Waiting, at);
        // Whoever sends into a closed window gets an answer and nothing is kept.
        tcp.Handle(Segment(TcpFlags.Ack, at, 0, "x"));
        Assert.Equal((Theirs + 1 + at, 0), (_sent[^1].Acknowledged, Take().Window));
        // Reading alone does not open it, only when the outside has taken it.
        byte[] taken = tcp.Read(8192);
        Assert.Equal(8192, taken.Length);
        Assert.Empty(_sent);
        tcp.Used(100);
        Assert.Empty(_sent);    // too little to be worth a segment
        tcp.Used(8092);
        Assert.Equal((TcpFlags.Ack, 8192), (_sent[^1].Flags, Take().Window));
    }

    [Fact]
    public void Data_to_the_machine_keeps_to_its_window_and_its_segment_size()
    {
        MachineTcp tcp = Open(window: 1000);
        tcp.Write(new byte[2536]);
        // The other 464 bytes would fit, but a small piece now would mean small pieces from then on.
        Assert.Equal([536], _sent.Select((TcpSegment s) => s.Data.Length));
        Assert.Equal(GatewayLimits.Waiting - 2536, tcp.Room);
        _sent.Clear();
        tcp.Handle(Segment(TcpFlags.Ack, 0, 536, window: 1072));
        Assert.Equal([536, 536], _sent.Select((TcpSegment s) => s.Data.Length));
        Assert.Equal(Ours + 537, _sent[0].Sequence);
        Assert.Equal(GatewayLimits.Waiting - 2000, tcp.Room);
        _sent.Clear();
        tcp.Handle(Segment(TcpFlags.Ack, 0, 1608, window: 1072));
        Assert.Equal([536, 392], _sent.Select((TcpSegment s) => s.Data.Length));
        Assert.True(_sent[^1].Flags.HasFlag(TcpFlags.Push));
    }

    [Theory]
    [InlineData(100, 100)]
    [InlineData(1460, 536)]    // more than fits into a datagram here
    [InlineData(null, 536)]
    [InlineData(0, 48)]        // a program could make us send thousands of tiny ones
    [InlineData(1, 48)]
    public void The_segment_size_of_the_machine_counts(int? told, int used)
    {
        MachineTcp tcp = Open(size: told);
        tcp.Write(new byte[1000]);
        Assert.Equal(used, _sent[0].Data.Length);
    }

    [Fact]
    public void Lost_data_is_sent_again_with_growing_pauses()
    {
        MachineTcp tcp = Open();
        tcp.Write("hello"u8);
        TcpSegment first = Take();
        List<double> pauses = new List<double>();
        double waited = 0;
        while (pauses.Count < 6)
        {
            _clock.Now += TimeSpan.FromMilliseconds(50);
            waited += 0.05;
            tcp.Tick();
            if (_sent.Count > 0)
            {
                Assert.Equivalent(first, Take());
                pauses.Add(waited);
                waited = 0;
            }
        }
        Assert.InRange(pauses[0], 0.29, 1.06);
        for (int i = 1; i < pauses.Count; i++)
        {
            Assert.InRange(pauses[i], pauses[i - 1], 10.06);
        }
        Assert.True(pauses[^1] > 4 * pauses[0]);
        tcp.Handle(Segment(TcpFlags.Ack, 0, 5));
        _clock.Now += TimeSpan.FromSeconds(60);
        tcp.Tick();
        Assert.Empty(_sent);
    }

    [Fact]
    public void Three_equal_acknowledgements_bring_the_missing_one_at_once()
    {
        MachineTcp tcp = Open(window: 60000);
        tcp.Write(new byte[536 * 40]);
        // The sender starts carefully and gets faster with what arrives.
        int arrived = 0;
        while (_sent.Count < 8)
        {
            arrived += _sent.Sum((TcpSegment s) => s.Data.Length);
            _sent.Clear();
            tcp.Handle(Segment(TcpFlags.Ack, 0, (uint)arrived, window: 60000));
        }
        _sent.Clear();
        for (int i = 0; i < 3; i++)
        {
            Assert.Empty(_sent);
            tcp.Handle(Segment(TcpFlags.Ack, 0, (uint)arrived, window: 60000));
        }
        Assert.Equal(Ours + 1 + (uint)arrived, _sent[0].Sequence);
        Assert.Equal(536, _sent[0].Data.Length);
    }

    /// <summary>The machine says that it has room again, and that segment gets lost: only asking helps.</summary>
    [Fact]
    public void A_closed_window_is_asked_about()
    {
        MachineTcp tcp = Open(window: 0);
        tcp.Write("hello"u8);
        Assert.Empty(_sent);
        _clock.Now += TimeSpan.FromSeconds(1.1);
        tcp.Tick();
        Assert.Equal("h"u8.ToArray(), Take().Data);
        tcp.Handle(Segment(TcpFlags.Ack, 0, 0, window: 0));
        Assert.Empty(_sent);
        _clock.Now += TimeSpan.FromSeconds(4);
        tcp.Tick();
        Assert.Equal("h"u8.ToArray(), Take().Data);
        tcp.Handle(Segment(TcpFlags.Ack, 0, 1, window: 500));
        Assert.Equal("ello"u8.ToArray(), Take().Data);
    }

    [Fact]
    public void The_machine_ends_first_and_the_outside_goes_on()
    {
        MachineTcp tcp = Open();
        tcp.Handle(Segment(TcpFlags.Ack | TcpFlags.Fin, 0, 0, "bye"));
        Assert.Equal(Theirs + 5, Take().Acknowledged);
        Assert.False(tcp.PeerFinished);    // not before its data was read
        Assert.Equal("bye"u8.ToArray(), tcp.Read(10));
        Assert.True(tcp.PeerFinished);
        tcp.Write("still here"u8);
        Assert.Equal("still here"u8.ToArray(), Take().Data);
        tcp.Handle(Segment(TcpFlags.Ack, 4, 10));
        tcp.Finish();
        Assert.Equal((TcpFlags.Fin | TcpFlags.Ack, Ours + 11), (_sent[^1].Flags, Take().Sequence));
        Assert.False(tcp.IsClosed);
        tcp.Handle(Segment(TcpFlags.Ack, 4, 11));
        Assert.True(tcp.IsClosed);
    }

    [Fact]
    public void The_outside_ends_first()
    {
        MachineTcp tcp = Open();
        tcp.Write("all"u8);
        tcp.Finish();
        Assert.Equal([TcpFlags.Ack | TcpFlags.Push, TcpFlags.Ack | TcpFlags.Fin], _sent.Select((TcpSegment s) => s.Flags));
        // The end got lost: it comes again.
        tcp.Handle(Segment(TcpFlags.Ack, 0, 3));
        _sent.Clear();
        _clock.Now += TimeSpan.FromSeconds(2);
        tcp.Tick();
        Assert.Equal(TcpFlags.Fin | TcpFlags.Ack, Take().Flags);
        tcp.Handle(Segment(TcpFlags.Ack, 0, 4, "more"));
        Assert.Equal("more"u8.ToArray(), tcp.Read(10));
        _sent.Clear();
        tcp.Handle(Segment(TcpFlags.Ack | TcpFlags.Fin, 4, 4));
        Assert.Equal(Theirs + 6, Take().Acknowledged);
        // It waits a little, in case that last acknowledgement gets lost.
        Assert.True(tcp.IsLingering);
        Assert.False(tcp.IsClosed);
        tcp.Handle(Segment(TcpFlags.Ack | TcpFlags.Fin, 4, 4));
        Assert.Equal(Theirs + 6, Take().Acknowledged);
        _clock.Now += TimeSpan.FromSeconds(11);
        tcp.Tick();
        Assert.True(tcp.IsClosed);
        Assert.Empty(_sent);
    }

    [Fact]
    public void A_reset_counts_only_at_the_right_place()
    {
        MachineTcp tcp = Open();
        tcp.Handle(Segment(TcpFlags.Reset, 5, 0));    // inside the window but not next: asked back (RFC 5961)
        Assert.Equal(TcpFlags.Ack, Take().Flags);
        Assert.False(tcp.IsClosed);
        tcp.Handle(Segment(TcpFlags.Reset, 100_000, 0));
        Assert.False(tcp.IsClosed);
        Assert.Empty(_sent);
        tcp.Handle(Segment(TcpFlags.Syn, 0, 0));
        Assert.Equal(TcpFlags.Ack, Take().Flags);
        tcp.Handle(Segment(TcpFlags.Reset, 0, 0));
        Assert.True(tcp.IsClosed);
        Assert.Empty(_sent);
        Assert.True(tcp.WasReset);
    }

    [Fact]
    public void Acknowledgements_of_what_was_never_sent_are_ignored()
    {
        MachineTcp tcp = Open();
        tcp.Write("abc"u8);
        _sent.Clear();
        tcp.Handle(Segment(TcpFlags.Ack, 0, 4, "x"));
        Assert.Equal((TcpFlags.Ack, Theirs + 1), (_sent[^1].Flags, Take().Acknowledged));
        Assert.Empty(tcp.Read(10));
        Assert.Equal(GatewayLimits.Waiting - 3, tcp.Room);
    }

    [Fact]
    public void Aborting_tells_the_machine()
    {
        MachineTcp tcp = Open();
        tcp.Abort();
        Assert.Equal((TcpFlags.Reset | TcpFlags.Ack, Ours + 1), (_sent[^1].Flags, Take().Sequence));
        Assert.True(tcp.IsClosed);
        tcp.Handle(Segment(TcpFlags.Ack, 0, 0, "x"));
        tcp.Tick();
        tcp.Write("late"u8);
        tcp.Finish();
        Assert.Empty(_sent);
    }

    [Fact]
    public void A_segment_for_nobody_gets_a_reset_that_fits()
    {
        Assert.Equal((TcpFlags.Reset | TcpFlags.Ack, 0u, Theirs + 1), Numbers(MachineTcp.ResetFor(Syn())!));
        TcpSegment reset = MachineTcp.ResetFor(Segment(TcpFlags.Ack, 0, 0, "abc"))!;
        Assert.Equal((TcpFlags.Reset, Ours + 1), (reset.Flags, reset.Sequence));
        Assert.Equal((80, 1025), (reset.From, reset.To));
        Assert.Null(MachineTcp.ResetFor(Segment(TcpFlags.Reset, 0, 0)));
    }

    [Fact]
    public void Silence_is_measured_from_the_last_data()
    {
        MachineTcp tcp = Open();
        _clock.Now += TimeSpan.FromMinutes(2);
        tcp.Handle(Segment(TcpFlags.Ack, 0, 0));
        Assert.Equal(TimeSpan.FromMinutes(2), tcp.Quiet);
        tcp.Handle(Segment(TcpFlags.Ack, 0, 0, "x"));
        Assert.Equal(TimeSpan.Zero, tcp.Quiet);
        _clock.Now += TimeSpan.FromMinutes(1);
        tcp.Write("y"u8);
        Assert.Equal(TimeSpan.Zero, tcp.Quiet);
    }

    /// <summary>Both directions at once over a line that loses, doubles and mixes up segments: every byte arrives once and in order.</summary>
    [Theory]
    [InlineData(1, 0.0)]
    [InlineData(2, 0.05)]
    [InlineData(3, 0.2)]
    [InlineData(4, 0.35)]
    [InlineData(5, 0.1)]
    [InlineData(6, 0.02)]
    public void Over_a_bad_line(int seed, double loss)
    {
        Random random = new Random(seed);
        List<(DateTimeOffset At, bool ToMachine, TcpSegment Segment)> line = new List<(DateTimeOffset, bool, TcpSegment)>();
        void Put(bool toMachine, TcpSegment segment)
        {
            int copies = random.NextDouble() < loss ? 0 : random.NextDouble() < loss / 2 ? 2 : 1;
            for (int i = 0; i < copies; i++)
            {
                line.Add((_clock.Now + TimeSpan.FromMilliseconds(5 + (random.NextDouble() < loss ? random.Next(60) : 0)), toMachine, segment));
            }
        }
        MachineTcp? tcp = null;
        TestTcp machine = new TestTcp(1025, 80, Theirs, _clock, (TcpSegment s) => Put(false, s));
        byte[] up = new byte[90_000];
        byte[] down = new byte[90_000];
        random.NextBytes(up);
        random.NextBytes(down);
        List<byte> arrived = new List<byte>();
        int written = 0;
        bool finished = false;
        machine.Connect();
        machine.Send(up);
        machine.Finish();
        DateTimeOffset start = _clock.Now;
        while (!machine.PeerFinished || !machine.AllAcknowledged || tcp is not { IsLingering: true } and not { IsClosed: true })
        {
            Assert.True(_clock.Now - start < TimeSpan.FromMinutes(20), $"It took too long: {machine.Received.Count} down, {arrived.Count} up.");
            Assert.False(machine.Reset);
            _clock.Now += TimeSpan.FromMilliseconds(5);
            foreach ((DateTimeOffset At, bool ToMachine, TcpSegment Segment) one in line.Where(((DateTimeOffset At, bool, TcpSegment) o) => o.At <= _clock.Now).ToList())
            {
                line.Remove(one);
                if (one.ToMachine)
                {
                    machine.In(one.Segment);
                }
                else if (tcp is null)
                {
                    tcp = new MachineTcp(one.Segment, Ours, _clock, (TcpSegment s) => Put(true, s));
                    tcp.Accept();
                }
                else
                {
                    tcp.Handle(one.Segment);
                }
            }
            machine.Tick();
            if (tcp is null)
            {
                continue;
            }
            tcp.Tick();
            byte[] read = tcp.Read(random.Next(1, 5000));
            arrived.AddRange(read);
            tcp.Used(read.Length);
            int more = Math.Min(Math.Min(tcp.Room, down.Length - written), random.Next(0, 5000));
            tcp.Write(down.AsSpan(written, more));
            written += more;
            if (written == down.Length && !finished)
            {
                finished = true;
                tcp.Finish();
            }
        }
        // What the outside has not taken yet is still there after the end.
        arrived.AddRange(tcp.Read(GatewayLimits.Waiting));
        Assert.True(tcp.PeerFinished);
        Assert.Equal(up, arrived);
        Assert.Equal(down, machine.Received);
        Assert.Equal(536, machine.PeerSize);
    }

    /// <summary>Nothing that arrives may throw or fill the memory.</summary>
    [Fact]
    public void Random_segments_do_no_harm()
    {
        Random random = new Random(5);
        for (int round = 0; round < 300; round++)
        {
            MachineTcp tcp = round % 3 == 0 ? Begin() : Open();
            for (int i = 0; i < 300; i++)
            {
                uint near = Theirs + 1 + (uint)random.Next(-3, 2000);
                uint sequence = random.Next(4) == 0 ? (uint)random.NextInt64(1L << 32) : near;
                uint acknowledged = random.Next(4) == 0 ? (uint)random.NextInt64(1L << 32) : Ours + (uint)random.Next(0, 2000);
                TcpFlags flags = (TcpFlags)random.Next(32) & (random.Next(20) == 0 ? (TcpFlags)31 : ~TcpFlags.Reset);
                tcp.Handle(new TcpSegment(1025, 80, sequence, acknowledged, flags, random.Next(65536), new byte[random.Next(3) == 0 ? random.Next(556) : 0]));
                switch (random.Next(8))
                {
                    case 0:
                        tcp.Write(new byte[Math.Min(tcp.Room, random.Next(3000))]);
                        break;
                    case 1:
                        tcp.Used(tcp.Read(random.Next(3000)).Length);
                        break;
                    case 2:
                        _clock.Now += TimeSpan.FromMilliseconds(random.Next(3000));
                        tcp.Tick();
                        break;
                    case 3 when random.Next(30) == 0:
                        tcp.Finish();
                        break;
                    case 4 when round % 3 == 0:
                        tcp.Accept();
                        break;
                }
                Assert.InRange(tcp.Room, 0, GatewayLimits.Waiting);
            }
            _sent.Clear();
        }
    }

    private MachineTcp Begin(int? size = 536, int window = 4288)
    {
        return new MachineTcp(Syn(size, window), Ours, _clock, _sent.Add);
    }

    private MachineTcp Open(int window = 4288, int? size = 536)
    {
        MachineTcp tcp = Begin(size, window);
        tcp.Accept();
        tcp.Handle(Segment(TcpFlags.Ack, 0, 0, window: window));
        Assert.True(tcp.IsOpen);
        _sent.Clear();
        return tcp;
    }

    private static TcpSegment Syn(int? size = 536, int window = 4288)
    {
        return new TcpSegment(1025, 80, Theirs, 0, TcpFlags.Syn, window, []) { SegmentSize = size };
    }

    /// <param name="at">Bytes of data the machine has sent before it.</param>
    /// <param name="acknowledged">Bytes of data it has got.</param>
    private static TcpSegment Segment(TcpFlags flags, uint at, uint acknowledged, string text = "", int window = 4288)
    {
        return Segment(flags, at, acknowledged, System.Text.Encoding.ASCII.GetBytes(text), window);
    }

    private static TcpSegment Segment(TcpFlags flags, uint at, uint acknowledged, byte[] data, int window = 4288)
    {
        return new TcpSegment(1025, 80, Theirs + 1 + at, Ours + 1 + acknowledged, flags, window, data);
    }

    private TcpSegment Take()
    {
        TcpSegment one = Assert.Single(_sent);
        _sent.Clear();
        return one;
    }

    private static (TcpFlags, uint, uint, int) State(TcpSegment segment)
    {
        return (segment.Flags, segment.Sequence, segment.Acknowledged, segment.Window);
    }

    private static (TcpFlags, uint, uint) Numbers(TcpSegment segment)
    {
        return (segment.Flags, segment.Sequence, segment.Acknowledged);
    }
}
