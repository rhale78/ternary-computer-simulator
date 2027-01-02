using System.Text.Json;
using TernarySim.Machine;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>The devices block: complete, of the same moment as the nets, and without any effect on what a program will read.</summary>
public sealed class DevicesTests
{
    private const string Idle = "here: JMP here";

    [Fact]
    public void Looking_takes_no_key_and_clears_no_flag()
    {
        using HostBench bench = new HostBench();
        ClientSession client = bench.Connect("devices");
        Start(bench, client, Idle);
        // The first frame was built before anybody pressed a key.
        client.TakeFrame();
        bench.Computer.Keyboard.Press(30, 'a', shift: true);
        bench.Computer.Keyboard.Press(48, 'b');
        bench.Computer.Mouse.Update(5, 6, 15, 39, 1, 2);
        JsonElement first = Next(bench, client);
        for (int i = 0; i < 5; i++)
        {
            bench.Pass(100);
            client.TakeFrame();
        }
        Assert.Equal(2, first.GetProperty("keyboard").GetProperty("waiting").GetInt32());
        Assert.Equal(2, bench.Computer.Keyboard.Count);
        int next = first.GetProperty("keyboard").GetProperty("next").GetInt32();
        Assert.Equal(next, bench.Computer.Keyboard.Read(0));
        JsonElement mouse = first.GetProperty("mouse");
        Assert.Equal([5, 6, 15, 39, 1, 2, 1], new[] { "column", "row", "x", "y", "buttons", "wheel", "events" }.Select((string n) => mouse.GetProperty(n).GetInt32()));
        Assert.Equal(2, bench.Computer.Mouse.Read(3));
        Assert.Equal(1, bench.Computer.Mouse.Read(4));
    }

    [Fact]
    public void Every_list_has_the_right_length()
    {
        using HostBench bench = new HostBench();
        ClientSession client = bench.Connect("devices");
        Start(bench, client, Idle);
        JsonElement devices = Next(bench, client);
        Assert.Equal(3, devices.GetProperty("counters").GetProperty("list").GetArrayLength());
        Assert.Equal(2, devices.GetProperty("pins").GetProperty("banks").GetArrayLength());
        Assert.Equal(21, devices.GetProperty("pins").GetProperty("outside").GetArrayLength());
        Assert.Equal(27, devices.GetProperty("video").GetProperty("palette").GetArrayLength());
        Assert.Equal(3, devices.GetProperty("sound").GetProperty("voices").GetArrayLength());
        Assert.Equal(3, devices.GetProperty("network").GetProperty("lengths").GetArrayLength());
    }

    /// <summary>The nets of U8, the block and the rules of the beam say the same, and stepping moves it.</summary>
    [Fact]
    public void The_beam_is_the_one_on_the_monitor_wires_of_the_same_cycle()
    {
        using HostBench bench = new HostBench(withBoard: true);
        ClientSession client = bench.Connect("devices");
        bench.Send(client, new ClientMessage { T = "watch", Items = [new WatchItem(1, "u8", "nets")] });
        // Every colour is written into the first lines of a graphics picture.
        Start(bench, client, "MOV A, 1\nOUT 45, A\nMOV X, 1594323\nhere: ADD B, 1000\nST [X]+, B\nJMP here");
        bench.Send(client, new ClientMessage { T = "pause" });
        bench.Send(client, new ClientMessage { T = "step", Unit = "instruction", Count = 1 });
        HashSet<double> places = new HashSet<double>();
        // The first frame was built before the program began.
        bench.Pass(40);
        client.TakeFrame();
        for (int i = 0; i < 40; i++)
        {
            bench.Send(client, new ClientMessage { T = "step", Unit = "cycle", Count = 1 });
            bench.Pass(40);
            JsonElement? block = HostBench.Json(Parse(client.TakeFrame()), Block.Devices);
            if (block is JsonElement devices)
            {
                TernarySim.Circuits.ICircuitSimulator nets = bench.Circuit!.Simulator;
                JsonElement beam = devices.GetProperty("video").GetProperty("beam");
                BeamMoment now = VideoBeam.At(bench.Computer.Video, bench.Computer.Memory, bench.Computer.Cpu.Cycles);
                Assert.Equal((now.Line, now.Along), (beam.GetProperty("line").GetInt32(), beam.GetProperty("along").GetDouble()));
                foreach ((string name, string port) in new[] { ("red", "RED"), ("green", "GREEN"), ("blue", "BLUE"), ("sync", "SYNC") })
                {
                    Assert.Equal(nets.Read(nets.Design.Find("u8").PortNets(port)), beam.GetProperty(name).GetInt32());
                }
                places.Add(now.Line + now.Along);
            }
        }
        Assert.True(places.Count > 20, $"{places.Count} places");
    }

