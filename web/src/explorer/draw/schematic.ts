import { LEVEL_FLOATING } from '../../net/protocol';
import type { TransistorDto } from '../../net/protocol';
import { DEVICE_SIZE } from '../names/devices';
import { NODE_SIZE } from '../names/nodes';
import { GROUP_SIZE } from '../scene/schematic';
import { passing } from './conduct';
import { INK, LEVEL_UNKNOWN, LEVELS, SILK, SILK_DIM, WEIGHT } from './palette';
import type { Renderer, Sight } from './renderer';

type Device = TransistorDto['devices'][number];

/** What the drawing needs of a renderer, so that the lab can show the same picture in a panel. */
export type Drawer = Pick<Renderer, 'ctx' | 'rects' | 'texts' | 'dots' | 'levels' | 'silk' | 'dim' | 'look' | 'objects' | 'alive'>;

/** Width of a conducting channel and height of the sign in it, in units of the drawing. */
const CHANNEL = 0.95;
const SIGN = 1.05;

/** Time between two waves of switching when it can be followed. */
const WAVE = 420;

/** The inside of a gate: its transistors between the three supply rails. */
export function drawSchematic(r: Drawer, s: Sight): void {
  const schematic = s.part.schematic!;
  const { drawing } = schematic;
  const { k } = s;
  const ox = s.x + schematic.ox * k;
  const oy = s.y + schematic.oy * k;
  const levels = s.part.fets;
  const flags = drawing.nodes.length;
  const level = (node: number): number => (levels ? levels[node]! : (drawing.nodes[node]!.level ?? LEVEL_UNKNOWN));
  const line = Math.min(4.5, Math.max(1, 0.15 * k));

  for (const block of drawing.blocks) {
    r.rects.add(r.silk, s.alpha * 0.06, ox + (block.x1 - 0.8) * k, oy + (block.y1 - 0.6) * k, (block.x2 - block.x1 + 1.6) * k, (block.y2 - block.y1 + 1.2) * k);
  }
  for (const wire of drawing.wires) {
    const at = level(wire.node);
    const rail = drawing.nodes[wire.node]!.kind === 'rail';
    const thick = line * WEIGHT[at]! * (rail ? 1.5 : 1);
    if (at === LEVEL_FLOATING) {
      dashed(r, s.alpha, wire.points, ox, oy, k, line);
    } else {
      path(r, r.levels[at]!, s.alpha, wire.points, ox, oy, k, thick);
    }
  }
  for (const lead of schematic.leads) {
    const at = level(lead.node);
    if (at === LEVEL_FLOATING) {
      dashed(r, s.alpha, lead.points, s.x, s.y, k, line);
    } else {
      path(r, r.levels[at]!, s.alpha, lead.points, s.x, s.y, k, line * WEIGHT[at]!);
    }
  }
  for (const at of drawing.dots) {
    const { kind } = drawing.nodes[at.node]!;
    const dot = Math.max(3, line * WEIGHT[level(at.node)]! * (kind === 'rail' ? 1.5 : 1) * 1.9);
    r.rects.add(r.levels[level(at.node)]!, s.alpha, ox + at.x * k - dot / 2, oy + at.y * k - dot / 2, dot, dot);
  }
  for (const device of drawing.devices) {
    r.objects++;
    transistor(r, s, device, ox, oy, k, line, levels !== null && levels[flags + device.id] === 1, level);
  }
  bubbles(r, s, drawing.devices, ox, oy, k, line, level);
  electrons(r, s);
  names(r, s, ox, oy, k, level);
}

function path(r: Drawer, slot: number, alpha: number, p: number[], ox: number, oy: number, k: number, thickness: number): void {
  for (let i = 2; i < p.length; i += 2) {
    r.rects.line(slot, alpha, ox + p[i - 2]! * k, oy + p[i - 1]! * k, ox + p[i]! * k, oy + p[i + 1]! * k, thickness);
  }
}

function dashed(r: Drawer, alpha: number, p: number[], ox: number, oy: number, k: number, thickness: number): void {
  for (let i = 2; i < p.length; i += 2) {
    r.rects.dashes(r.levels[LEVEL_FLOATING]!, alpha, ox + p[i - 2]! * k, oy + p[i - 1]! * k, ox + p[i]! * k, oy + p[i + 1]! * k, thickness, 5, 4);
  }
}

/**
 * A MOSFET: gate plate, channel, and the two ends. A channel that does not conduct is three separate strokes. A conducting one
 * is a solid bar in the colour of the level it passes on, wide enough for the sign of that level; when its two ends have
 * different levels, each half has the colour of its end and there is no sign. A thick gate plate means high threshold: the gate has to be two
 * levels away from the channel, not one. The bubble marks a P device.
 */
