import { LEVEL_PLUS, type TransistorDto } from '../../net/protocol';

/** What a conducting transistor passes on. `between`: its two ends have different levels, so current flows through it. */
export type Passing = '+' | '0' | '-' | 'between' | 'floating';

/** One transistor at this moment. */
export interface Channel {
  /** Null while it does not conduct. */
  passes: Passing | null;
  /** Level codes at the two ends of the channel. */
  drain: number;
  source: number;
}

/**
 * A closed switch joins its two ends, so at rest both have the same level and that is the one it passes. They differ while
 * two transistors pull at one node: for example when an ordinary gate with two levels gets a 0. Then no single level is true.
 */
export function passing(drain: number, source: number): Passing {
  if (drain > LEVEL_PLUS || source > LEVEL_PLUS) {
    return 'floating';
  }
  return drain === source ? (['-', '0', '+'] as const)[drain]! : 'between';
}

/** @param bytes A `fets` block: one level per node, then 1 for every transistor that conducts. */
export function channelsOf(devices: readonly Pick<TransistorDto['devices'][number], 'drain' | 'source'>[], nodes: number, bytes: ArrayLike<number>): Channel[] {
  return devices.map((device, i) => {
    const [drain, source] = [bytes[device.drain]!, bytes[device.source]!];
    return { passes: bytes[nodes + i] === 1 ? passing(drain, source) : null, drain, source };
  });
}

export interface Tally {
  all: number;
  on: number;
  plus: number;
  zero: number;
  minus: number;
  /** Conducting, but without one level: between two levels, or floating. */
  other: number;
}

export function tally(channels: readonly Channel[]): Tally {
  const count = (...kinds: Passing[]): number => channels.filter(({ passes }) => passes !== null && kinds.includes(passes)).length;
  return { all: channels.length, on: channels.filter(({ passes }) => passes !== null).length, plus: count('+'), zero: count('0'), minus: count('-'), other: count('between', 'floating') };
}
