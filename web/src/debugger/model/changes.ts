import { REGISTER_NAMES, type CpuBlock, type TraceBlock, type Trit } from '../../net/protocol';

const TRAIL = 9;
export const signOf = (trit: Trit): string => (trit > 0 ? '+' : trit < 0 ? '-' : '0');

/** For example "A 41 to 42, sign 0 to +". The program counter always moves, so it is not mentioned. */
export function describeChanges(before: CpuBlock, now: CpuBlock): string {
  const parts: string[] = REGISTER_NAMES.filter((name) => before.registers[name] !== now.registers[name]).map(
    (name) => `${name} ${before.registers[name]} to ${now.registers[name]}`,
  );
  if (before.s !== now.s) {
    parts.push(`sign ${signOf(before.s)} to ${signOf(now.s)}`);
  }
  if (before.c !== now.c) {
    parts.push(`carry ${signOf(before.c)} to ${signOf(now.c)}`);
  }
  return parts.join(', ');
}

export interface Footprint {
  text: string;
  /** 0 is the instruction that ran last. */
  age: number;
  /** Asks the server for the details of this execution. */
  id: number;
}

/** What the last few instructions did, by address. */
export function trailOf(entries: TraceBlock['entries']): Map<number, Footprint> {
  const trail = new Map<number, Footprint>();
  for (const [age, entry] of entries.slice(-TRAIL).reverse().entries()) {
    if (!trail.has(entry.address)) {
      trail.set(entry.address, { text: entry.changes, age, id: entry.id });
    }
  }
  return trail;
}
