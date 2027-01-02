using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>What the registers of U14 hold. Index of the voices = voice + 1.</summary>
internal sealed record SystemState(int Voice, VoiceState Minus, VoiceState Zero, VoiceState Plus, int PostCode, int Power);

/// <summary>
/// Puts the state of the sound and system devices into U14. The other way only the envelopes matter, which move the volumes by themselves: every write is
/// heard by the computer object at once, see <see cref="SystemOutsideBehavior"/>.
/// </summary>
internal sealed class SystemTransfer : IDeviceTransfer
{
    private static readonly string[] Places = ["minus", "zero", "plus"];

    /// <summary>The counter of a beat begins with all its trits at -.</summary>
    private const int FirstBeat = 7_174_453;

    private readonly ICircuitSimulator _simulator;
    private readonly Computer _computer;
    private readonly int[] _voice;
    private readonly int[] _post;
    private readonly int[] _power;
    private readonly int[][] _frequencies;
    private readonly int[][] _volumes;
    private readonly int[][] _waves;
    private readonly int[][] _sides;
    private readonly int[][] _rows;
    private readonly int[][] _speeds;
    private readonly int[][] _beats;
    private readonly int[][] _moving;
    private readonly int[] _noise;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="computer">Its devices are the models of the same chip.</param>
    /// <param name="path">Where the chip is in the design, with a slash at the end; empty for the chip alone.</param>
    public SystemTransfer(ICircuitSimulator simulator, Computer computer, string path = "u14/")
    {
        _simulator = simulator;
        _computer = computer;
        int[] Register(string name)
        {
            return simulator.Design.Find(path + name).PortNets("Q").ToArray();
        }
        _voice = Register("sound/voice");
        _post = Register("post");
        _power = Register("power/request");
        _frequencies = [.. Places.Select((string place) => Register($"sound/voice_{place}/frequency"))];
        _volumes = [.. Places.Select((string place) => Register($"sound/voice_{place}/volume"))];
        _waves = [.. Places.Select((string place) => Register($"sound/voice_{place}/wave"))];
        _sides = [.. Places.Select((string place) => Register($"sound/voice_{place}/side"))];
        _rows = [.. Places.Select((string place) => Register($"sound/voice_{place}/envelope/row"))];
        _speeds = [.. Places.Select((string place) => Register($"sound/voice_{place}/envelope/speed"))];
        _beats = [.. Places.Select((string place) => Register($"sound/voice_{place}/beat/count"))];
        _moving =
        [
            .. Places.SelectMany((string place) => new[] { "phase", "hiss", "sample" }.Select((string name) => Register($"sound/voice_{place}/{name}"))),
            Register("sound/pace/count"), .. new[] { "left", "right" }.SelectMany((string side) => new[] { "mix", "rest", "speaker" }.Select((string name) => Register($"sound/mixer_{side}/{name}"))),
        ];
        _noise = Register("sound/noise/trits");
    }

    public SystemState Read()
    {
        VoiceState Voice(int index)
        {
            return new VoiceState(_simulator.Read(_frequencies[index]), _simulator.Read(_volumes[index]), _simulator.Read(_waves[index]), _simulator.Read(_sides[index]),
                _simulator.Read(_rows[index]) + (_simulator.Read(_speeds[index]) * T3.Pow3(VoiceState.Steps)), _simulator.Read(_beats[index]) + FirstBeat);
        }
        return new SystemState(_simulator.Read(_voice), Voice(0), Voice(1), Voice(2), _simulator.Read(_post), _simulator.Read(_power));
    }

    public static SystemState Read(Computer computer)
    {
        IReadOnlyList<VoiceState> voices = computer.Sound.Voices;
        return new SystemState(computer.Sound.Voice, voices[0], voices[1], voices[2], computer.System.PostCode, (int)computer.System.PowerRequest);
    }

    /// <summary>The waves begin anew: how far they are is nowhere but in the chip.</summary>
    public void Load()
    {
        SystemState state = Read(_computer);
        _simulator.Write(_voice, state.Voice);
        _simulator.Write(_post, state.PostCode);
        _simulator.Write(_power, state.Power);
        VoiceState[] voices = [state.Minus, state.Zero, state.Plus];
        for (int i = 0; i < voices.Length; i++)
        {
            _simulator.Write(_frequencies[i], voices[i].Frequency);
            _simulator.Write(_waves[i], voices[i].Wave);
            _simulator.Write(_sides[i], voices[i].Side);
            LoadEnvelope(i, voices[i]);
        }
        foreach (int[] register in _moving)
        {
            _simulator.Write(register, 0);
        }
        _simulator.Write(_noise, (T3.Pow3(_noise.Length) - 1) / 2);
    }

    private void LoadEnvelope(int index, VoiceState voice)
    {
        _simulator.Write(_volumes[index], voice.Volume);
        _simulator.Write(_rows[index], voice.Row);
        _simulator.Write(_speeds[index], (voice.Envelope - voice.Row) / T3.Pow3(VoiceState.Steps));
        _simulator.Write(_beats[index], voice.Beat - FirstBeat);
    }

    // An envelope asks for nothing and tells nobody. It only has to go on while the processor sleeps.
    public int Line => InterruptController.TimerLine;

    public bool WillAsk => false;

    public bool Asks => false;

    public bool IsBusy => _rows.Any((int[] row) => _simulator.Read(row) != 0);

    public long CyclesUntilEvent => long.MaxValue;

    public void Store()
    {
        _computer.Sound.State = ReadSound();
    }

    /// <summary>Reads nets only.</summary>
    public SoundState ReadSound()
    {
        SystemState state = Read();
        return new SoundState(state.Voice, state.Minus, state.Zero, state.Plus);
    }

    public void Skip(long cycles)
    {
        _computer.Sound.Advance(cycles);
        for (int i = 0; i < Places.Length; i++)
        {
            LoadEnvelope(i, _computer.Sound.Voices[i]);
        }
    }
}
