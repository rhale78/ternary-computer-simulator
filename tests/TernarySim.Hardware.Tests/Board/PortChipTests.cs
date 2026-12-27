using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The three small chips made of gates, each against the device model that the fast engine uses.</summary>
public sealed class PortChipTests
{
    /// <summary>A chip with its data bus, driven from outside while WRITE is +.</summary>
    private static CircuitSimulator Bench(ModuleDef chip, int width)
    {
        ModuleBuilder b = new ModuleBuilder(chip.Name + "Bench");
        Sig bus = b.Wire("bus", width);
        List<(string Port, Sig Value)> inputs = new List<(string Port, Sig Value)> { ("D", bus) };
        foreach (PortDef port in chip.Ports.Where((PortDef p) => p.Direction == PortDirection.In && p.Name is not ("CLK" or "RST")))
        {
            inputs.Add((port.Name, b.Input(port.Name, port.Width, port.Role, port.Binary)));
        }
        ModuleInstance part = b.Add(chip, "chip", inputs.ToArray());
        b.DriveBus("driver", bus, b.Input("DRIVE", 1, NetRole.Control, true), b.Input("VALUE", width));
        b.Output("BUS", bus);
        foreach (PortDef port in chip.Ports.Where((PortDef p) => p.Direction == PortDirection.Out))
        {
            b.Output(port.Name, part[port.Name], port.Role, port.Binary);
        }
        return new CircuitSimulator(Design.Elaborate(b.Build()));
    }

    /// <summary>The same chip twice on the board. What stands behind it goes to the processor when it has nothing to say itself.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_interrupt_controller_agrees_with_its_model(bool second)
    {
        CircuitSimulator chip = Bench(InterruptChip.Module.Value, 9);
        Computer computer = new Computer(new ComputerOptions());
        InterruptController model = second ? computer.MoreInterrupts : computer.Interrupts;
        int first = second ? 9 : 0;
        chip.Set("SECOND", second ? 1 : -1);
        Random random = new Random(3);
        chip.Set("REG", 0);
        int levels = 0;
        int requests = 0;
        for (int i = 0; i < 4000; i++)
        {
            int pulses = random.Next(3) == 0 ? 1 << random.Next(9) : 0;
            pulses &= ~0b1010;
            if (random.Next(20) == 0)
            {
                levels ^= random.Next(2) == 0 ? 0b10 : 0b1000;
            }
            int register = random.Next(3);
            int direction = random.Next(-1, 2);
            bool ready = random.Next(3) > 0;
            bool selected = random.Next(4) > 0;
            int value = random.Next(-T3.TryteMax, T3.TryteMax + 1);
            chip.Set("LINE", (2 * T3.FromPlanes((uint)(pulses | levels), 0)) - T3.TryteMax);
            chip.Set("REG", register);
            chip.Set("RW", direction);
            chip.Set("READY", ready ? 1 : -1);
            chip.Set("SELECT", selected ? 1 : -1);
            chip.Set("DRIVE", direction < 0 ? 1 : -1);
            chip.Set("VALUE", value);
            (bool behind, int behindVector) = (random.Next(2) == 0, random.Next(-40, 41));
            chip.Set("IRQ_IN", behind ? 1 : -1);
            chip.Set("VEC_IN", behindVector);
            chip.Settle();

            Assert.Equal(model.Irq || behind, chip.Get("IRQ") > 0);
            if (model.Irq || behind)
            {
                requests += model.Irq ? 1 : 0;
                Assert.Equal(model.Irq ? model.Vector : behindVector, chip.Get("VEC"));
            }
            if (direction > 0 && selected)
            {
                Assert.Equal(model.Read(register), chip.Get("BUS"));
            }
            Assert.False(chip.HasConflict);

            chip.Step();
            model.SetLevel(first + 1, (levels & 0b10) != 0);
            model.SetLevel(first + 3, (levels & 0b1000) != 0);
            if (direction < 0 && selected && ready)
            {
                model.Write(register, value);
            }
            for (int line = 0; line < 9; line++)
            {
                if ((pulses & (1 << line)) != 0)
                {
                    model.Pulse(first + line);
                }
            }
        }
        Assert.True(requests > 1000);
    }

