using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>What the registers of U14 hold. Index of the voices = voice + 1.</summary>
internal sealed record SystemState(int Voice, VoiceState Minus, VoiceState Zero, VoiceState Plus, int PostCode, int Power);

/// <summary>
/// Puts the state of the sound and system devices into U14. The other way there is nothing to do: the computer object hears every write, see
/// <see cref="SystemOutsideBehavior"/>.
/// </summary>
internal sealed class SystemTransfer
{
    private static readonly string[] Places = ["minus", "zero", "plus"];

    private readonly ICircuitSimulator _simulator;
    private readonly Computer _computer;
    private readonly int[] _voice;
    private readonly int[] _post;
    private readonly int[] _power;
    private readonly int[][] _frequencies;
    private readonly int[][] _volumes;
    private readonly int[][] _waves;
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
        _moving =
        [
            .. Places.SelectMany((string place) => new[] { "phase", "hiss", "sample" }.Select((string name) => Register($"sound/voice_{place}/{name}"))),
            Register("sound/pace/count"), Register("sound/mixer/mix"), Register("sound/mixer/rest"), Register("sound/mixer/speaker"),
        ];
        _noise = Register("sound/noise/trits");
    }

    public SystemState Read()
    {
        VoiceState Voice(int index)
        {
            return new VoiceState(_simulator.Read(_frequencies[index]), _simulator.Read(_volumes[index]), _simulator.Read(_waves[index]));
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
            _simulator.Write(_volumes[i], voices[i].Volume);
            _simulator.Write(_waves[i], voices[i].Wave);
        }
        foreach (int[] register in _moving)
        {
            _simulator.Write(register, 0);
        }
        _simulator.Write(_noise, (T3.Pow3(_noise.Length) - 1) / 2);
    }
}
