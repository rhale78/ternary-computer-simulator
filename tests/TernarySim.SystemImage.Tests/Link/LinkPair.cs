using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Link;

/// <summary>Two complete computers in memory with a cable between them.</summary>
internal sealed class LinkPair
{
    private const long Slice = 20_000;

    public LinkPair(ShellSystem left, ShellSystem right)
    {
        Left = left;
        Right = right;
        CableOf(left).Plug = SerialPlug.Cable;
        CableOf(right).Plug = SerialPlug.Cable;
    }

    public ShellSystem Left { get; }

    public ShellSystem Right { get; }

    /// <summary>Changes the twelve trits of a character on its way; null loses it.</summary>
    public Func<int, int?>? Disturb { get; set; }

    public long Carried { get; private set; }

    public static SerialCable CableOf(ShellSystem system)
    {
        return system.Session.Computer.Serial.Cable;
    }

    /// <summary>Lets both run side by side until the condition holds.</summary>
    public void RunUntil(Func<bool> condition, long maxCycles = 400_000_000)
    {
        for (long cycles = 0; !condition(); cycles += Slice)
        {
            Assert.True(cycles < maxCycles, $"It did not happen.\n--- left\n{Left.Screen}\n--- right\n{Right.Screen}");
            Left.Session.RunFor(Slice);
            Right.Session.RunFor(Slice);
            Carry();
        }
    }

    /// <summary>Brings over what both have sent. For who lets the two run himself.</summary>
    public void Carry()
    {
        Carry(Left, Right);
        Carry(Right, Left);
    }

    public void Expect(ShellSystem where, string text, long maxCycles = 400_000_000)
    {
        RunUntil(() => where.Screen.Contains(text, StringComparison.Ordinal), maxCycles);
    }

    private void Carry(ShellSystem from, ShellSystem to)
    {
        while (CableOf(from).TryTakeSent(out short tryte))
        {
            Carried++;
            int? frame = Disturb is null ? SerialCable.Frame(tryte) : Disturb(SerialCable.Frame(tryte));
            if (frame is int trits)
            {
                CableOf(to).ReceiveFrame(trits);
            }
        }
    }
}
