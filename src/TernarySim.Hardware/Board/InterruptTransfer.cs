using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>Sets the interrupt controller and the timer of the computer object to given values, through the same ports a program would use.</summary>
internal static class InterruptTransfer
{
    /// <summary>Forgets one latched line. A line whose device still asserts it stays latched.</summary>
    public static void Withdraw(InterruptController controller, int line)
    {
        controller.Write(0, T3.Pow3(line - controller.First));
    }

    /// <param name="controller">U9 or U24.</param>
    /// <param name="pending">Bit i for the line i of this chip.</param>
    /// <param name="enabled">Bit i for the line i of this chip.</param>
    public static void Restore(InterruptController controller, int pending, int enabled)
    {
        controller.Write(0, T3.TryteMax);
        for (int line = 0; line < InterruptChip.Lines; line++)
        {
            if ((pending & (1 << line)) != 0)
            {
                controller.Pulse(controller.First + line);
            }
        }
        controller.Write(1, T3.FromPlanes((uint)enabled, 0));
    }

    public static void Restore(TimerDevice timer, int count, int reload, bool running)
    {
        // Starting the timer copies RELOAD into COUNT, so COUNT goes in first by that way.
        timer.Write(1, count);
        timer.Write(2, 1);
        timer.Write(1, reload);
        if (!running)
        {
            timer.Write(2, 0);
        }
    }
}
