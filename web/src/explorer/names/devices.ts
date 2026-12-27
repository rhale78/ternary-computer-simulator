import type { TransistorDto } from '../../net/protocol';
import type { NodeName } from './nodes';

/** The name of a transistor, in units of the drawing. */
export interface DeviceName {
  text: string;
  /** Where the text begins, and its middle line. */
  x: number;
  y: number;
}

/** Height of the text and width of a letter for which there is room. At a deeper zoom the text is smaller than that. */
export const DEVICE_SIZE = 2.05;
export const DEVICE_LETTER = 1.2;
const STEP = 0.35;

interface Box {
  x1: number;
  y1: number;
  x2: number;
  y2: number;
}

const meet = (a: Box, b: Box): boolean => a.x1 < b.x2 && b.x1 < a.x2 && a.y1 < b.y2 && b.y1 < a.y2;

/** Puts the name of each transistor (P1, N1 ...) beside it: behind the channel, or where else no wire and no other text is near. */
export function nameDevices(drawing: TransistorDto, nodes: readonly NodeName[] = []): DeviceName[] {
  const taken: Box[] = drawing.devices.map((d) => {
    const [front, back] = [-2.7, 0.15];
    const [u1, u2] = d.mirrored ? [-back, -front] : [front, back];
    return d.rotated ? { x1: d.x - 1.6, y1: d.y + u1, x2: d.x + 1.6, y2: d.y + u2 } : { x1: d.x + u1, y1: d.y - 1.6, x2: d.x + u2, y2: d.y + 1.6 };
  });
  for (const { points: p } of drawing.wires) {
    for (let i = 2; i < p.length; i += 2) {
      taken.push({ x1: Math.min(p[i - 2]!, p[i]!) - 0.2, y1: Math.min(p[i - 1]!, p[i + 1]!) - 0.2, x2: Math.max(p[i - 2]!, p[i]!) + 0.2, y2: Math.max(p[i - 1]!, p[i + 1]!) + 0.2 });
    }
  }
  for (const { text, x, y, side } of drawing.labels) {
    const w = text.length * 0.66 + 0.5;
    const left = side === 'left' ? x - w : side === 'right' ? x : x - w / 2;
    const top = side === 'above' ? y - 1.8 : side === 'below' ? y : y - 0.8;
    taken.push({ x1: left, y1: top, x2: left + w, y2: top + 1.7 });
  }
  for (const { text, x, y } of nodes) {
    const half = text.length * 0.3 + 0.15;
    taken.push({ x1: x - half, y1: y - 0.6, x2: x + half, y2: y + 0.6 });
  }
  return drawing.devices.map((d) => {
    const w = d.name.length * DEVICE_LETTER;
    const h = DEVICE_SIZE * 0.72;
    // Behind the channel, the middle first; the wanted place is the left middle of the text.
    const [wx, wy] = d.rotated ? [d.x + 1.8, d.y + (d.mirrored ? 1.6 : -1.6)] : [d.mirrored ? d.x - 0.35 - w : d.x + 0.35, d.y];
    let best: DeviceName = { text: d.name, x: wx, y: wy };
    let bestDistance = Infinity;
    for (let dx = -16; dx <= 16; dx++) {
      for (let dy = -12; dy <= 12; dy++) {
        const distance = Math.hypot(dx, dy * 0.8);
        const [x, y] = [wx + dx * STEP, wy + dy * STEP];
        if (distance < bestDistance && !taken.some((other) => meet({ x1: x, y1: y - h / 2, x2: x + w, y2: y + h / 2 }, other))) {
          best = { text: d.name, x, y };
          bestDistance = distance;
        }
      }
    }
    taken.push({ x1: best.x - 0.15, y1: best.y - h / 2 - 0.1, x2: best.x + w + 0.15, y2: best.y + h / 2 + 0.1 });
    return best;
  });
}
