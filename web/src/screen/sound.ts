import { toTrits } from '../design/number';
import type { Status } from '../net/protocol';

const LOUDEST = 13;
/** Three voices at full volume must not clip. */
const PER_VOICE = 0.22;
/** Short ramps hide the click that a jump in the signal would make. */
const RAMP = 0.006;

/** The steps of an envelope last 3 to the power of 11 + speed cycles of this clock, whatever speed the machine is set to. The tones do not depend on it either. */
const CLOCK = 5_000_000;

/** When the volume changes, in seconds from the beginning of the note, and to what. The same rules as VoiceState.After in the machine. */
export function levelsOf(volume: number, envelope: number): { at: number; volume: number }[] {
  const trits = toTrits(envelope, 18);
  const step = 3 ** (11 + 3 * trits[0]! + trits[1]!) / CLOCK;
  const levels: { at: number; volume: number }[] = [];
  let now = volume;
  for (let i = 0; i < 16; i++) {
    const next = Math.min(LOUDEST, Math.max(0, now + trits[17 - i]!));
    if (next !== now) {
      levels.push({ at: (i + 1) * step, volume: next });
      now = next;
    }
  }
  return levels;
}

interface Voice {
  /** The note that sounds, so that the same status twice does not begin it anew. */
  note: string;
  side: StereoPannerNode;
  gain: GainNode;
  square: OscillatorNode;
  triangle: OscillatorNode;
  noise: AudioBufferSourceNode;
  /** Which of the three sources is heard: a gain for each, in the order square, triangle, noise. */
  mix: [GainNode, GainNode, GainNode];
}

/** The three voices of ports 80 to 85. Browsers allow sound only after the user did something, so `start` is called from a click. */
export class Sound {
  private context: AudioContext | null = null;
  private master: GainNode | null = null;
  private voices: Voice[] = [];
  private volume = 0.5;
  private wanted: Status['voices'] = [];

  start(): void {
    if (this.context) {
      void this.context.resume();
      return;
    }
    const context = new AudioContext();
    this.context = context;
    this.master = context.createGain();
    this.master.gain.value = this.volume;
    this.master.connect(context.destination);
    this.voices = [0, 1, 2].map(() => makeVoice(context, this.master as GainNode));
    this.play(this.wanted);
  }

  /** 0 to 1; 0 is silence. */
  setVolume(volume: number): void {
    this.volume = volume;
    if (this.context && this.master) {
      this.master.gain.setTargetAtTime(volume, this.context.currentTime, RAMP);
    }
  }

  play(voices: Status['voices']): void {
    this.wanted = voices;
    const now = this.context?.currentTime ?? 0;
    this.voices.forEach((voice, i) => {
      const { frequency = 0, volume = 0, wave = 0, side = 0, envelope = 0, note = 0 } = voices[i] ?? {};
      const same = `${note} ${frequency} ${volume}`;
      if (same === voice.note) {
        return;
      }
      voice.note = same;
      const gainOf = (level: number): number => (frequency > 0 ? (Math.min(level, LOUDEST) / LOUDEST) * PER_VOICE : 0);
      const levels = frequency > 0 ? levelsOf(volume, envelope) : [];
      const heard = Math.max(gainOf(volume), ...levels.map((level) => gainOf(level.volume)));
      voice.gain.gain.cancelScheduledValues(now);
      voice.gain.gain.setTargetAtTime(gainOf(volume), now, RAMP);
      for (const level of levels) {
        voice.gain.gain.setTargetAtTime(gainOf(level.volume), now + level.at, RAMP);
      }
      voice.side.pan.setValueAtTime(side, now);
      if (heard > 0) {
        const pitch = Math.min(frequency, 20_000);
        voice.square.frequency.setValueAtTime(pitch, now);
        voice.triangle.frequency.setValueAtTime(pitch, now);
        voice.noise.playbackRate.setValueAtTime(Math.min(8, Math.max(0.02, pitch / 4000)), now);
        voice.mix.forEach((gain, kind) => gain.gain.setTargetAtTime(kind === wave + 1 ? 1 : 0, now, RAMP));
      }
    });
  }

  close(): void {
    void this.context?.close();
    this.context = null;
    this.voices = [];
  }
}

function makeVoice(context: AudioContext, output: AudioNode): Voice {
  const side = context.createStereoPanner();
  side.connect(output);
  const gain = context.createGain();
  gain.gain.value = 0;
  gain.connect(side);
  const square = context.createOscillator();
  square.type = 'square';
  const triangle = context.createOscillator();
  triangle.type = 'triangle';
  const noise = context.createBufferSource();
  noise.buffer = noiseBuffer(context);
  noise.loop = true;
  const mix = [square, triangle, noise].map((source) => {
    const share = context.createGain();
    share.gain.value = 0;
    source.connect(share).connect(gain);
    source.start();
    return share;
  }) as Voice['mix'];
  return { note: '', side, gain, square, triangle, noise, mix };
}

/** Random levels -1, 0 and +1: ternary noise. */
function noiseBuffer(context: AudioContext): AudioBuffer {
  const buffer = context.createBuffer(1, context.sampleRate, context.sampleRate);
  const samples = buffer.getChannelData(0);
  for (let i = 0; i < samples.length; i++) {
    samples[i] = Math.floor(Math.random() * 3) - 1;
  }
  return buffer;
}
