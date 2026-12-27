using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Chips;

/// <summary>The sound part of U14: registers, three oscillators and the mixer.</summary>
internal static class VoiceChip
{
    public static readonly Lazy<ModuleDef> Sound = new(CreateSound);

    /// <summary>The phase goes round once in 3^14 steps.</summary>
    public const int PhaseTrits = 14;

    /// <summary>The largest value of a wave.</summary>
    public const int Top = 20;

    private const int Word = 18;
    private const int VolumeTrits = 3;
    private const int LevelTrits = 4;
    private const int SampleTrits = 6;
    private const int MixTrits = 7;
    private const int NoiseTrits = 11;

    private static readonly Lazy<ModuleDef> VoiceModule = new(CreateVoice);
    private static readonly Lazy<ModuleDef> LimitsModule = new(CreateLimits);
    private static readonly Lazy<ModuleDef> PaceModule = new(CreatePace);
    private static readonly Lazy<ModuleDef> ShapeModule = new(CreateShape);
    private static readonly Lazy<ModuleDef> LoudnessModule = new(CreateLoudness);
    private static readonly Lazy<ModuleDef> NoiseModule = new(CreateNoise);
    private static readonly Lazy<ModuleDef> MixerModule = new(CreateMixer);

    private static ModuleDef CreateSound()
    {
        ModuleBuilder b = new ModuleBuilder("SoundVoices")
        {
            Title = "Three voices",
            Summary = "The registers of the voices, three oscillators, and one wire for all of them.",
            Doc = "VOICE is one trit: -, 0 or + chooses one of the three voices. FREQUENCY, VOLUME and WAVE exist three times, but the ports show only those of the chosen voice.\n\n"
                + "The oscillators need something that beats. The part called pace gives a step in 22 of 23 clock cycles, and that small correction makes FREQUENCY a number in hertz.",
        };
        b.BufferReset();
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig data = b.Input("D", Word);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig lowMinus = b.Gate(Gates.Nti, "low_minus", register[0]);
        Sig lowZero = b.Gate(Gates.IsZero, "low_zero", register[0]);
        Sig lowPlus = b.Gate(Gates.IsPlus, "low_plus", register[0]);
        Sig highZero = b.Gate(Gates.IsZero, "high_zero", register[1]);
        Sig highPlus = b.Gate(Gates.IsPlus, "high_plus", register[1]);
        Sig frequency = b.And("write_frequency", write, lowPlus, highZero);
        Sig volume = b.And("write_volume", write, lowMinus, highPlus);
        Sig wave = b.And("write_wave", write, lowZero, highPlus);
        Sig chosen = b.Reg("voice", data[0], b.And("write_voice", write, lowZero, highZero), resetTo: 0);
        ModuleInstance limits = b.Add(LimitsModule.Value, "limits", ("D", data));

        Sig sounds = b.Wire("something_sounds", 1, NetRole.Control, true);
        Sig step = b.Add(PaceModule.Value, "pace", ("RUNS", sounds))["STEP"];
        Sig wraps = b.Wire("noise_asked", 1, NetRole.Control, true);
        Sig noise = b.Add(NoiseModule.Value, "noise", ("STEP", wraps))["Q"];
        (string Name, GateDef Is)[] places = [("minus", Gates.Nti), ("zero", Gates.IsZero), ("plus", Gates.IsPlus)];
        ModuleInstance[] voices = places.Select(((string Name, GateDef Is) place) => b.Add(VoiceModule.Value, "voice_" + place.Name,
            ("CHOSEN", b.Gate(place.Is, "is_" + place.Name, chosen)), ("FREQUENCY", limits["FREQUENCY"]), ("VOLUME", limits["VOLUME"]), ("WAVE", data[0]),
            ("WRITE_FREQUENCY", frequency), ("WRITE_VOLUME", volume), ("WRITE_WAVE", wave), ("STEP", step), ("NOISE", noise))).ToArray();
        b.Drive(sounds, b.Or("any_sounds", voices[0]["SOUNDS"], voices[1]["SOUNDS"], voices[2]["SOUNDS"]));
        b.Drive(wraps, b.Or("any_wraps", voices[0]["ASKS_NOISE"], voices[1]["ASKS_NOISE"], voices[2]["ASKS_NOISE"]));

        Sig nothing = b.Const(0, Word);
        Sig Of(string port)
        {
            // Three selectors in a row would be weak and slow, so an amplifier stands behind the first.
            string name = port.ToLowerInvariant();
            return b.Gate(Gates.Buf, "amplifier_" + name, b.Gate(Gates.Mux3, "chosen_" + name, chosen, voices[0][port], voices[1][port], voices[2][port]));
        }
        b.Output("Q", b.Add(RegisterSelector.For(Word), "chosen_register",
        [
            ("REG", register),
            .. new[] { -4, -3, -2, -1, 4 }.Select((int i) => (RegisterSelector.Port(i), nothing)),
            (RegisterSelector.Port(0), b.Widen(chosen, Word)), (RegisterSelector.Port(1), Of("FREQUENCY_NOW")), (RegisterSelector.Port(2), b.Widen(Of("VOLUME_NOW"), Word)), (RegisterSelector.Port(3), b.Widen(Of("WAVE_NOW"), Word)),
        ])["Q"]);
        b.Output("SPEAKER", b.Add(MixerModule.Value, "mixer", ("A", voices[0]["SAMPLE"]), ("B", voices[1]["SAMPLE"]), ("C", voices[2]["SAMPLE"]))["SPEAKER"]);
        return b.Build();
    }

