import type { TransistorDto } from '../../net/protocol';
import { nodeWords } from './facts';

/** A name for a wire between transistors, in units of the drawing. */
export interface NodeName {
  node: number;
  text: string;
  /** Middle of the text. */
  x: number;
  y: number;
  /** Line to the wire when the name does not stand beside it: x1, y1, x2, y2. */
  leader: readonly [number, number, number, number] | null;
}

interface Box {
  x1: number;
  y1: number;
  x2: number;
  y2: number;
}

export const NODE_SIZE = 1.05;
const LETTER = 0.58;
const STEP = 0.5;

const meet = (a: Box, b: Box): boolean => a.x1 < b.x2 && b.x1 < a.x2 && a.y1 < b.y2 && b.y1 < a.y2;

/** Names the wires that the drawing itself leaves without one, in free places as near to them as possible. */
export function nameNodes(drawing: TransistorDto): NodeName[] {
  const taken: Box[] = drawing.devices.map((d) => (d.rotated ? { x1: d.x - 2, y1: d.y - 2.2, x2: d.x + 4, y2: d.y + 2.2 } : { x1: d.x - 2.4, y1: d.y - 1.4, x2: d.x + 2.4, y2: d.y + 1.4 }));
  for (const { points: p } of drawing.wires) {
    for (let i = 2; i < p.length; i += 2) {
      taken.push({ x1: Math.min(p[i - 2]!, p[i]!) - 0.12, y1: Math.min(p[i - 1]!, p[i + 1]!) - 0.12, x2: Math.max(p[i - 2]!, p[i]!) + 0.12, y2: Math.max(p[i - 1]!, p[i + 1]!) + 0.12 });
    }
  }
  for (const { text, x, y, side } of drawing.labels) {
    const w = text.length * 0.66 + 0.5;
    const left = side === 'left' ? x - w : side === 'right' ? x : x - w / 2;
    const top = side === 'above' ? y - 1.8 : side === 'below' ? y : y - 0.8;
    taken.push({ x1: left, y1: top, x2: left + w, y2: top + 1.7 });
  }
  const labelled = new Set(drawing.labels.map((label) => label.node));
  const names: NodeName[] = [];
  for (const { id, name } of drawing.nodes) {
    const wires = drawing.wires.filter((wire) => wire.node === id);
    if (labelled.has(id) || wires.length === 0) {
      continue;
    }
    const text = nodeWords(name);
    const w = text.length * LETTER + 0.3;
    const h = NODE_SIZE + 0.15;
    const anchors = wires.flatMap(({ points }) => along(points));
    let best: NodeName | null = null;
    search: for (const [dx, dy, distance] of offsets(w, h)) {
      for (const [x, y] of anchors) {
        const box = { x1: x + dx - w / 2, y1: y + dy - h / 2, x2: x + dx + w / 2, y2: y + dy + h / 2 };
        if (!taken.some((other) => meet(box, other))) {
          const near = [Math.max(box.x1, Math.min(box.x2, x)), Math.max(box.y1, Math.min(box.y2, y))] as const;
          best = { node: id, text, x: x + dx, y: y + dy, leader: distance > 0.7 ? [...near, x, y] : null };
          break search;
        }
      }
    }
    if (best) {
      names.push(best);
      taken.push({ x1: best.x - w / 2, y1: best.y - h / 2, x2: best.x + w / 2, y2: best.y + h / 2 });
    }
  }
  return names;
}

/** Points along a line, those in the middle of its pieces first. */
function along(p: readonly number[]): [number, number][] {
  const found: [number, number, number][] = [];
  for (let i = 2; i < p.length; i += 2) {
    const length = Math.hypot(p[i]! - p[i - 2]!, p[i + 1]! - p[i - 1]!);
    const steps = Math.max(1, Math.round(length / STEP));
    for (let j = 0; j <= steps; j++) {
      const t = j / steps;
      found.push([p[i - 2]! + (p[i]! - p[i - 2]!) * t, p[i - 1]! + (p[i + 1]! - p[i - 1]!) * t, Math.abs(t - 0.5) * length]);
    }
  }
  return found.sort((a, b) => a[2] - b[2]).map(([x, y]) => [x, y]);
}

/** Ways from a wire to the middle of a box, the shortest gap first, with that gap. */
function offsets(w: number, h: number): [number, number, number][] {
  const all: [number, number, number][] = [];
  for (let dx = -12; dx <= 12; dx += STEP) {
    for (let dy = -8; dy <= 8; dy += STEP) {
      all.push([dx, dy, Math.hypot(Math.max(0, Math.abs(dx) - w / 2), Math.max(0, Math.abs(dy) - h / 2))]);
    }
  }
  return all.sort((a, b) => a[2] - b[2]);
}
