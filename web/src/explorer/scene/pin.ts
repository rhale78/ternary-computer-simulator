import { TINY, wirePixels } from '../layout/labels';
import type { Geometry, Pin } from '../layout/types';
import { pinText } from '../names/words';

/** A pin in a drawing: of the part with this index, or with -1 of the open part itself. */
export interface PinPlace {
  child: number;
  port: string;
}

/** Pixels a pointer may miss a pin by. */
const REACH = 5;

/** The pin under the pointer: on its pad or on its name, which stands beside it within the part. */
export function pinAt(g: Geometry, x: number, y: number, k: number): PinPlace | null {
  let best: PinPlace | null = null;
  let bestDistance = Infinity;
  const size = Math.min(12, 6.5 * k);
  const look = (pin: Pin, child: number, left: number, top: number): void => {
    const [dx, dy] = [(x - left - pin.x) * k, (y - top - pin.y) * k];
    const level = pin.side === 'W' || pin.side === 'E';
    const along = Math.abs(level ? dy : dx);
    const inward = pin.side === 'W' ? dx : pin.side === 'E' ? -dx : pin.side === 'N' ? dy : -dy;
    const name = size < TINY ? 0 : 4 + 2 * k + (level ? pinText(pin.port).length * size * 0.55 : size * 1.2);
    if (inward >= -REACH && inward <= Math.max(REACH, name) && along <= Math.max(REACH, size / 2, wirePixels(pin.width, k) / 2 + 1) && along < bestDistance) {
      best = { child, port: pin.port };
      bestDistance = along;
    }
  };
  g.nodes.forEach((node, i) => node.pins.forEach((pin) => look(pin, i, node.x, node.y)));
  g.ports.forEach((pin) => look(pin, -1, 0, 0));
  // The legs of an open package, with all their trits, and their names behind the wall.
  for (const { port, side, leg, count } of g.die?.bonds ?? []) {
    const level = side === 'W' || side === 'E';
    const half = (Math.abs(level ? leg.dy : leg.dx) * count * k) / 2;
    const along = Math.abs(level ? y - leg.y : x - leg.x) * k;
    const inward = (level ? Math.abs(x - leg.x) : Math.abs(y - leg.y)) * k;
    const far = Math.max(0, along - half);
    if (inward <= g.die!.wall * k + 4 + pinText(port).length * 6 && far <= 14 && far < bestDistance) {
      best = { child: -1, port };
      bestDistance = far;
    }
  }
  return best;
}
