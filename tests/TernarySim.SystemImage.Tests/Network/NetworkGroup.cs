using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.SystemImage.Tests.Link;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>Several complete computers in memory with a switch between them. The first is station 1.</summary>
internal sealed class NetworkGroup
{
    /// <summary>Cycles that one runs before the next has its turn, so also how long a frame may wait before it arrives.</summary>
    public long Slice { get; set; } = 20_000;

    public NetworkGroup(params ShellSystem[] stations)
    {
        Stations = stations;
        for (int i = 0; i < stations.Length; i++)
        {
            CableOf(stations[i]).Station = i + 1;
        }
    }

    public ShellSystem[] Stations { get; }

    /// <summary>Changes a frame on its way (it gets its own copy); null loses it.</summary>
    public Func<short[], short[]?>? Disturb { get; set; }

    /// <summary>What becomes of a frame: nothing, one or several, also others that were held back before.</summary>
    public Func<short[], IEnumerable<short[]>>? Route { get; set; }

    /// <summary>What station 14 answers to a datagram that goes to it.</summary>
    public Func<Datagram, IEnumerable<Datagram>>? Gateway { get; set; }

    /// <summary>A serial cable between two of them, beside the network.</summary>
    public LinkPair? Serial { get; set; }

    public long Carried { get; private set; }

    public static NetworkCable CableOf(ShellSystem system)
    {
        return system.Session.Computer.Network.Cable;
    }

    /// <summary>Lets all run side by side until the condition holds.</summary>
    public void RunUntil(Func<bool> condition, long maxCycles = 400_000_000)
    {
        for (long cycles = 0; !condition(); cycles += Slice)
        {
            Assert.True(cycles < maxCycles, "It did not happen." + string.Concat(Stations.Select((ShellSystem s, int i) => $"\n--- station {i + 1}\n{s.Screen}")));
            foreach (ShellSystem system in Stations)
            {
                system.Session.RunFor(Slice);
            }
            Carry();
            Serial?.Carry();
        }
    }

    public void Expect(int station, string text, long maxCycles = 400_000_000)
    {
        RunUntil(() => Stations[station - 1].Screen.Contains(text, StringComparison.Ordinal), maxCycles);
    }

    /// <summary>Runs a command on one station while the others go on, and returns what it printed.</summary>
    public string Run(int station, string command, long maxCycles = 400_000_000)
    {
        ShellSystem system = Stations[station - 1];
        system.Session.Type("cls\n");
        RunUntil(() => system.Session.KeysWaiting == 0 && Lines(system) is [string only] && IsPrompt(only), maxCycles);
        system.Session.Type(command + "\n");
        RunUntil(() => system.Session.KeysWaiting == 0 && Lines(system) is [_, _, ..] lines && IsPrompt(lines[^1]), maxCycles);
        string[] all = Lines(system);
        return string.Join('\n', all[1..^1]);
    }

    private void Carry()
    {
        for (int from = 1; from <= Stations.Length; from++)
        {
            while (CableOf(Stations[from - 1]).TryTakeSent(out short[]? frame))
            {
                Carried++;
                Assert.Equal(from, frame[1]);
                if (frame[0] == 14 && Gateway is not null)
                {
                    foreach (Datagram answer in Gateway(Datagram.Parse(TernarySim.Core.Binary.Codings.FromPacked(frame[4..^1]))))
                    {
                        CableOf(Stations[from - 1]).Receive(InetWire.Frame(answer.ToBytes(), 14, from));
                    }
                }
                for (int to = 1; to <= Stations.Length; to++)
                {
                    if (to != from && (frame[0] == 0 || frame[0] == to))
                    {
                        short[]? copy = [.. frame];
                        copy = Disturb is null ? copy : Disturb(copy);
                        if (copy is not null)
                        {
                            foreach (short[] one in Route is null ? [copy] : Route(copy))
                            {
                                CableOf(Stations[one[0] == 0 ? to - 1 : one[0] - 1]).Receive(one);
                            }
                        }
                    }
                }
            }
        }
    }

    private static string[] Lines(ShellSystem system)
    {
        return system.Screen.TrimEnd('\n').Split('\n');
    }

    private static bool IsPrompt(string line)
    {
        return line.Length > 3 && line[1] == ':' && line[2] == '\\' && line[^1] == '>';
    }
}
