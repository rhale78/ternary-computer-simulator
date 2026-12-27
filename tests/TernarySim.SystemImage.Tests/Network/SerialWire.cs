using TernarySim.Core.Binary;
using TernarySim.Machine;
using TernarySim.SystemImage.Tests.Link;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>One computer with TCP/IP on its serial line. The far end is the test, which can say anything (docs/spec/13-internet.md, "Over the serial line").</summary>
internal sealed class SerialWire
{
    public const short Mark = 17_000 - 19_683;
    public const short Hello = 17_001 - 19_683;

    private readonly List<short> _frame = [];

    public SerialWire(ShellSystem system)
    {
        System = system;
        Cable.Plug = SerialPlug.Cable;
        system.Session.Type("ipconfig /serial on\n");
    }

    public ShellSystem System { get; }

    /// <summary>Every hello of the machine is answered, but only while somebody reads its frames.</summary>
    public bool KeepUp { get; set; }

    public SerialCable Cable => LinkPair.CableOf(System);

    /// <summary>The number of the other side here is 5 seconds and lot 77. With more seconds than the machine we are side 1.</summary>
    public static SerialWire Connected(ShellSystem system)
    {
        SerialWire wire = new(system);
        short[] hello = wire.NextHello();
        wire.SayHello(5000, 77, hello[1], hello[2]);
        short[] answer = wire.NextHello();
        Assert.Equal((5000, 77), (answer[3], answer[4]));
        wire.SayHello(5000, 77, answer[1], answer[2]);           // from now on its number of seconds stands still
        system.Session.RunFor(500_000);
        wire.KeepUp = true;
        return wire;
    }

    public static short[] HelloFrame(int seconds, int lot, int heardSeconds, int heardLot)
    {
        return [Hello, (short)seconds, (short)lot, (short)heardSeconds, (short)heardLot, (short)((seconds + lot + heardSeconds + heardLot) % 6561)];
    }

    public void Raw(params short[] trytes)
    {
        foreach (short tryte in trytes)
        {
            Assert.True(Cable.Receive(tryte));
        }
    }

    public void Send(params short[] frame)
    {
        Raw([Mark, .. frame, Mark]);
    }

    public void Send(Datagram datagram)
    {
        Send(Codings.ToPacked(datagram.ToBytes()));
    }

    public void SayHello(int seconds, int lot, int heardSeconds, int heardLot)
    {
        Send(HelloFrame(seconds, lot, heardSeconds, heardLot));
    }

    /// <summary>The next frame of the machine, or null.</summary>
    public short[]? TryFrame(long cycles)
    {
        for (long gone = 0; gone <= cycles; gone += 20_000)
        {
            while (Cable.TryTakeSent(out short tryte))
            {
                if (tryte != Mark)
                {
                    _frame.Add(tryte);
                }
                else if (_frame.Count > 0)
                {
                    short[] frame = [.. _frame];
                    _frame.Clear();
                    if (KeepUp && frame[0] == Hello)
                    {
                        SayHello(5000, 77, frame[1], frame[2]);
                    }
                    return frame;
                }
            }
            System.Session.RunFor(20_000);
        }
        return null;
    }

    public short[] NextHello(long cycles = 40_000_000)
    {
        while (TryFrame(cycles) is short[] frame)
        {
            if (frame[0] == Hello)
            {
                Assert.Equal(HelloFrame(frame[1], frame[2], frame[3], frame[4]), frame);
                return frame;
            }
        }
        throw new InvalidOperationException("No hello came.\n" + System.Screen);
    }

    /// <summary>The next datagram; hellos in between are passed over.</summary>
    public Datagram? TryReceive(long cycles = 4_000_000)
    {
        long end = System.Session.Computer.Cpu.Cycles + cycles;
        while (System.Session.Computer.Cpu.Cycles < end)
        {
            if (TryFrame(100_000) is short[] frame && frame[0] != Hello)
            {
                return Datagram.Parse(Codings.FromPacked(frame));
            }
        }
        return null;
    }

    public void AssertAlive()
    {
        while (TryReceive(2_000_000) is not null)
        {
        }
        Send(Datagram.Icmp("10.18.1.1", "10.18.1.2", 8, 0, 77, 78, [1, 2, 3]));
        Datagram? answer = TryReceive(10_000_000);
        Assert.True(answer is not null, System.Screen);
        Assert.Equal((1, "10.18.1.2", "10.18.1.1", 0), (answer.Protocol, answer.From, answer.To, (int)answer.Body[0]));
    }
}