    private static ModuleDef CreateLimits()
    {
        ModuleBuilder b = new ModuleBuilder("VoiceLimits")
        {
            Title = "Limits",
            Summary = "Makes 0 of a negative frequency, and keeps the volume between 0 and 13.",
            Doc = "Whether a word is negative is told by its uppermost trit that is not 0. A zero gate on each trit then lets the word through or gives 0.\n\n"
                + "13 is +++, the largest number of three trits. So a volume is too large exactly when the 15 trits above the lowest three make a positive number, and then all three trits become +. No comparison with 13 is needed.",
        };
        Sig data = b.Input("D", Word);
        Sig upper = b.Add(Words.Sign(Word - VolumeTrits), "upper_sign", ("A", data[VolumeTrits..Word]))["S"];
        Sig lower = b.Add(Words.Sign(VolumeTrits), "lower_sign", ("A", data[0..VolumeTrits]))["S"];
        Sig positive = b.Gate(Gates.IsPlus, "is_positive", b.Gate(Gates.Lead, "sign", upper, lower));
        Sig full = b.Gate(Gates.Mux3, "limit", upper, b.Const(0, VolumeTrits), data[0..VolumeTrits], b.Const(13, VolumeTrits));
        b.Output("FREQUENCY", b.Gate(Gates.Gate0, "frequency", positive, data));
        b.Output("VOLUME", b.Gate(Gates.Gate0, "volume", positive, full));
        return b.Build();
    }