function transistor(r: Drawer, s: Sight, d: Device, ox: number, oy: number, k: number, line: number, on: boolean, level: (node: number) => number): void {
  const cx = ox + d.x * k;
  const cy = oy + d.y * k;
  // u runs from the gate to the channel, v along the channel.
  const put = (slot: number, alpha: number, u1: number, v1: number, u2: number, v2: number, thickness: number): void => {
    if (d.mirrored) {
      u1 = -u1;
      u2 = -u2;
    }
    if (d.rotated) {
      r.rects.line(slot, alpha, cx + v1 * k, cy + u1 * k, cx + v2 * k, cy + u2 * k, thickness);
    } else {
      r.rects.line(slot, alpha, cx + u1 * k, cy + v1 * k, cx + u2 * k, cy + v2 * k, thickness);
    }
  };
  const a = s.alpha;
  const gate = level(d.gate);
  const plate = d.threshold === 'high' ? Math.max(2.5, 0.5 * k) : Math.max(1.2, 0.17 * k);
  put(r.levels[gate]!, a, -3, 0, d.type === 'p' ? -2.45 : -1.55, 0, line * WEIGHT[gate]!);
  put(r.silk, a, -1.55, -1.15, -1.55, 1.15, plate);

  // The end that lies at the smaller coordinate belongs to one of the two nodes.
  const first = s.part.schematic!.end(d, d.drain);
  const drainFirst = d.rotated ? first[0] < d.x : first[1] < d.y;
  const upper = level(drainFirst ? d.drain : d.source);
  const lower = level(drainFirst ? d.source : d.drain);
  const upperSlot = r.levels[upper]!;
  const lowerSlot = r.levels[lower]!;
  put(upperSlot, a, 0, -2, 0, -1.2, line * WEIGHT[upper]!);
  put(upperSlot, a, 0, -1.2, -0.85, -1.2, line * WEIGHT[upper]!);
  put(lowerSlot, a, 0, 2, 0, 1.2, line * WEIGHT[lower]!);
  put(lowerSlot, a, 0, 1.2, -0.85, 1.2, line * WEIGHT[lower]!);
  if (on) {
    // Between the gate plate and the two ends.
    const wide = Math.max(2.5, CHANNEL * k);
    // The rim sets it apart from the wires. Far away it would hide the colour.
    if (wide >= 7) {
      // Four strokes and no larger bar below, because all strokes of one colour are drawn together, some of them on top.
      const rim = Math.max(1, 0.07 * k);
      const [near, far] = [-0.72 - CHANNEL / 2, -0.72 + CHANNEL / 2];
      put(r.silk, a, near, -1.5, near, 1.5, rim);
      put(r.silk, a, far, -1.5, far, 1.5, rim);
      put(r.silk, a, near, -1.5, far, -1.5, rim);
      put(r.silk, a, near, 1.5, far, 1.5, rim);
    }
    // A stroke reaches half its thickness past its ends. Without that the bars of two transistors in a row would grow together.
    const cap = Math.min(0.74, wide / 2 / k);
    if (upper === lower) {
      put(upperSlot, a, -0.72, cap - 1.5, -0.72, 1.5 - cap, wide);
    } else {
      put(upperSlot, a, -0.72, cap - 1.5, -0.72, -cap, wide);
      put(lowerSlot, a, -0.72, cap, -0.72, 1.5 - cap, wide);
    }
    const sign = passing(upper, lower);
    const size = SIGN * k;
    if (size >= 8 && sign.length === 1) {
      const u = d.mirrored ? 0.72 : -0.72;
      r.texts.add(sign, cx + (d.rotated ? 0 : u) * k, cy + (d.rotated ? u : 0) * k + size * 0.36, size, 1, INK, a, 'center');
    }
  } else {
    const thin = Math.max(1, 0.13 * k);
    put(r.dim, a, -0.85, -1.5, -0.85, -0.9, thin);
    put(r.dim, a, -0.85, -0.3, -0.85, 0.3, thin);
    put(r.dim, a, -0.85, 0.9, -0.85, 1.5, thin);
  }
}

function bubbles(r: Drawer, s: Sight, devices: Device[], ox: number, oy: number, k: number, line: number, level: (node: number) => number): void {
  const { ctx } = r;
  if (k < 1.5) {
    return;
  }
  ctx.lineWidth = Math.max(1, line);
  ctx.globalAlpha = s.alpha;
  for (let at = 0; at <= LEVEL_UNKNOWN; at++) {
    let any = false;
    ctx.beginPath();
    for (const d of devices) {
      if (d.type === 'p' && level(d.gate) === at) {
        const u = d.mirrored ? 2.05 : -2.05;
        const x = ox + (d.x + (d.rotated ? 0 : u)) * k;
        const y = oy + (d.y + (d.rotated ? u : 0)) * k;
        ctx.moveTo(x + 0.42 * k, y);
        ctx.arc(x, y, 0.42 * k, 0, Math.PI * 2);
        any = true;
      }
    }
    if (any) {
      ctx.strokeStyle = LEVELS[at]!;
      ctx.stroke();
    }
  }
  ctx.globalAlpha = 1;
}

