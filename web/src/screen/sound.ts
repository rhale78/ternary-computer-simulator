import type { Status } from '../net/protocol';

const LOUDEST = 13;
/** Three voices at full volume must not clip. */
const PER_VOICE = 0.22;
/** Short ramps hide the click that a jump in the signal would make. */
const RAMP = 0.006;

interface Voice {
  gain: GainNode;
  square: OscillatorNode;
  triangle: OscillatorNode;
  noise: AudioBufferSourceNode;
  /** Which of the three sources is heard: a gain for each, in the order square, triangle, noise. */
  mix: [GainNode, GainNode, GainNode];
}

/** The three voices of ports 81 to 84. Browsers allow sound only after the user did something, so `start` is called from a click. */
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
      const { frequency = 0, volume = 0, wave = 0 } = voices[i] ?? {};
      const heard = frequency > 0 ? (Math.min(volume, LOUDEST) / LOUDEST) * PER_VOICE : 0;
      voice.gain.gain.setTargetAtTime(heard, now, RAMP);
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
  const gain = context.createGain();
  gain.gain.value = 0;
  gain.connect(output);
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
  return { gain, square, triangle, noise, mix };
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