    private static ModuleDef CreatePace()
    {
        ModuleBuilder b = new ModuleBuilder("TonePace")
        {
            Title = "Pace of the tones",
            Summary = "+ in 22 of 23 cycles while something sounds.",
            Doc = "The phase of a voice goes round once in 3¹⁴ = 4,782,969 steps. With one step in each of 5,000,000 cycles a second every tone would be 4.5 % too high, almost a semitone. "
                + "Leaving out every 23rd step makes 4,782,609 of them, and the rest of the error is 0.007 %. Nobody can hear that.\n\n"
                + "The counter runs from -11 to 11. It rests when all voices are silent.",
        };
        b.BufferReset();
        Sig runs = b.Input("RUNS", 1, NetRole.Control, true);
        Sig count = b.Wire("count_now", 3);
        ModuleInstance isLast = b.Add(Words.IsZero(3), "is_11", ("A", Sig.Concat(b.Gate(Gates.Sum, "less_minus", count[0], b.Const(1, 1)), b.Gate(Gates.Sum, "less_plus_1", count[1], b.Const(-1, 1)),
            b.Gate(Gates.Sum, "less_plus_2", count[2], b.Const(-1, 1)))));
        Sig next = b.Add(Wiring.Incrementer(3), "add_one", ("A", count))["S"];
        b.Drive(count, b.Reg("count", b.Pick("next_count", isLast["Z"], next, b.Const(-11, 3)), runs, resetTo: 0));
        b.Output("STEP", b.And("step", runs, b.Not("not_last", isLast["Z"])), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateVoice()
    {
        ModuleBuilder b = new ModuleBuilder("Voice")
        {
            Title = "One voice",
            Summary = "Three registers and an oscillator that follows them.",
            Doc = "**The oscillator** is a number that goes round, the phase. With every step FREQUENCY is added to it. When the adder runs over, a carry falls out, the number begins again at the lower end, and one wave is complete. "
                + "Twice the frequency gets there in half the time. This is the usual way to make tones in digital circuits.\n\n"
                + "A voice with frequency 0 is silent. Its phase stands still, and its sample is 0.\n\n"
                + "SAMPLE is kept in a register. So the multiplication has a whole clock cycle for itself, and it does not matter that the sound comes 0.0000002 seconds later.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig chosen = b.Input("CHOSEN", 1, NetRole.Control, true);
        Sig step = b.Input("STEP", 1, NetRole.Control, true);
        Sig frequency = b.Reg("frequency", b.Input("FREQUENCY", Word), b.And("takes_frequency", chosen, b.Input("WRITE_FREQUENCY", 1, NetRole.Control, true)), resetTo: 0);
        Sig volume = b.Reg("volume", b.Input("VOLUME", VolumeTrits), b.And("takes_volume", chosen, b.Input("WRITE_VOLUME", 1, NetRole.Control, true)), resetTo: 1);
        Sig wave = b.Reg("wave", b.Input("WAVE", 1), b.And("takes_wave", chosen, b.Input("WRITE_WAVE", 1, NetRole.Control, true)), resetTo: 0);
        Sig sounds = b.Not("sounds", b.Add(Words.IsZero(Word), "is_silent", ("A", frequency))["Z"]);
        Sig moves = b.And("moves", step, sounds);
        Sig phase = b.Wire("phase_now", PhaseTrits);
        ModuleInstance sum = b.Add(Adders.Ripple(PhaseTrits), "add_frequency", ("A", phase), ("B", frequency[0..PhaseTrits]), ("CIN", b.Const(0, 1)));
        b.Drive(phase, b.Reg("phase", sum["S"], moves, resetTo: 0));
        Sig round = b.And("asks_noise", moves, b.Not("goes_round", b.Gate(Gates.IsZero, "no_carry", sum["COUT"])), b.Gate(Gates.IsPlus, "is_noise", wave));
        Sig hiss = b.Reg("hiss", b.Input("NOISE", 1), round, resetTo: 0);
        Sig level = b.Add(ShapeModule.Value, "shape", ("PHASE", phase[(PhaseTrits - LevelTrits)..PhaseTrits]), ("WAVE", wave), ("NOISE", hiss))["LEVEL"];
        Sig loud = b.Add(LoudnessModule.Value, "loudness", ("LEVEL", level), ("VOLUME", volume))["SAMPLE"];
        b.Output("SAMPLE", b.Reg("sample", b.Gate(Gates.Gate0, "unless_silent", sounds, loud), resetTo: 0));
        b.Output("SOUNDS", sounds, NetRole.Control, true);
        b.Output("ASKS_NOISE", round, NetRole.Control, true);
        b.Output("FREQUENCY_NOW", frequency);
        b.Output("VOLUME_NOW", volume);
        b.Output("WAVE_NOW", wave);
        return b.Build();
    }

    private static ModuleDef CreateShape()
    {
        ModuleBuilder b = new ModuleBuilder("WaveShape")
        {
            Title = "Shape of the wave",
            Summary = "Makes a square, a triangle or noise out of the phase: a number from -20 to 20.",
            Doc = "Only the upper four trits of the phase matter here, a number q from -40 to 40.\n\n"
                + "**Square:** 20 times the sign of q. For one 81st of the time q is 0, and so is the wave. **Triangle:** 20 - |q| climbs from -20 to 20 and falls again. To get -|q| each trit is multiplied with the sign, turned round. "
                + "**Noise:** 20 times a trit that somebody else makes up.\n\n"
                + "20 is + - + - in ternary, and to multiply it by one trit takes one gate per trit. The wave register then simply chooses one of the three with a three-way selector.",
        };
        Sig phase = b.Input("PHASE", LevelTrits);
        Sig wave = b.Input("WAVE", 1);
        Sig noise = b.Input("NOISE", 1);
        Sig top = b.Const(Top, LevelTrits);
        Sig sign = b.Add(Words.Sign(LevelTrits), "sign", ("A", phase))["S"];
        Sig square = b.Gate(Gates.Mul, "square", Sig.Repeat(sign, LevelTrits), top);
        Sig below = b.Gate(Gates.Mul, "minus_size", Sig.Repeat(b.Gate(Gates.Sti, "turned_sign", sign), LevelTrits), phase);
        Sig triangle = b.Add(Adders.Ripple(LevelTrits), "triangle", ("A", top), ("B", below), ("CIN", b.Const(0, 1)))["S"];
        Sig hiss = b.Gate(Gates.Mul, "hiss", Sig.Repeat(noise, LevelTrits), top);
        b.Output("LEVEL", b.Gate(Gates.Mux3, "choose", Sig.Repeat(wave, LevelTrits), square, triangle, hiss));
        return b.Build();
    }

    private static ModuleDef CreateLoudness()
    {
        ModuleBuilder b = new ModuleBuilder("Loudness")
        {
            Title = "Volume",
            Summary = "Multiplies the wave, four trits, with the volume, three trits.",
            Doc = "As on paper: one line for each trit of the volume, each moved one place to the left, and then the sum. A line is the wave, its opposite or 0, so one gate per trit makes it. "
                + "Two adders are enough for three lines. The largest result is 20 · 13 = 260, and six trits hold up to 364.",
        };
        Sig level = b.Input("LEVEL", LevelTrits);
        Sig volume = b.Input("VOLUME", VolumeTrits);
        Sig[] lines = Enumerable.Range(0, VolumeTrits).Select((int i) =>
        {
            Sig line = b.Gate(Gates.Mul, "line" + i, Sig.Repeat(volume[i], LevelTrits), level);
            Sig moved = i == 0 ? line : Sig.Concat(b.Const(0, i), line);
            return b.Widen(moved, SampleTrits);
        }).ToArray();
        Sig zero = b.Const(0, 1);
        Sig first = b.Add(Adders.Ripple(SampleTrits), "add_second", ("A", lines[0]), ("B", lines[1]), ("CIN", zero))["S"];
        b.Output("SAMPLE", b.Add(Adders.Ripple(SampleTrits), "add_third", ("A", first), ("B", lines[2]), ("CIN", zero))["S"]);
        return b.Build();
    }

    private static ModuleDef CreateNoise()
    {
        ModuleBuilder b = new ModuleBuilder("NoiseSource")
        {
            Title = "Noise",
            Summary = "A shift register of 11 trits that feeds itself. It looks like chance, but repeats after 177,146 steps.",
            Doc = "With each step all trits move one place up, and the lowest one becomes the second minus the last. That is one gate, because a difference without the carry is a sum with a trit turned round.\n\n"
                + "With these two places the register goes through every pattern of 11 trits but one before it begins again: 3¹¹ - 1. The missing one is all zeros, from which it would never get away. So a reset sets all trits to +.\n\n"
                + "In binary such a register uses XOR. It is called a linear feedback shift register.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig step = b.Input("STEP", 1, NetRole.Control, true);
        Sig now = b.Wire("trits_now", NoiseTrits);
        Sig next = b.Gate(Gates.Sum, "difference", now[1], b.Gate(Gates.Sti, "turned", now[NoiseTrits - 1]));
        b.Drive(now, b.Reg("trits", Sig.Concat(next, now[0..(NoiseTrits - 1)]), step, resetTo: 1));
        b.Output("Q", now[0]);
        return b.Build();
    }

    private static ModuleDef CreateMixer()
    {
        ModuleBuilder b = new ModuleBuilder("Mixer")
        {
            Title = "Mixer and speaker",
            Summary = "Adds the three voices and sends the sum over one wire, as a dense row of +, 0 and -.",
            Doc = "One wire has only three levels, but the sum has 1,561 values. The trick is speed. The sum is added to a counter in every cycle, five million times a second. Whenever the counter runs over, the carry goes to the speaker. "
                + "A large sum makes the counter run over often, a small one rarely, a negative one makes a - of it. So the average of the wire is the sum, divided by 3⁷. "
                + "The membrane of a loudspeaker is far too slow to follow the single steps, so it does the averaging.\n\n"
                + "Audio chips call this a delta-sigma converter. The ternary one has the advantage that silence is a wire at rest, not one that jumps between two levels.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig zero = b.Const(0, 1);
        Sig two = b.Add(Adders.Ripple(MixTrits), "add_two", ("A", b.Widen(b.Input("A", SampleTrits), MixTrits)), ("B", b.Widen(b.Input("B", SampleTrits), MixTrits)), ("CIN", zero))["S"];
        Sig all = b.Add(Adders.Ripple(MixTrits), "add_three", ("A", two), ("B", b.Widen(b.Input("C", SampleTrits), MixTrits)), ("CIN", zero))["S"];
        Sig rest = b.Wire("rest_now", MixTrits);
        ModuleInstance sum = b.Add(Adders.Ripple(MixTrits), "count", ("A", rest), ("B", b.Reg("mix", all, resetTo: 0)), ("CIN", zero));
        b.Drive(rest, b.Reg("rest", sum["S"], resetTo: 0));
        b.Output("SPEAKER", b.Reg("speaker", sum["COUT"], resetTo: 0));
        return b.Build();
    }
}