    [Fact]
    public void Nobody_who_did_not_ask_gets_the_block_and_nothing_is_sent_twice()
    {
        using HostBench bench = new HostBench();
        ClientSession other = bench.Connect("cpu");
        ClientSession client = bench.Connect("devices");
        Start(bench, client, Idle);
        bench.Send(client, new ClientMessage { T = "pause" });
        Next(bench, client);
        int more = 0;
        for (int i = 0; i < 40; i++)
        {
            bench.Pass(20);
            more += HostBench.Json(Parse(client.TakeFrame()), Block.Devices) is null ? 0 : 1;
            Assert.Null(HostBench.Json(Parse(other.TakeFrame()), Block.Devices));
        }
        Assert.True(more <= 1, $"{more} blocks while nothing happened.");
    }

    [Fact]
    public void On_the_circuits_timer_and_interrupts_come_from_the_nets_of_the_same_cycle()
    {
        using HostBench bench = new HostBench(withBoard: true);
        ClientSession client = bench.Connect("devices");
        bench.Send(client, new ClientMessage { T = "watch", Items = [new WatchItem(1, "u10", "nets")] });
        Start(bench, client, "MOV A, 500\nOUT 19, A\nMOV A, 1\nOUT 20, A\nMOV A, 4\nOUT 10, A\nhere: JMP here");
        bench.Send(client, new ClientMessage { T = "pause" });
        bench.Send(client, new ClientMessage { T = "step", Unit = "instruction", Count = 1 });
        for (int i = 0; i < 60; i++)
        {
            bench.Send(client, new ClientMessage { T = "step", Unit = "cycle", Count = 1 });
            bench.Pass(40);
            JsonElement? block = HostBench.Json(Parse(client.TakeFrame()), Block.Devices);
            if (block is JsonElement devices)
            {
                TernarySim.Circuits.ICircuitSimulator nets = bench.Circuit!.Simulator;
                JsonElement timer = devices.GetProperty("timer");
                Assert.Equal(nets.ReadRegister("u10/count"), timer.GetProperty("count").GetInt32());
                Assert.Equal(nets.ReadRegister("u10/reload"), timer.GetProperty("reload").GetInt32());
                Assert.Equal(nets.ReadRegister("u10/running") > 0, timer.GetProperty("running").GetBoolean());
            }
        }
        JsonElement last = Now(bench);
        Assert.True(last.GetProperty("timer").GetProperty("running").GetBoolean());
        Assert.InRange(last.GetProperty("timer").GetProperty("count").GetInt32(), 1, 499);
        Assert.Equal(4, last.GetProperty("interrupts").GetProperty("enable").GetInt32());
    }