function electrons(r: Drawer, s: Sight): void {
  const { part } = s;
  const { look } = r;
  if (!look.filters.electrons || part.flows.length === 0) {
    return;
  }
  const slow = look.pace;
  const wave = WAVE * slow;
  const life = 500 + 600 * slow;
  const age = look.now - part.flowsFrom;
  let last = 0;
  for (const flow of part.flows) {
    last = Math.max(last, flow.wave);
    const t = age - flow.wave * wave;
    if (t < 0 || t > life) {
      continue;
    }
    const strength = Math.min(1, t / 80) * Math.min(1, (life - t) / 300) * (0.5 + 0.5 * slow) * s.alpha;
    r.dots.run(flow.points, flow.points.length, s.x, s.y, s.k, 1, look.reduced ? 0 : t * (0.06 + 0.06 * slow), strength, Math.min(4, Math.max(1.4, 0.24 * s.k)), look.reduced);
  }
  if (age < last * wave + life) {
    r.alive = true;
  }
}

function names(r: Drawer, s: Sight, ox: number, oy: number, k: number, level: (node: number) => number): void {
  if (!r.look.filters.labels) {
    return;
  }
  const { drawing, groups, names: added, devices } = s.part.schematic!;
  const large = Math.min(14, GROUP_SIZE * k);
  if (large >= 9) {
    for (const group of groups) {
      r.texts.add(group.text, ox + group.x * k, oy + group.y * k, large, 0, SILK_DIM, s.alpha, 'center');
    }
  }
  // The places have room for the smallest text at this zoom, so a whole flip-flop has the names of its transistors as well.
  if (DEVICE_SIZE * k >= 8) {
    const small = Math.min(12, Math.max(8, 0.95 * k));
    for (const name of devices) {
      r.texts.add(name.text, ox + name.x * k, oy + name.y * k + small * 0.36, small, 0, SILK_DIM, s.alpha * 0.8, 'left');
    }
  }
  const size = Math.min(15, 1.15 * k);
  if (size < 8) {
    // Without the voltages nobody could tell which line is which, so these stay a little longer.
    const rail = Math.min(10, 1.7 * k);
    for (const label of drawing.labels) {
      if (rail >= 9 && drawing.nodes[label.node]!.kind === 'rail') {
        r.texts.add(label.text, ox + label.x * k, oy + label.y * k + (label.side === 'above' ? -3 : rail + 1), rail, 0, LEVELS[level(label.node)]!, s.alpha, 'center');
      }
    }
    return;
  }
  const fade = Math.min(1, (size - 7.4) / 1.6) * s.alpha;
  for (const label of drawing.labels) {
    const x = ox + label.x * k;
    const y = oy + label.y * k;
    const at = LEVELS[level(label.node)]!;
    const gap = 0.35 * k;
    if (label.side === 'left' || label.side === 'right') {
      r.texts.add(label.text, label.side === 'left' ? x - gap : x + gap, y + size * 0.36, size, 0, at, fade, label.side === 'left' ? 'right' : 'left');
    } else {
      r.texts.add(label.text, x, label.side === 'above' ? y - gap - 1 : y + gap + size * 0.8, size, 0, at, fade, 'center');
    }
  }
  for (const name of added) {
    if (name.leader) {
      const [x1, y1, x2, y2] = name.leader;
      const { ctx } = r;
      ctx.globalAlpha = fade * 0.55;
      ctx.strokeStyle = SILK_DIM;
      ctx.lineWidth = 1;
      ctx.beginPath();
      ctx.moveTo(ox + x1 * k, oy + y1 * k);
      ctx.lineTo(ox + x2 * k, oy + y2 * k);
      ctx.stroke();
      ctx.globalAlpha = 1;
    }
    const height = Math.min(size, NODE_SIZE * k);
    r.texts.add(name.text, ox + name.x * k, oy + name.y * k + height * 0.36, height, 0, LEVELS[level(name.node)]!, fade, 'center');
  }
  for (const pin of drawing.pins) {
    const x = ox + pin.x * k;
    const y = oy + pin.y * k;
    r.texts.add(pin.name, pin.side === 'left' ? x - 0.2 * k : x + 0.2 * k, y - 0.45 * k, Math.min(16, 1.3 * k), 1, SILK, fade, pin.side === 'left' ? 'left' : 'right');
  }
}
