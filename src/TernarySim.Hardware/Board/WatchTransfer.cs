using TernarySim.Circuits;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>Moves the registers of the bus watcher between U26 and the computer object.</summary>
internal sealed class WatchTransfer : IDeviceTransfer
{
    private readonly ICircuitSimulator _simulator;
    private readonly WatchDevice _device;
    private readonly Dictionary<string, int[]> _registers;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="device">The model of the same chip.</param>
    /// <param name="path">Where the chip is in the design.</param>
    public WatchTransfer(ICircuitSimulator simulator, WatchDevice device, string path = "u26")
    {
        _simulator = simulator;
        _device = device;
        string[] places = WatchChip.Places.SelectMany((string p) => new[] { "from", "to", "kind", "is_on" }.Select((string r) => p + "/" + r)).ToArray();
        string[] names =
        [
            "runs", "asks", "chosen", "listener/seen/address", "listener/seen/size", "listener/seen/direction", "listener/seen/other",
            "hit/is_there", "hit/more", "hit/place_kept", "hit/direction_kept", "hit/other_kept", "hit/at",
            .. places, .. WatchChip.Counters.Select((string c) => $"counters/{c}/count"),
        ];
        _registers = names.ToDictionary((string name) => name, (string name) => simulator.Design.Find($"{path}/{name}").PortNets("Q").ToArray());
    }

    public int Line => InterruptController.WatchLine;

    public bool Asks => Is("hit/is_there") && Is("asks");

    /// <summary>A sleeping processor touches nothing, and while another chip moves something every cycle is computed anyway.</summary>
    public bool WillAsk => Is("asks") && Get("listener/seen/direction") != 0;

    public bool IsBusy => Is("runs") || Get("listener/seen/direction") != 0;

    public long CyclesUntilEvent => _device.CyclesUntilEvent;

    public void Load()
    {
        WatchState state = _device.Whole;
        _device.State = state;
        Put("runs", state.Runs);
        Put("asks", state.Asks);
        Put("chosen", state.Chosen + (3 * state.Counter));
        Put("listener/seen/address", state.Seen.Address);
        Put("listener/seen/size", state.Seen.Size == 0 ? -1 : state.Seen.Size - 2);
        Put("listener/seen/direction", state.Seen.Direction);
        Put("listener/seen/other", state.Seen.ByOther);
        Put("hit/is_there", state.Hit.IsThere);
        Put("hit/more", state.Hit.HasMore);
        Put("hit/place_kept", state.Hit.Place);
        Put("hit/direction_kept", state.Hit.Direction);
        Put("hit/other_kept", state.Hit.ByOther ? 1 : 0);
        Put("hit/at", state.Hit.Address);
        for (int i = 0; i < 3; i++)
        {
            WatchPlace place = state[i - 1];
            Put(WatchChip.Places[i] + "/from", place.From);
            Put(WatchChip.Places[i] + "/to", place.To);
            Put(WatchChip.Places[i] + "/kind", place.Kind);
            Put(WatchChip.Places[i] + "/is_on", place.IsOn);
        }
        for (int i = 0; i < 9; i++)
        {
            Put($"counters/{WatchChip.Counters[i]}/count", state.Counts[(WatchCount)(i - 4)]);
        }
    }

    /// <summary>What the chip holds now.</summary>
    public WatchState Read()
    {
        int chosen = Get("chosen");
        int place = Core.T3.GetTrit(chosen, 0);
        int direction = Get("listener/seen/direction");
        int[] counts = WatchChip.Counters.Select((string name) => Get($"counters/{name}/count")).ToArray();
        return new WatchState
        {
            Runs = Is("runs"),
            Asks = Is("asks"),
            Chosen = place,
            Counter = (chosen - place) / 3,
            Minus = Place(0),
            Zero = Place(1),
            Plus = Place(2),
            // What the registers hold behind a direction of 0 is of no interest to anybody.
            Seen = direction == 0 ? new WatchSeen() : new WatchSeen(Get("listener/seen/address"), Get("listener/seen/size") + 2, direction, Is("listener/seen/other")),
            Hit = new WatchHit(Is("hit/is_there"), Get("hit/place_kept"), Get("hit/direction_kept"), Is("hit/other_kept"), Is("hit/more"), Get("hit/at")),
            Counts = new WatchCounts(counts[0], counts[1], counts[2], counts[3], counts[4], counts[5], counts[6], counts[7], counts[8]),
        };
    }

    public void Store()
    {
        _device.State = Read();
    }

    public void Skip(long cycles)
    {
        // Only a sleeping processor lets cycles be skipped.
        _device.Tell(WatchCount.Asleep, _device.Now, _device.Now + cycles);
        _device.Advance(cycles, lent: false);
        Load();
    }

    private WatchPlace Place(int index)
    {
        string name = WatchChip.Places[index];
        return new WatchPlace(Get(name + "/from"), Get(name + "/to"), Get(name + "/kind"), Is(name + "/is_on"));
    }

    private int Get(string name)
    {
        return _simulator.Read(_registers[name]);
    }

    private bool Is(string name)
    {
        return Get(name) > 0;
    }

    private void Put(string name, int value)
    {
        _simulator.Write(_registers[name], value);
    }

    private void Put(string name, bool value)
    {
        Put(name, value ? 1 : -1);
    }
}
