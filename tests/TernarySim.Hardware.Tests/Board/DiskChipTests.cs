using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>U12 in gates against the controller of the fast engine, and the row of chips that borrow the bus.</summary>
public sealed class DiskChipTests
{
    private const int To = 5000;

    /// <summary>What the processor gets between two bursts.</summary>
    private const int Pause = 81;

    /// <summary>With a sleeping processor every register of the chip has the same value in every cycle, from the order to the pulse.</summary>
    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(2, 1, 2)]
    [InlineData(2, 2, 2)]
    [InlineData(8, 2, 1)]
    [InlineData(2, 3, 2)]
    public void The_chip_goes_through_the_same_states_as_the_model(int waits, int command, int count)
    {
        int to = command == 3 ? 6 : To;
        Computer computer = Create(waits);
        Order(computer, command, 3, to, count);
        computer.Cpu.Halted = true;
        computer.Cpu.Flags = 1;
        Computer model = Create(waits);
        Order(model, command, 3, to, count);
        model.Cpu.Halted = true;
        GateEngine gates = new GateEngine(computer, new CpuOptions());
        gates.Load();
        bool isLent = false;
        int cycles = 0;
        for (; cycles < 9000 && (model.Disk.Status == DiskController.Busy || gates.ReadDevices().Disk.Status > 0); cycles++)
        {
            Assert.Equal(Plain(model.Disk.State), Plain(gates.ReadDevices().Disk));
            if (cycles % 40 == 39 && !model.Disk.State.Wants)
            {
                // Over to the computer object and back, in all parts of a pause.
                Assert.True(gates.Store());
                Assert.Equal(Plain(model.Disk.State), Plain(computer.Disk.State));
                gates.Load();
            }
            bool wants = model.Disk.State.Wants;
            bool owns = model.Disk.State.Owns;
            isLent = wants;
            model.IsLent = isLent;
            if (wants && !owns)
            {
                model.Advance(1);
                model.GrantBus();
            }
            else
            {
                model.Advance(1);
            }
            Assert.Equal(StopReason.Budget, gates.StepCycle());
            Assert.False(gates.Simulator.HasConflict);
        }
        // 2027-01-01: without a pause between the nine bursts, because the processor sleeps. 81 cycles before each sector stay.
        Assert.Equal(command == 3 ? (729 * count) + 1 : (count * (Pause + 1 + (243 * (1 + waits)))) + 1, cycles);
        Assert.Equal(Plain(model.Disk.State), Plain(gates.ReadDevices().Disk));
        Assert.Equal(1 << InterruptController.DiskLine, gates.ReadDevices().Pending);
        Assert.True(gates.Store());
        Assert.True(computer.Memory.Ram.AsSpan().SequenceEqual(model.Memory.Ram));
        Assert.True(((TestDisk)computer.Disk.Store!).Content.SequenceEqual(((TestDisk)model.Disk.Store!).Content));
    }

    /// <summary>The same promise as BusTransferTests keeps for the fast engine. The program was in a quarter of the cycles before 2026-12-26.</summary>
    [Fact]
    public void A_program_keeps_at_least_half_of_its_speed_while_the_disk_works()
    {
        int Count(bool isDiskBusy)
        {
            Computer computer = Create(2);
            TestMemory image = new TestMemory();
            ProgramWriter w = new ProgramWriter(image);
            w.Mov(Reg.B, 0).Label("top").I(Op.Add, Reg.B, Reg.B, 1).To("top");
            w.Finish();
            Lockstep.Image(image)(computer.Memory);
            if (isDiskBusy)
            {
                Order(computer, 1, 0, To, 5);
            }
            GateEngine gates = new GateEngine(computer, new CpuOptions());
            gates.Run(4000);
            Assert.Equal(isDiskBusy, gates.ReadDevices().Disk.Status > 0);
            Assert.True(gates.Store());
            return computer.Cpu.Registers[(int)Reg.B + 4];
        }
        int alone = Count(false);
        int beside = Count(true);
        Assert.True(alone > 200 && beside * 2 >= alone, $"{beside} of {alone} rounds, {100 * beside / alone} %");
    }

    /// <summary>Every reason to refuse, and the last order that is still right beside each of them.</summary>
    [Fact]
    public void The_checks_are_those_of_the_model()
    {
        int upper = MemorySystem.UpperMin;
        int[] sectors = [0, 1, 7, 8, 9, -1, -5, T3.WordMax, T3.WordMax - 2, -T3.WordMax];
        int[] counts = [1, 2, 8, 9, 0, -1, 265_720, 265_721, 531_441, T3.WordMax, -T3.WordMax];
        int[] addresses =
        [
            0, -364, -365, -363, 364, 365, -MemorySystem.RamMax, -MemorySystem.RamMax - 1, MemorySystem.RamMax - 728, MemorySystem.RamMax - 727, MemorySystem.RamMax - 1457, MemorySystem.RamMax,
            upper, upper - 1, MemorySystem.UpperMax - 728, MemorySystem.UpperMax - 727, MemorySystem.UpperMax - 1457, T3.WordMax, T3.WordMax - 800, -T3.WordMax, MemorySystem.VramCentre, MemorySystem.RomCentre,
        ];
        int[] commands = [1, 2, 0, -1, 3, 4, 5, 10, -8, 1 + 19_683, 2 - 129_140_163, T3.WordMax];
        List<(int Command, int Sector, int Address, int Count)> orders = [.. commands.Select((int c) => (c, 1, To, 1))];
        orders.AddRange(from s in sectors from c in counts select (1 + (Math.Abs(s) & 1), s, To, c));
        orders.AddRange(from a in addresses from c in counts select (1, 0, a, c));
        orders.AddRange(from s in sectors from a in sectors from c in new[] { 1, 2, 4, 8, 0, -1, 265_720 } select (3, s, a, c));
        orders.AddRange(from s in Enumerable.Range(0, 9) from a in Enumerable.Range(0, 9) from c in Enumerable.Range(1, 5) select (3, s, a, c));
        Random random = new Random(4);
        for (int i = 0; i < 150; i++)
        {
            int edge = addresses[random.Next(addresses.Length)] + random.Next(-1500, 1500);
            orders.Add((random.Next(1, 3), random.Next(-1, 9), T3.Wrap18(edge), random.Next(1, 4)));
        }
        CircuitSimulator order = new CircuitSimulator(Design.Elaborate((ModuleDef)Board.Elaborate(new CpuOptions()).Find("u12/order").Cell));
        int started = 0;
        int copies = 0;
        foreach ((int command, int sector, int address, int count) in orders)
        {
            Computer model = Create(0);
            Order(model, command, sector, address, count);
            foreach ((string port, int value) in new[] { ("D", command), ("WRITE", 1), ("PRESENT", 1), ("SIZE", 8), ("SECTOR", sector), ("ADDRESS", address), ("COUNT", count), ("RST", -1) })
            {
                order.Set(port, value);
            }
            order.Settle();
            Assert.Equal(order.Get("START"), -order.Get("REFUSED"));
            bool possible = order.Get("START") > 0;
            Assert.True(possible == (model.Disk.Status == DiskController.Busy), $"command {command} sector {sector} address {address} count {count}: on gates {possible}, status {model.Disk.Status}");
            started += possible ? 1 : 0;
            copies += possible && command == 3 ? 1 : 0;
        }
        Assert.True(copies > 50);
        Assert.InRange(started, 30, orders.Count - 100);
    }

    /// <summary>Without a disk STATUS is -2, and an order gives nothing but a pulse.</summary>
    [Fact]
    public void An_empty_drive_says_so()
    {
        Computer computer = Create(1, hasDisk: false);
        GateEngine gates = new GateEngine(computer, new CpuOptions());
        TestMemory image = new TestMemory();
        ProgramWriter w = Orders(image, 1, 0, To, 1);
        w.I(Op.In, Reg.C, Reg.A, 58).I(Op.In, Reg.D, Reg.A, 53).I(Op.In, Reg.E, Reg.A, 9).Halt();
        w.Finish();
        Lockstep.Image(image)(computer.Memory);
        Assert.Equal(StopReason.Halted, gates.Run(3000));
        Assert.True(gates.Store());
        Assert.Equal((-2, 0, 9), (computer.Cpu.Registers[(int)Reg.C + 4], computer.Cpu.Registers[(int)Reg.D + 4], computer.Cpu.Registers[(int)Reg.E + 4]));
        Assert.Equal(0, computer.Disk.State.Status);
    }

    /// <summary>All three chips have something to do at the same moment, and the debug connector asks now and then.</summary>
    [Fact]
    public void Four_that_want_the_bus_never_meet_on_it()
    {
        Computer computer = Create(2);
        computer.Network.Cable.Station = 1;
        computer.Advance(5);
        computer.WritePort(-8, 20_000);
        computer.WritePort(-7, 21_000);
        computer.WritePort(-6, 900);
        computer.WritePort(-9, 1);
        computer.WritePort(109, 20_000);
        computer.WritePort(110, 363);
        computer.WritePort(108, 1);
        Order(computer, 1, 0, To, 2);
        computer.Cpu.Halted = true;
        GateEngine gates = new GateEngine(computer, new CpuOptions());
        gates.Load();
        ICircuitSimulator board = gates.Simulator;
        Random random = new Random(3);
        int[] owned = new int[4];
        List<int> order = [];
        for (int cycle = 0; cycle < 12_000; cycle++)
        {
            if (random.Next(150) == 0)
            {
                board.Set("STOP", board.Get("STOP") > 0 ? -1 : 1);
                board.Settle();
            }
            BoardDevices now = gates.ReadDevices();
            bool[] owners = [board.Get("STOPPED") > 0, now.Disk.Owns, now.Copy.Owns, now.Mover.Owns];
            Assert.True(owners.Count((bool o) => o) <= 1, $"cycle {cycle}: {string.Join(' ', owners)}");
            Assert.False(board.HasConflict);
            int owner = Array.IndexOf(owners, true);
            if (owner >= 0)
            {
                owned[owner]++;
                if (order.Count == 0 || order[^1] != owner)
                {
                    order.Add(owner);
                }
            }
            board.Step();
        }
        BoardDevices end = gates.ReadDevices();
        Assert.Equal((0, 0, 0), (end.Disk.Status, end.Copy.Direction, end.Mover.Status));
        Assert.True(owned[0] > 1000 && owned[1] >= 18 * 81 && owned[2] >= 121 * 3, string.Join(' ', owned));
        Assert.True(computer.Memory.Ram.AsSpan(MemorySystem.RamMax + To, 1458).SequenceEqual(((TestDisk)computer.Disk.Store!).Content[..1458]));
        Assert.True(computer.Memory.Ram.AsSpan(MemorySystem.RamMax + 20_000, 900).SequenceEqual(computer.Memory.Ram.AsSpan(MemorySystem.RamMax + 21_000, 900)));
        Assert.Contains(1, order);
        Assert.Contains(3, order);
    }

    /// <summary>SWP reads and writes with nobody in between, or a lock made with it would not hold. All four that can borrow the bus try.</summary>
    [Fact]
    public void Nobody_gets_the_bus_between_the_two_halves_of_an_exchange()
    {
        const int Cell = 700;
        Computer computer = Create(2);
        computer.Network.Cable.Station = 1;
        computer.Advance(5);
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.Mov(Reg.X, Cell).Mov(Reg.A, 7).Label("top").R(Op.Swp, Reg.A, Reg.X).I(Op.Add, Reg.A, Reg.A, 1).R(Op.Swp, Reg.B, Reg.X).To("top");
        w.Finish();
        Lockstep.Image(image)(computer.Memory);
        computer.WritePort(-8, 20_000);
        computer.WritePort(-7, 21_000);
        computer.WritePort(-6, 900);
        computer.WritePort(-9, 1);
        computer.WritePort(109, 20_000);
        computer.WritePort(110, 363);
        computer.WritePort(108, 1);
        Order(computer, 1, 0, To, 2);
        GateEngine gates = new GateEngine(computer, new CpuOptions());
        gates.Load();
        ICircuitSimulator board = gates.Simulator;
        InstanceNode u1 = gates.Design.Find("u1");
        int[] address = u1.PortNets("A").ToArray();
        int[] direction = u1.PortNets("RW").ToArray();
        Random random = new Random(3);
        int[] owned = new int[4];
        bool isOpen = false;
        int exchanges = 0;
        for (int cycle = 0; cycle < 9000; cycle++)
        {
            if (random.Next(40) == 0)
            {
                board.Set("STOP", board.Get("STOP") > 0 ? -1 : 1);
                board.Settle();
            }
            BoardDevices now = gates.ReadDevices();
            int owner = Array.IndexOf([board.Get("STOPPED") > 0, now.Disk.Owns, now.Copy.Owns, now.Mover.Owns], true);
            if (owner >= 0)
            {
                owned[owner]++;
                Assert.False(isOpen, $"cycle {cycle}: {owner} has the bus in the middle of an exchange.");
            }
            else if (board.Read(address) == Cell)
            {
                exchanges += isOpen && board.Read(direction) < 0 ? 1 : 0;
                isOpen = board.Read(direction) > 0;
            }
            board.Step();
        }
        Assert.True(exchanges > 200, $"Only {exchanges} exchanges.");
        Assert.True(owned.All((int cycles) => cycles > 100), string.Join(' ', owned));
    }

    [Fact]
    public void The_switches_in_the_circuit_do_the_same_as_the_gates()
    {
        Computer[] computers = [Create(0), Create(0)];
        foreach (Computer computer in computers)
        {
            Order(computer, 1, 2, To, 1);
            computer.Cpu.Halted = true;
        }
        GateEngine[] engines = [new GateEngine(computers[0], new CpuOptions()), new GateEngine(computers[1], new CpuOptions(), CircuitLevel.Transistors)];
        for (int cycle = 0; cycle < 204; cycle++)
        {
            foreach (GateEngine engine in engines)
            {
                engine.StepCycle();
                Assert.False(engine.Simulator.HasConflict, $"cycle {cycle}, {engine.Level}");
            }
            Assert.Equal(Plain(engines[0].ReadDevices().Disk), Plain(engines[1].ReadDevices().Disk));
        }
        // The fifth burst: the processor sleeps, so there was no pause since the first one.
        Assert.Equal(To + 366, engines[0].ReadDevices().Disk.Address);
        Assert.True(computers[0].Memory.Ram.AsSpan().SequenceEqual(computers[1].Memory.Ram));
    }

    [Theory]
    [InlineData("u12")]
    [InlineData("u16")]
    [InlineData("u11")]
    [InlineData("u14")]
    public void Every_module_is_small_enough_to_look_at(string chip)
    {
        if (Board.Elaborate(new CpuOptions()).Find(chip).Cell is not ModuleDef top)
        {
            Assert.Fail($"{chip} is not made of gates.");
            return;
        }
        Queue<ModuleDef> pending = new Queue<ModuleDef>([top]);
        HashSet<string> seen = new HashSet<string>();
        while (pending.TryDequeue(out ModuleDef? module))
        {
            if (module.VectorOf is not null || !seen.Add(module.Name))
            {
                continue;
            }
            Assert.True(module.Instances.Count is >= 3 and <= 40 || module.Name.StartsWith("Word", StringComparison.Ordinal), $"{module.Name} has {module.Instances.Count} parts.");
            Assert.True(module.Doc.Length > 100, $"{module.Name} explains too little.");
            foreach (ModuleDef part in module.Instances.Select((InstanceDef i) => i.Cell).OfType<ModuleDef>())
            {
                pending.Enqueue(part);
            }
        }
        Assert.True(seen.Count > 5);
    }

    private static DiskState Plain(DiskState state)
    {
        return state with { Buffer = [], HasFailed = false };
    }

    private static ProgramWriter Orders(TestMemory image, int command, int sector, int address, int count)
    {
        ProgramWriter w = new ProgramWriter(image);
        foreach ((int port, int value) in new[] { (55, sector), (56, address), (57, count), (54, command) })
        {
            w.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
        }
        return w;
    }

    private static void Order(Computer computer, int command, int sector, int address, int count)
    {
        computer.WritePort(55, sector);
        computer.WritePort(56, address);
        computer.WritePort(57, count);
        computer.WritePort(54, command);
    }

    private static Computer Create(int waits, bool hasDisk = true)
    {
        Computer computer = new Computer(new ComputerOptions
        {
            Time = new FixedTime(),
            WaitStates = waits,
            Switches = 121,
            Disk = hasDisk ? new TestDisk(8, 5) : null,
        });
        Random random = new Random(9);
        for (int i = 0; i < 3000; i++)
        {
            computer.Memory.WriteTryte(To + i, random.Next(-T3.TryteMax, T3.TryteMax + 1));
            computer.Memory.WriteTryte(20_000 + i, random.Next(-T3.TryteMax, T3.TryteMax + 1));
        }
        return computer;
    }
}