    /// <summary>The address in the host bridge is a register of the circuit too. The computer object hears of it only when a request runs.</summary>
    [Fact]
    public void On_the_circuits_the_address_of_a_request_comes_from_the_chip()
    {
        using HostBench bench = new HostBench(withBoard: true);
        ClientSession client = bench.Connect("devices");
        bench.Send(client, new ClientMessage { T = "watch", Items = [new WatchItem(1, "u13", "nets")] });
        Start(bench, client, "MOV A, 1234\nOUT 64, A\nhere: JMP here");
        bench.Send(client, new ClientMessage { T = "pause" });
        bench.Send(client, new ClientMessage { T = "step", Unit = "instruction", Count = 1 });
        for (int i = 0; i < 60; i++)
        {
            bench.Send(client, new ClientMessage { T = "step", Unit = "cycle", Count = 1 });
            bench.Pass(40);
        }
        Assert.Equal(1234, bench.Circuit!.Simulator.ReadRegister("u13/request"));
        Assert.Equal(1234, Now(bench).GetProperty("host").GetProperty("requestAddress").GetInt32());
    }

    /// <summary>A switch on the header reaches the program, the circuits and the block, also while the machine stands still.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_message_pins_sets_the_levels_outside(bool withBoard)
    {
        using HostBench bench = new HostBench(withBoard);
        ClientSession client = bench.Connect("devices");
        if (withBoard)
        {
            bench.Send(client, new ClientMessage { T = "watch", Items = [new WatchItem(1, "u18", "nets")] });
        }
        // A8 is an output at -, counter 1 counts edges and will end after 30 of them.
        Start(bench, client, "MOV A, 6561\nOUT 1, A\nNEG A\nOUT 0, A\nMOV A, 1\nOUT 117, A\nMOV A, 30\nOUT 119, A\nMOV A, 20\nOUT 120, A\nMOV A, 10\nOUT 121, A\nhere: IN C, 0\nJMP here");
        bench.Pass(200);
        int?[] levels = new int?[21];
        levels[0] = 1;
        levels[2] = -1;
        levels[8] = 1;
        levels[9] = -1;
        levels[20] = 1;
        bench.Send(client, new ClientMessage { T = "pins", Levels = levels });
        bench.Pass(200);
        bench.Send(client, new ClientMessage { T = "pause" });
        bench.Send(client, new ClientMessage { T = "step", Unit = "instruction", Count = 1 });
        bench.Pass(40);
        JsonElement devices = Now(bench);
        JsonElement pins = devices.GetProperty("pins");
        JsonElement bank = pins.GetProperty("banks")[0];
        Assert.Equal(1 - 9 - 6561, bank.GetProperty("levels").GetInt32());
        Assert.Equal((-6561, 6561), (bank.GetProperty("latch").GetInt32(), bank.GetProperty("direction").GetInt32()));
        // Pin 8 may have been an input for a moment longer.
        Assert.Equal(1 - 9, TernarySim.Core.T3.Mask(bank.GetProperty("changed").GetInt32(), 3280));
        Assert.Equal(-1, pins.GetProperty("banks")[1].GetProperty("levels").GetInt32());
        Assert.Equal(levels, pins.GetProperty("outside").EnumerateArray().Select((JsonElement e) => e.ValueKind == JsonValueKind.Null ? (int?)null : e.GetInt32()));
        JsonElement counter = devices.GetProperty("counters").GetProperty("list")[2];
        Assert.Equal((29, 30, 20, 10, 1, 1), (counter.GetProperty("count").GetInt32(), counter.GetProperty("reload").GetInt32(), counter.GetProperty("compare").GetInt32(),
            counter.GetProperty("mode").GetInt32(), counter.GetProperty("out").GetInt32(), counter.GetProperty("in").GetInt32()));
        Assert.Equal(1 - 9 - 6561, bench.Computer.Cpu.Registers[(int)TernarySim.Isa.Reg.C + 4]);

        levels[0] = null;
        bench.Send(client, new ClientMessage { T = "pins", Levels = levels });
        bench.Pass(40);
        Assert.Equal(-9 - 6561, Now(bench).GetProperty("pins").GetProperty("banks")[0].GetProperty("levels").GetInt32());
        if (withBoard)
        {
            TernarySim.Circuits.ICircuitSimulator nets = bench.Circuit!.Simulator;
            Assert.Equal(-9 - 6561, nets.Read(nets.Design.Find("u18").PortNets("A")));
        }
    }

