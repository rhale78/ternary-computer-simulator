using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>What one voice plays. Wave: -1 square, 0 triangle, 1 noise. Frequency 0 is off.</summary>
public readonly record struct VoiceState(int Frequency, int Volume, int Wave);

/// <summary>Three voices. VOICE selects the one the other registers talk to. Base port 81.</summary>
public sealed class SoundDevice : IPortDevice
{
    public const int Base = 81;
    public const int MaxVolume = 13;

    private readonly VoiceState[] _voices = new VoiceState[3];

    /// <summary>The selected voice, -1, 0 or 1.</summary>
    public int Voice { get; private set; }

    /// <summary>Index = voice + 1.</summary>
    public IReadOnlyList<VoiceState> Voices => _voices;

    /// <summary>Raised with the voice number when a program changes what it plays.</summary>
    public event Action<int, VoiceState>? Changed;

    public int Read(int register)
    {
        VoiceState state = _voices[Voice + 1];
        return register switch
        {
            0 => Voice,
            1 => state.Frequency,
            2 => state.Volume,
            3 => state.Wave,
            _ => 0,
        };
    }

    public void Write(int register, int value)
    {
        VoiceState before = _voices[Voice + 1];
        VoiceState after = before;
        switch (register)
        {
            case 0:
                Voice = T3.GetTrit(value, 0);
                return;
            case 1:
                after = before with { Frequency = Math.Max(value, 0) };
                break;
            case 2:
                after = before with { Volume = Math.Clamp(value, 0, MaxVolume) };
                break;
            case 3:
                after = before with { Wave = T3.GetTrit(value, 0) };
                break;
        }
        if (after != before)
        {
            _voices[Voice + 1] = after;
            Changed?.Invoke(Voice, after);
        }
    }

    internal void Reset()
    {
        Voice = 0;
        for (int i = 0; i < _voices.Length; i++)
        {
            Set(i, new VoiceState(0, MaxVolume, 0));
        }
    }

    internal void Save(BinaryWriter writer)
    {
        writer.Write(Voice);
        foreach (VoiceState voice in _voices)
        {
            writer.Write(voice.Frequency);
            writer.Write(voice.Volume);
            writer.Write(voice.Wave);
        }
    }

    internal void Load(BinaryReader reader)
    {
        Voice = Math.Clamp(reader.ReadInt32(), -1, 1);
        for (int i = 0; i < _voices.Length; i++)
        {
            Set(i, new VoiceState(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }
    }

    private void Set(int index, VoiceState state)
    {
        if (_voices[index] != state)
        {
            _voices[index] = state;
            Changed?.Invoke(index - 1, state);
        }
    }
}
