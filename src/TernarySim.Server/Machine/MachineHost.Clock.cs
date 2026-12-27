using System.Text.Json;
using System.Text.Json.Serialization;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;
using TernarySim.Storage;

namespace TernarySim.Server.Machine;

/// <summary>What is remembered of the clock chip U23 from one start of the server to the next.</summary>
/// <param name="Sync">How often it takes over the real time: second, five or never.</param>
/// <param name="Battery">The time on it, and how far a program has set it ahead.</param>
public sealed record KeptClock(string Sync, ClockBattery Battery)
{
    private const string SettingKey = "clock";

    internal static KeptClock? Read(AppDatabase database)
    {
        try
        {
            return database.GetSetting(SettingKey) is string json ? JsonSerializer.Deserialize(json, ClockJson.Default.KeptClock) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal void Write(AppDatabase database)
    {
        database.SetSetting(SettingKey, JsonSerializer.Serialize(this, ClockJson.Default.KeptClock));
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(KeptClock))]
internal sealed partial class ClockJson : JsonSerializerContext;

/// <summary>The clock chip U23: how often it follows the real time, and its battery.</summary>
public sealed partial class MachineHost
{
    private static readonly string[] SyncNames = ["second", "five", "never"];

    // Set while the computer is off: the time then goes on without it.
    private ClockBattery? _battery;
    private TimeSpan _keptDifference;

    /// <summary>Before the machine is switched on for the first time.</summary>
    private void PutBatteryIn()
    {
        if (_parts.Clock is not KeptClock kept)
        {
            return;
        }
        _computer.Clock.Sync = SyncOf(kept.Sync) ?? ClockSync.EverySecond;
        _computer.Clock.Battery = kept.Battery;
        _battery = kept.Battery;
        _keptDifference = _computer.Clock.Difference;
    }

    private static ClockSync? SyncOf(string? name)
    {
        int place = Array.IndexOf(SyncNames, name);
        return place < 0 ? null : (ClockSync)place;
    }

    /// <summary>Only for work that runs on the machine thread.</summary>
    internal void SetClockSync(string? name)
    {
        if (SyncOf(name) is not ClockSync sync)
        {
            return;
        }
        LeaveCircuit();
        _computer.Clock.Sync = sync;
        SyncPausedCircuit();
        KeepClock();
        _statusVersion++;
    }

    private void SyncClockNow()
    {
        _computer.Clock.SyncNow();
        _statusVersion++;
    }

    /// <summary>In every round of the machine thread.</summary>
    private void LookAfterClock()
    {
        if (!_powered)
        {
            return;
        }
        _computer.Clock.SyncWhenDue();
        if (_computer.Clock.Difference != _keptDifference)
        {
            KeepClock();
            _statusVersion++;
        }
    }

    /// <summary>While the circuits run, the time is in their registers.</summary>
    private void ReadClock()
    {
        if (_onGates && Circuit is ICircuitEngine engine)
        {
            _computer.Clock.State = engine.ReadDevices().Clock;
        }
    }

    /// <summary>When that fails, the clock forgets with the next server. The machine must not stop for it, and it must still go off.</summary>
    private void KeepClock()
    {
        ReadClock();
        _keptDifference = _computer.Clock.Difference;
        try
        {
            _parts.KeepClock?.Invoke(new KeptClock(SyncNames[(int)_computer.Clock.Sync], _battery ?? _computer.Clock.Battery));
        }
        catch (Exception e)
        {
            _log.LogWarning(e, "The time of the clock chip could not be stored");
        }
    }

    private void StopClock()
    {
        _battery = _computer.Clock.Battery;
        KeepClock();
    }

    private void StartClock()
    {
        if (_battery is ClockBattery battery)
        {
            _battery = null;
            _computer.Clock.Battery = battery;
        }
    }
}