    /// <summary>The page makes the sound itself. After a pause, and for a page that comes late, a note goes on where it is and does not begin anew.</summary>
    [Fact]
    public void A_note_that_dies_away_goes_on_after_a_pause()
    {
        using HostBench bench = new HostBench(false);
        ClientSession client = bench.Connect("status");
        // A step in 2,187 cycles, at 1 kHz more than two seconds. So the time is helped along.
        Start(bench, client, "MOV A, 440\nOUT 82, A\nMOV A, -172187005\nOUT 80, A\nhere: JMP here");
        JsonElement Voice(ClientSession who) => bench.StatusAfter(who, 200).GetProperty("voices")[1];
        JsonElement begun = Voice(client);
        Assert.Equal((440, 13), (begun.GetProperty("frequency").GetInt32(), begun.GetProperty("volume").GetInt32()));
        bench.Computer.Sound.Advance(3 * 2187);
        bench.Send(client, new ClientMessage { T = "pause" });
        Assert.Equal(0, Voice(client).GetProperty("frequency").GetInt32());
        bench.Send(client, new ClientMessage { T = "run" });
        JsonElement later = Voice(client);
        Assert.Equal((440, 10), (later.GetProperty("frequency").GetInt32(), later.GetProperty("volume").GetInt32()));
        Assert.NotEqual(begun.GetProperty("note").GetInt32(), later.GetProperty("note").GetInt32());
        bench.Computer.Sound.Advance(2187);
        ClientSession late = bench.Connect("status");
        Assert.Equal(9, Voice(late).GetProperty("volume").GetInt32());
    }

    /// <summary>The lab and a gamepad hold their wires. When the browser is gone, they come off, unless somebody else has moved them since.</summary>
    [Fact]
    public void Wires_that_a_browser_holds_come_off_when_it_leaves()
    {
        using HostBench bench = new HostBench(false);
        ClientSession lab = bench.Connect("devices");
        ClientSession other = bench.Connect("devices");
        bench.Send(other, new ClientMessage { T = "pins", First = 3, Levels = [1] });
        bench.Send(lab, new ClientMessage { T = "pins", First = 9, Levels = [1, -1, 0], Held = true });
        bench.Send(other, new ClientMessage { T = "pins", First = 10, Levels = [1] });
        bench.Send(lab, new ClientMessage { T = "pins", First = 12, Levels = [1] });
        bench.Pass(40);
        Assert.Equal(5, bench.Computer.Header.Used);
        bench.Host.Disconnect(lab);
        bench.Pass(40);
        Assert.Equal([1, null, 1, null, 1], new[] { 3, 9, 10, 11, 12 }.Select(contact => bench.Computer.Header[contact]));
        bench.Host.Disconnect(other);
        bench.Pass(40);
        Assert.Equal(3, bench.Computer.Header.Used);
    }

    /// <summary>A long fill, looked at under way: the registers show how far it is, and so do the wires of U19.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_block_mover_shows_how_far_it_is(bool withBoard)
    {
        using HostBench bench = new HostBench(withBoard);
        ClientSession client = bench.Connect("devices");
        if (withBoard)
        {
            bench.Send(client, new ClientMessage { T = "watch", Items = [new WatchItem(1, "u19", "nets")] });
        }
        Start(bench, client, "MOV A, 77\nOUT -10, A\nMOV A, 2000\nOUT -7, A\nMOV A, 9000\nOUT -6, A\nMOV A, 5\nOUT -11, A\nMOV A, 4\nOUT -9, A\nhere: JMP here");
        bench.Pass(100);
        JsonElement mover = Now(bench).GetProperty("blockMover");
        Assert.Equal((1, true, false), (mover.GetProperty("status").GetInt32(), mover.GetProperty("fill").GetBoolean(), mover.GetProperty("down").GetBoolean()));
        Assert.Equal((9000, 1, 5, 0), (mover.GetProperty("count").GetInt32(), mover.GetProperty("rows").GetInt32(), mover.GetProperty("sourceStep").GetInt32(), mover.GetProperty("destinationStep").GetInt32()));
        int left = mover.GetProperty("left").GetInt32();
        Assert.InRange(left, 1, 8999);
        Assert.Equal(2000 + 9000 - left, mover.GetProperty("destination").GetInt32());
        Assert.Equal(77, mover.GetProperty("value").GetInt32());
    }

