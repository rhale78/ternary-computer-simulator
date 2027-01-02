using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>What one voice plays. Wave: -1 square, 0 triangle, 1 noise. Frequency 0 is off.</summary>
/// <param name="Frequency">In hertz.</param>
/// <param name="Volume">0 to 13.</param>
/// <param name="Wave">The shape.</param>
/// <param name="Side">-1 left, 0 both, 1 right.</param>
/// <param name="Envelope">
/// What the volume still has to do: in the lower 16 trits a step each, the next one lowest, + louder, 0 stay, - softer; in the upper two the speed.
/// </param>
/// <param name="Beat">Cycles since the last step of the envelope, or since it was written.</param>
public readonly record struct VoiceState(int Frequency, int Volume, int Wave, int Side = 0, int Envelope = 0, int Beat = 0)
{
    /// <summary>Trits with a step each.</summary>
    public const int Steps = 16;

    /// <summary>The steps that are left, as one number. 0 when nothing changes any more.</summary>
    public int Row => T3.Mask(Envelope, (T3.Pow3(Steps) - 1) / 2);

    /// <summary>Cycles from one step to the next: 3 to the power of 11 + speed, 0.4 ms to 2.9 s at 5 MHz.</summary>
    public int StepCycles => T3.Pow3(11 + ((Envelope - Row) / T3.Pow3(Steps)));

    /// <summary>These cycles later, if no program writes anything.</summary>
    public VoiceState After(long cycles)
    {
        VoiceState voice = this;
        while (cycles > 0 && voice.Row != 0)
        {
            int length = voice.StepCycles;
            long left = length - voice.Beat;
            if (cycles < left)
            {
                return voice with { Beat = voice.Beat + (int)cycles };
            }
            cycles -= left;
            int row = voice.Row;
            int step = T3.GetTrit(row, 0);
            voice = voice with { Volume = Math.Clamp(voice.Volume + step, 0, SoundDevice.MaxVolume), Envelope = voice.Envelope - row + ((row - step) / 3), Beat = 0 };
        }
        return voice;
    }
}

/// <summary>All registers of the sound part. It never changes, so the undo log may keep one for each step.</summary>
public sealed record SoundState(int Voice, VoiceState Minus, VoiceState Zero, VoiceState Plus);

/// <summary>What a program has asked a voice to do, for somebody who makes the sound by himself and knows how an envelope goes on.</summary>
/// <param name="State">The voice right after the last write to one of its registers.</param>
/// <param name="Number">Grows with every such write, so that the same note twice is two notes.</param>
public readonly record struct PlayedVoice(VoiceState State, int Number);

/// <summary>
/// Three voices. VOICE selects the one the other registers talk to. Base port 81. Follows the chip in the gates cycle by cycle: a read takes effect before
/// the <see cref="Advance"/> of its cycle, a write after it.
/// </summary>
public sealed class SoundDevice : IPortDevice
{
    public const int Base = 81;
    public const int MaxVolume = 13;

    /// <summary>What <see cref="SaveMore"/> writes.</summary>
    internal const int SavedBytes = 3 * 3 * sizeof(int);

    private readonly VoiceState[] _voices = new VoiceState[3];
    private readonly PlayedVoice[] _played = new PlayedVoice[3];
    private bool _changes;
    private SoundState? _state;

    /// <summary>The selected voice, -1, 0 or 1.</summary>
    public int Voice { get; private set; }

    /// <summary>Index = voice + 1.</summary>
    public IReadOnlyList<VoiceState> Voices => _voices;

    /// <summary>Index = voice + 1.</summary>
    public IReadOnlyList<PlayedVoice> Played => _played;

    /// <summary>Raised with the voice number when a program changes what it plays. The steps of an envelope raise nothing.</summary>
    public event Action<int, VoiceState>? Changed;

    /// <summary>A step of an envelope is still to come, so time changes something here.</summary>
    public bool IsBusy => _changes;

