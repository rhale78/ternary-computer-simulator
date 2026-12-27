import type { NetRole } from '../../net/protocol';

export type WireClass = 'data' | 'address' | 'control' | 'clock' | 'flag' | 'power';

export interface Filters extends Record<WireClass, boolean> {
  passives: boolean;
  labels: boolean;
  values: boolean;
  electrons: boolean;
  activity: boolean;
  critical: boolean;
}

export const DEFAULT_FILTERS: Filters = {
  data: true,
  address: true,
  control: true,
  clock: true,
  flag: true,
  power: true,
  passives: true,
  labels: true,
  values: true,
  electrons: true,
  activity: true,
  critical: false,
};

/** Reset travels with the clock: both reach every register and are hidden together. */
export const classOf = (net: { name: string; role: NetRole }): WireClass => (net.role === 'clock' || net.name === 'RST' || net.name === 'reset' ? 'clock' : net.role);

/** Board only: which wires join a small part to the supply. They leave the drawing together with the small parts. `pins` are the places of the pins of those parts. */
export function supplyStubs(wires: readonly { power: boolean; points: ArrayLike<number> }[], pins: readonly (readonly number[])[]): boolean[] {
  const atPin = (x: number, y: number): boolean => pins.some((pin) => Math.abs(pin[0]! - x) < 0.01 && Math.abs(pin[1]! - y) < 0.01);
  return wires.map(({ power, points }) => {
    const last = points.length - 2;
    return power && (atPin(points[0]!, points[1]!) || atPin(points[last]!, points[last + 1]!));
  });
}