    /// <summary>A search for a 5 that comes after 30 trytes: what it looks for, and what it has found.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_block_mover_shows_what_it_has_found(bool withBoard)
    {
        using HostBench bench = new HostBench(withBoard);
        ClientSession client = bench.Connect("devices");
        Start(bench, client, "MOV B, 5\nMOV X, 2030\nSTT [X], B\nOUT -10, B\nMOV A, 2000\nOUT -8, A\nMOV A, 90\nOUT -6, A\nMOV A, 13\nOUT -9, A\nhere: JMP here");
        bench.Pass(300);
        JsonElement mover = Now(bench).GetProperty("blockMover");
        Assert.Equal((0, 1, true), (mover.GetProperty("status").GetInt32(), mover.GetProperty("looks").GetInt32(), mover.GetProperty("fill").GetBoolean()));
        Assert.Equal((2033, 3), (mover.GetProperty("source").GetInt32(), mover.GetProperty("found").GetInt32()));
        Assert.Equal("block mover FOUND", TernarySim.Server.Debug.PortNames.Describe(-13));
        Assert.Equal("second interrupt controller CURRENT", TernarySim.Server.Debug.PortNames.Describe(128));
        Assert.Equal("binary coprocessor ORDER", TernarySim.Server.Debug.PortNames.Describe(135));
        Assert.Equal("no device", TernarySim.Server.Debug.PortNames.Describe(400));
        Assert.Equal("math chip COMMAND", TernarySim.Server.Debug.PortNames.Describe(144));
        Assert.Equal("math chip MANTISSA", TernarySim.Server.Debug.PortNames.Describe(148));
    }

    private static void Start(HostBench bench, ClientSession client, string program)
    {
        bench.Clock.Drift = 20;
        bench.Send(client, new ClientMessage { T = "clock", Hz = 1000 });
        bench.Run(program);
    }

    private static JsonElement Now(HostBench bench)
    {
        ClientSession late = bench.Connect("devices");
        return Next(bench, late);
    }

    private static JsonElement Next(HostBench bench, ClientSession client)
    {
        for (int i = 0; i < 100; i++)
        {
            bench.Pass(20);
            if (HostBench.Json(Parse(client.TakeFrame()), Block.Devices) is JsonElement block)
            {
                return block;
            }
        }
        throw new TimeoutException("No devices block arrived.");
    }

    private static Frame? Parse(byte[]? frame)
    {
        return frame is null ? null : Frame.Parse(frame);
    }

    /// <summary>A gamepad has bank B and knows nothing of the switches on bank A.</summary>
    [Fact]
    public void LevelsForSomeContactsLeaveTheOthersAlone()
    {
        using HostBench bench = new HostBench();
        ClientSession client = bench.Connect("devices");
        bench.Send(client, new ClientMessage { T = "pins", Levels = [1, null, -1] });
        bench.Send(client, new ClientMessage { T = "pins", First = 9, Levels = [-1, 0, 1] });
        bench.Send(client, new ClientMessage { T = "pins", First = 20, Levels = [1, 1, 1] });
        bench.Send(client, new ClientMessage { T = "pins", First = -5, Levels = [0, 0, 0] });
        bench.Pass(20);
        int?[] outside = [.. Enumerable.Range(0, 21).Select((int i) => bench.Computer.Header[i])];
        Assert.Equal([1, null, -1, null, null, null, null, null, null, -1, 0, 1, null, null, null, null, null, null, null, null, 1], outside);
    }
}