    /// <summary>What the chip holds now. The same object as long as nothing changes.</summary>
    public SoundState State
    {
        get => _state ??= new SoundState(Voice, _voices[0], _voices[1], _voices[2]);
        internal set
        {
            Voice = value.Voice;
            _voices[0] = value.Minus;
            _voices[1] = value.Zero;
            _voices[2] = value.Plus;
            _state = value;
            Look();
        }
    }

    /// <summary>
    /// Whoever makes the sound was silent or has just come: where a note has gone on since it was struck, it is played from where it is now.
    /// </summary>
    /// <param name="now">What the chip holds, which is not here while it is made of gates.</param>
    public void PlayFrom(SoundState now)
    {
        VoiceState[] voices = [now.Minus, now.Zero, now.Plus];
        for (int i = 0; i < voices.Length; i++)
        {
            if (_played[i].State != voices[i] && (voices[i].Frequency != 0 || _played[i].State.Frequency != 0))
            {
                _played[i] = new PlayedVoice(voices[i], _played[i].Number + 1);
            }
        }
    }

    /// <summary>Time runs backwards: what is heard from now on is what was heard then.</summary>
    internal void GoBack(SoundState then)
    {
        VoiceState[] voices = [then.Minus, then.Zero, then.Plus];
        for (int i = 0; i < voices.Length; i++)
        {
            Replace(i, voices[i]);
        }
        Voice = then.Voice;
        _state = then;
    }

    public int Read(int register)
    {
        VoiceState state = _voices[Voice + 1];
        return register switch
        {
            -1 => state.Envelope,
            0 => Voice,
            1 => state.Frequency,
            2 => state.Volume,
            3 => state.Wave,
            4 => state.Side,
            _ => 0,
        };
    }

    public void Write(int register, int value)
    {
        VoiceState before = _voices[Voice + 1];
        VoiceState after = before;
        switch (register)
        {
            case -1:
                after = before with { Envelope = value, Beat = 0 };
                break;
            case 0:
                Voice = T3.GetTrit(value, 0);
                _state = null;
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
            case 4:
                after = before with { Side = T3.GetTrit(value, 0) };
                break;
            default:
                return;
        }
        // The same envelope once more is a new beginning.
        if (after != before || (register == -1 && after.Row != 0))
        {
            Set(Voice + 1, after);
        }
    }

    /// <summary>Lets the envelopes go on.</summary>
    public void Advance(long cycles)
    {
        if (!_changes || cycles <= 0)
        {
            return;
        }
        for (int i = 0; i < _voices.Length; i++)
        {
            _voices[i] = _voices[i].After(cycles);
        }
        _state = null;
        Look();
    }

    internal void Reset()
    {
        Voice = 0;
        _state = null;
        for (int i = 0; i < _voices.Length; i++)
        {
            Replace(i, new VoiceState(0, MaxVolume, 0));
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
        _state = null;
        for (int i = 0; i < _voices.Length; i++)
        {
            Replace(i, new VoiceState(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }
    }

    /// <summary>Since version 15 of the snapshots.</summary>
    internal void SaveMore(BinaryWriter writer)
    {
        foreach (VoiceState voice in _voices)
        {
            writer.Write(voice.Side);
            writer.Write(voice.Envelope);
            writer.Write(voice.Beat);
        }
    }

    internal void LoadMore(BinaryReader reader)
    {
        for (int i = 0; i < _voices.Length; i++)
        {
            VoiceState voice = _voices[i] with { Side = Math.Clamp(reader.ReadInt32(), -1, 1), Envelope = T3.Wrap18(reader.ReadInt32()) };
            Replace(i, voice with { Beat = Math.Clamp(reader.ReadInt32(), 0, voice.StepCycles - 1) });
        }
    }

    private void Replace(int index, VoiceState state)
    {
        if (_voices[index] != state)
        {
            Set(index, state);
        }
    }

    private void Set(int index, VoiceState state)
    {
        _voices[index] = state;
        _state = null;
        _played[index] = new PlayedVoice(state, _played[index].Number + 1);
        Look();
        Changed?.Invoke(index - 1, state);
    }

    private void Look()
    {
        _changes = _voices[0].Row != 0 || _voices[1].Row != 0 || _voices[2].Row != 0;
    }
}