    [Fact]
    public void The_timer_agrees_with_its_model()
    {
        CircuitSimulator chip = Bench(TimerChip.Module.Value, 18);
        Computer computer = new Computer(new ComputerOptions());
        TimerDevice model = computer.Timer;
        Random random = new Random(4);
        int ticks = 0;
        for (int i = 0; i < 20_000; i++)
        {
            int register = random.Next(3);
            int direction = random.Next(12) == 0 ? -1 : random.Next(2);
            bool selected = random.Next(4) > 0;
            int value = register == 2 ? (random.Next(3) == 0 ? 0 : random.Next(1, 5)) : random.Next(10) == 0 ? -random.Next(3) : random.Next(1, 30);
            chip.Set("REG", register);
            chip.Set("RW", direction);
            chip.Set("READY", 1);
            chip.Set("SELECT", selected ? 1 : -1);
            chip.Set("DRIVE", direction < 0 ? 1 : -1);
            chip.Set("VALUE", value);
            chip.Settle();
            if (direction > 0 && selected)
            {
                Assert.Equal(model.Read(register), chip.Get("BUS"));
            }
            bool tick = chip.Get("TICK") > 0;
            // The cycle that writes CONTROL does not count: it starts or stops the counter.
            bool controls = direction < 0 && selected && register == 2;
            Assert.Equal(model.CyclesUntilEvent == 1 && !controls, tick);
            chip.Step();
            model.Advance(controls ? 0 : 1);
            if (direction < 0 && selected)
            {
                model.Write(register, value);
            }
            Assert.Equal((computer.Interrupts.Pending & 1) != 0, tick);
            computer.Interrupts.Write(0, 1);
            ticks += tick ? 1 : 0;
        }
        Assert.True(ticks > 300, $"Only {ticks} ticks.");
    }

    [Fact]
    public void Every_port_wakes_exactly_its_own_device()
    {
        CircuitSimulator chip = new CircuitSimulator(Design.Elaborate(SystemController.Module.Value));
        foreach (int port in Enumerable.Range(-130, 400).Concat([9 + 243, 9 - 243, 18 + 19683, T3.WordMax, -T3.WordMax]))
        {
            foreach ((int space, int direction) in new[] { (-1, 1), (-1, -1), (-1, 0), (1, 1) })
            {
                chip.Set("A", port);
                chip.Set("SPACE", space);
                chip.Set("RW", direction);
                chip.Settle();
                foreach ((string name, int number) in SystemController.Devices)
                {
                    bool expected = space < 0 && direction != 0 && port >= (9 * number) - 4 && port <= (9 * number) + 4;
                    Assert.True(expected == chip.Get("SEL_" + name) > 0, $"{name} at port {port}");
                }
            }
        }
    }

    [Fact]
    public void Reset_ends_two_cycles_after_the_button()
    {
        CircuitSimulator chip = new CircuitSimulator(Design.Elaborate(SystemController.Module.Value));
        chip.Settle();
        Assert.Equal(1, chip.Get("RESET"));
        chip.Step();
        chip.Step();
        Assert.Equal(-1, chip.Get("RESET"));
        chip.Set("BUTTON", 1);
        chip.Step();
        Assert.Equal(1, chip.Get("RESET"));
        Assert.Equal(1, chip.Get("CFLUSH"));
        chip.Set("BUTTON", -1);
        chip.Step();
        Assert.Equal(1, chip.Get("RESET"));
        chip.Step();
        Assert.Equal(-1, chip.Get("RESET"));
        Assert.Equal(-1, chip.Get("CFLUSH"));
    }
}
