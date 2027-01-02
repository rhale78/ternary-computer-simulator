using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The header pins.h and the samples LIGHTS and PULSE.</summary>
public sealed class PinLibraryTests
{
    [Fact]
    public void Pins_h_reaches_single_pins_and_counters()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\P.EXE", """
            #include <stdio.h>
            #include <pins.h>
            int main(void) {
                printf("%d %d %d\n", pin_output(PIN_A(8)), pin_output(PIN_B(8)), pin_input(PIN_B(0)));
                pin_write(PIN_A(8), -1);
                pin_write(PIN_B(8), 1);
                printf("%d %d %d\n", pin_read(PIN_A(8)), pin_read(PIN_B(8)), pin_read(PIN_B(0)));
                printf("%d %d\n", PIN_TRIT(PIN_B(8)) == 129140163, PIN_TRIT(PIN_A(0)));
                printf("%d %d %d %d\n", pin_output(18), pin_write(-1, 0), pin_write(3, 2), pin_wait(18, 0));
                printf("%d\n", pin_wait(PIN_B(0), 30));
                printf("%d ", counter_start(0, cycles_in(20000), 0, COUNT_ONCE));
                printf("%d\n", counter_wait(0, -1));
                printf("%d\n", cycles_in(1500000) / cycles_in(1500) == 1000);
                counter_start(-1, 1000, 500, 0);
                counter_start(0, 50, 0, COUNT_ENDS);
                printf("%d ", counter_wait(0, -1));
                printf("%d %d\n", counter_read(-1) > 0, counter_stop(0) > 0);
                return 0;
            }
            """));
        system.Session.Computer.Header[9] = -1;
        Assert.Equal("0 0 0\n-1 1 -1\n1 1\n-13 -13 -13 -13\n0\n0 1\n1\n1 1 1\n", system.Run(@"T\P") + "\n");
    }

    [Fact]
    public void Lights_runs_and_obeys_its_buttons()
    {
        ShellSystem system = ShellSystem.Boot();
        Computer computer = system.Session.Computer;
        system.Session.Type("samples\\lights\n");
        system.Expect("B0");
        List<int> up = Steps(system, 5);
        Assert.All(up.Zip(up.Skip(1)), ((int Now, int Next) p) => Assert.Equal((p.Now + 1) % 9, p.Next));
        computer.Header[9] = -1;
        Steps(system, 1);
        List<int> down = Steps(system, 5);
        Assert.All(down.Zip(down.Skip(1)), ((int Now, int Next) p) => Assert.Equal((p.Now + 8) % 9, p.Next));

        long before = computer.Cpu.Cycles;
        Steps(system, 9);
        long slow = computer.Cpu.Cycles - before;
        computer.Header[10] = 1;
        Steps(system, 1);
        before = computer.Cpu.Cycles;
        Steps(system, 9);
        Assert.InRange(computer.Cpu.Cycles - before, slow / 3, slow * 9 / 10);
        system.Session.Type(" ");
        system.Expect("C:\\>");
        system.Session.RunFor(5_000_000);
        Assert.Equal(0, computer.Pins.State.Direction);
    }

    [Fact]
    public void Pulse_lets_a_counter_make_the_pulses_and_changes_their_width()
    {
        ShellSystem system = ShellSystem.Boot();
        CounterDevice counters = system.Session.Computer.Counters;
        system.Session.Type("samples\\pulse 200\n");
        HashSet<int> widths = [];
        Assert.True(system.Session.RunUntil((HeadlessSession _) =>
        {
            CounterState zero = counters.State.Zero;
            if (zero.Running)
            {
                widths.Add((zero.Reload - zero.Compare) * 27 / zero.Reload);
            }
            return widths.Count > 6;
        }, 200_000_000), $"{widths.Count} widths\n{system.Screen}");
        Assert.Equal(-9, counters.State.Plus.Source * 9);
        system.Session.Type(" ");
        Assert.True(system.Session.RunUntil((HeadlessSession _) => counters.State.Zero.Mode == 0 && counters.State.Plus.Mode == 0, 100_000_000), system.Screen);
    }

    /// <summary>The half adder of the lab, which the page joins with the pins: here the test is the circuit.</summary>
    [Fact]
    public void Truth_prints_the_table_of_a_circuit_at_the_pins()
    {
        ShellSystem system = ShellSystem.Boot();
        Computer computer = system.Session.Computer;
        system.Session.Type("cls\nsamples\\truth 2 2\n");
        Assert.True(system.Session.RunUntil((HeadlessSession _) =>
        {
            int levels = computer.Pins.Levels;
            int a = T3.GetTrit(levels, 0);
            int b = T3.GetTrit(levels, 1);
            int carry = (a + b) / 2;
            computer.Header[9] = a + b - (3 * carry);
            computer.Header[10] = carry;
            return system.Screen.TrimEnd().EndsWith(@"C:\>", StringComparison.Ordinal) && system.Screen.Contains("A1", StringComparison.Ordinal);
        }, 200_000_000), system.Screen);
        Assert.Contains(" A1  A0 | B1  B0\n  -   - |  -   +\n  -   0 |  0   -\n  -   + |  0   0\n  0   - |  0   -\n  0   0 |  0   0\n  0   + |  0   +\n  +   - |  0   0\n  +   0 |  0   +\n  +   + |  +   -\n", system.Screen);
    }

    /// <summary>Which of the lamps A0 to A8 shows +.</summary>
    private static int Head(ShellSystem system)
    {
        PinsDevice pins = system.Session.Computer.Pins;
        for (int i = 0; i < 9; i++)
        {
            if (Core.T3.GetTrit(pins.Wires, i) > 0 && Core.T3.GetTrit(pins.State.Direction, i) > 0)
            {
                return i;
            }
        }
        return -1;
    }

    private static List<int> Steps(ShellSystem system, int count)
    {
        List<int> places = [];
        for (int i = 0; i < count; i++)
        {
            int before = Head(system);
            Assert.True(system.Session.RunUntil((HeadlessSession _) => Head(system) is int now && now >= 0 && now != before, 30_000_000), system.Screen);
            places.Add(Head(system));
        }
        return places;
    }
}
