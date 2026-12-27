import { LEVEL_PLUS } from '../../net/protocol';
import { LEG, PITCH } from '../layout/board';
import { fitTitle, TINY } from '../layout/labels';
import { bondPath, legNames } from '../layout/seat';
import type { GeoNode, Pin } from '../layout/types';
import type { Kit } from '../scene/library';
import { pinText } from '../names/words';
import { ground, LEVELS, LEVEL_UNKNOWN, MASK, MASK_DEEP, SILK, SILK_DIM } from './palette';
import { faceName, type Renderer, type Sight } from './renderer';

const BODY = '#0a1f1a';
const BODY_EDGE = '#3a5a51';
const METAL = '#b4c2ba';
const METAL_DARK = '#71867d';
const CERAMIC = '#c3cbbd';
const LIT_GREEN = '#a6ffd0';

/** The bare board: its edge, and a hole for a screw in every corner. */
export function boardGround(r: Renderer, s: Sight): void {
  const { ctx } = r;
  const radius = 14 * s.k;
  ctx.fillStyle = MASK;
  ctx.beginPath();
  ctx.roundRect(s.x, s.y, s.w, s.h, radius);
  ctx.fill();
  ctx.strokeStyle = SILK_DIM;
  ctx.globalAlpha = 0.35;
  ctx.lineWidth = Math.max(1, 1.2 * s.k);
  ctx.stroke();
  ctx.globalAlpha = 1;
  const at = 13 * s.k;
  for (const [x, y] of [[s.x + at, s.y + at], [s.x + s.w - at, s.y + at], [s.x + at, s.y + s.h - at], [s.x + s.w - at, s.y + s.h - at]] as const) {
    ctx.fillStyle = METAL_DARK;
    ctx.beginPath();
    ctx.arc(x, y, 7 * s.k, 0, Math.PI * 2);
    ctx.fill();
    ctx.fillStyle = MASK_DEEP;
    ctx.beginPath();
    ctx.arc(x, y, 4.4 * s.k, 0, Math.PI * 2);
    ctx.fill();
  }
}

/** Holes, printed references and bus names. */
export function boardPrint(r: Renderer, s: Sight): void {
  const { kit, levels } = s.part;
  const inside = kit.inside!;
  const { board } = inside;
  const { ctx, look } = r;
  if (!board) {
    return;
  }
  if (look.filters.power) {
    const radius = Math.max(1.2, 1.7 * s.k);
    ctx.beginPath();
    for (let i = 0; i < board.vias.length; i += 3) {
      const x = s.x + board.vias[i + 1]! * s.k;
      const y = s.y + board.vias[i + 2]! * s.k;
      ctx.moveTo(x + radius, y);
      ctx.arc(x, y, radius, 0, Math.PI * 2);
    }
    ctx.fillStyle = METAL;
    ctx.fill();
    if (s.k > 1.4) {
      ctx.beginPath();
      for (let i = 0; i < board.vias.length; i += 3) {
        const x = s.x + board.vias[i + 1]! * s.k;
        const y = s.y + board.vias[i + 2]! * s.k;
        ctx.moveTo(x + radius * 0.45, y);
        ctx.arc(x, y, radius * 0.45, 0, Math.PI * 2);
      }
      ctx.fillStyle = MASK_DEEP;
      ctx.fill();
    }
  }
  const size = Math.min(14, 7.4 * s.k);
  if (look.filters.labels && look.filters.passives && size >= 6.5) {
    for (const ref of board.refs) {
      r.texts.add(ref.text, s.x + ref.x * s.k, s.y + ref.y * s.k + size * 0.36, size, 0, SILK_DIM, 1, 'center');
    }
  }
  const large = Math.min(20, 11 * s.k);
  if (large >= 8) {
    for (const caption of board.captions) {
      const wire = inside.wires[caption.wire]!;
      if (!look.filters[kit.classes[caption.wire]!]) {
        continue;
      }
      const x = s.x + caption.x * s.k;
      const y = s.y + caption.y * s.k;
      const name = look.filters.labels ? caption.text : '';
      const value = look.filters.values && levels ? r.valueText(levels, wire, kit.cell.nets?.[wire.net]?.name) : '';
      const indent = name === '' ? 0 : name.length * large * 0.5 + large * 0.7;
      if (name === '' && value === '') {
        continue;
      }
      // Other traces cross here, and a line through a number makes it unreadable.
      r.ctx.fillStyle = MASK;
      r.ctx.globalAlpha = 0.88;
      r.ctx.fillRect(x - large * 0.3, y - large * 0.95, indent + value.length * large * 0.62 + large * 0.6, large * 1.25);
      r.ctx.globalAlpha = 1;
      r.texts.add(name, x, y, large, 0, SILK, 0.9, 'left');
      r.texts.add(value, x + indent, y, large, 2, SILK, 1, 'left');
    }
  }
  if (look.filters.labels) {
    const title = 25 * s.k;
    const right = s.x + s.w - 34 * s.k;
    const base = s.y + s.h - 20 * s.k;
    r.texts.add('TERN-1', right, base, title, 1, SILK, 0.92, 'right');
    if (7.6 * s.k >= 7) {
      r.texts.add('balanced ternary computer', right - title * 3.9, base, 8.4 * s.k, 0, SILK_DIM, 1, 'right');
    }
  }
}

/** One part of the board. `shut` is 1 for a closed part and 0 when its inside has taken over. */
export function boardPart(r: Renderer, s: Sight, node: GeoNode, child: Kit, index: number, x: number, y: number, w: number, h: number, shut: number, busy: number): void {
  const { shape, turn } = s.part.kit.inside!.board!.bodies[index]!;
  const { ctx } = r;
  const level = (port: string): number => {
    const i = node.pins.findIndex((p) => p.port === port);
    const trit = i < 0 ? -1 : s.part.kit.pinTrits[index]![i]!;
    return trit >= 0 && s.part.levels ? s.part.levels[trit]! : LEVEL_UNKNOWN;
  };
  legs(r, s, node, index, shape === 'chip');
  switch (shape) {
    case 'chip':
      chip(r, s, node, child, x, y, w, h, shut, busy);
      return;
    case 'pad':
      pad(r, s, child, x, y, w, h);
      return;
    default:
  }
  ctx.save();
  ctx.translate(x + w / 2, y + h / 2);
  ctx.rotate((turn * Math.PI) / 2);
  const k = s.k;
  const [bw, bh] = turn % 2 === 0 ? [node.w, node.h] : [node.h, node.w];
  ctx.lineWidth = Math.min(1.6, Math.max(0.7, 0.8 * k));
  switch (shape) {
    case 'resistor':
      if (node.pins.some((p) => p.width > 1)) {
        box(ctx, -bw / 2, -bh / 2, bw, bh, 1.5, k, BODY, BODY_EDGE);
      } else {
        box(ctx, -bw / 2 + 7, -bh / 2, bw - 14, bh, 3, k, CERAMIC, METAL_DARK);
        for (const at of [-5, -1, 3]) {
          fill(ctx, MASK_DEEP, (at - 0.2) * k, (-bh / 2 + 0.6) * k, 1.4 * k, (bh - 1.2) * k);
        }
      }
      break;
    case 'capacitor':
      box(ctx, -bw / 2 + 3, -bh / 2, bw - 6, bh, 1, k, CERAMIC, METAL_DARK);
      fill(ctx, METAL_DARK, (-bw / 2 + 3) * k, (-bh / 2) * k, 2 * k, bh * k);
      fill(ctx, METAL_DARK, (bw / 2 - 5) * k, (-bh / 2) * k, 2 * k, bh * k);
      break;
    case 'electrolytic':
      can(ctx, Math.min(bw, bh) / 2 - 4, k);
      break;
    case 'crystal':
      box(ctx, -bw / 2 + 5, -bh / 2 + 1, bw - 10, bh - 2, (bh - 2) / 2, k, METAL_DARK, METAL);
      box(ctx, -bw / 2 + 9, -bh / 2 + 4, bw - 18, bh - 8, (bh - 8) / 2, k, METAL, METAL_DARK);
      break;
    case 'led':
      lamp(ctx, bh / 2 - 1, k, child.cell.partValue?.startsWith('green') ? LIT_GREEN : LEVELS[LEVEL_PLUS]!, brighter(signal(s, index), level('K')));
      break;
    case 'regulator':
      box(ctx, -bw / 2, -bh / 2, bw, 16, 1.5, k, METAL, METAL_DARK);
      ring(ctx, 0, (-bh / 2 + 8) * k, 3.4 * k, MASK);
      box(ctx, -bw / 2, -bh / 2 + 15, bw, bh - 21, 1.5, k, BODY, BODY_EDGE);
      break;
    case 'switch':
      switches(ctx, node, child, bw, bh, k, s, index);
      break;
    case 'connector':
      connector(ctx, child, bw, bh, k);
      break;
    default:
      box(ctx, -bw / 2, -bh / 2, bw, bh, 1.5, k, BODY, BODY_EDGE);
  }
  ctx.restore();
  ctx.globalAlpha = 1;
  const text = child.cell.partValue;
  const size = Math.min(12, 5.2 * k);
  if (text && size >= 8 && r.look.filters.labels) {
    const [cx, cy] = [x + w / 2, y + h / 2];
    switch (shape) {
      case 'regulator':
        r.texts.add(text.split(',')[0]!, cx, cy + 10 * k, size * 1.2, 1, SILK, 1, 'center');
        break;
      case 'electrolytic':
        r.texts.add(text.split(',')[0]!, cx, cy + size * 0.35, size, 1, SILK, 1, 'center');
        break;
      case 'crystal':
        r.texts.add(text, cx, cy + size * 0.35, size, 0, MASK_DEEP, 1, 'center', turn % 2 === 1);
        break;
      default:
    }
  }
}

/** Legs of a chip and wires of a small part: one for each trit, in the colour of its level. */
function legs(r: Renderer, s: Sight, node: GeoNode, index: number, chip: boolean): void {
  const { k } = s;
  const { kit, levels } = s.part;
  const length = (chip ? LEG : 5) * k;
  const taken = { W: false, E: false, N: false, S: false };
  node.pins.forEach((pin, i) => {
    taken[pin.side] = true;
    const first = kit.pinTrits[index]![i]!;
    const [dx, dy] = kit.pinOrder[index]![i]!;
    const pitch = PITCH * k;
    if (pin.width > 1 && pitch < 1.7) {
      leg(r, s.x + (node.x + pin.x) * k, s.y + (node.y + pin.y) * k, pin.side, length, pitch * pin.width, r.dim, 0.75);
      return;
    }
    const thick = pin.width > 1 ? pitch * 0.62 : Math.max(1.2, 1.5 * k);
    for (let t = 0; t < pin.width; t++) {
      const off = (t - (pin.width - 1) / 2) * pitch;
      const level = first >= 0 && levels ? levels[first + t]! : LEVEL_UNKNOWN;
      leg(r, s.x + (node.x + pin.x) * k + dx * off, s.y + (node.y + pin.y) * k + dy * off, pin.side, length, thick, r.levels[level]!, 1);
    }
  });
  if (chip && k > 0.5) {
    // Sides without signals carry the supply legs, which lead straight down to the inner layers.
    for (const side of ['W', 'E', 'N', 'S'] as const) {
      const long = side === 'W' || side === 'E' ? node.h : node.w;
      for (let at = 14; !taken[side] && at <= long - 14; at += 8) {
        const [px, py] = side === 'W' ? [0, at] : side === 'E' ? [node.w, at] : side === 'N' ? [at, 0] : [at, node.h];
        leg(r, s.x + (node.x + px) * k, s.y + (node.y + py) * k, side, length, Math.max(1.2, 1.8 * k), r.dim, 0.6);
      }
    }
  }
}

function leg(r: Renderer, x: number, y: number, side: Pin['side'], length: number, thick: number, slot: number, alpha: number): void {
  switch (side) {
    case 'W':
      r.rects.add(slot, alpha, x, y - thick / 2, length, thick);
      break;
    case 'E':
      r.rects.add(slot, alpha, x - length, y - thick / 2, length, thick);
      break;
    case 'N':
      r.rects.add(slot, alpha, x - thick / 2, y, thick, length);
      break;
    default:
      r.rects.add(slot, alpha, x - thick / 2, y - length, thick, length);
  }
}

function chip(r: Renderer, s: Sight, node: GeoNode, child: Kit, x: number, y: number, w: number, h: number, shut: number, busy: number): void {
  const { ctx } = r;
  const { k } = s;
  const wall = LEG * k;
  const [bx, by, bw, bh] = [x + wall, y + wall, w - 2 * wall, h - 2 * wall];
  if (shut <= 0) {
    return;
  }
  ctx.globalAlpha = shut;
  ctx.fillStyle = BODY;
  ctx.beginPath();
  ctx.roundRect(bx, by, bw, bh, 2 * k);
  ctx.fill();
  r.tint(busy, shut);
  ctx.strokeStyle = BODY_EDGE;
  ctx.lineWidth = Math.max(1, k);
  ctx.stroke();
  notch(ctx, bx, by, bw, k, node.pins.some((p) => p.side === 'N'));
  ctx.globalAlpha = 1;
  if (!r.look.filters.labels) {
    return;
  }
  const small = Math.min(12, 6.4 * k);
  if (small >= 8) {
    for (let i = 0; i < node.pins.length; i++) {
      const pin = node.pins[i]!;
      // Pins of one trit sit too close together for their names until the zoom is deep enough.
      if (pin.width * PITCH * k + 2.8 * k >= small * 0.95) {
        r.pinName(pin, x + pin.x * k, y + pin.y * k, small, shut, wall + 3 * k + child.pinRows[i]! * small * 1.2);
      }
    }
  }
  // Beside the names of the legs once these can be read; before that, over the whole body.
  const beside = Math.min(1, Math.max(0, small - 7));
  const { lines, size } = fitTitle(child.cell.title, bw - 7 - beside * (60 * k - 7), bh - 6, Math.min(20, Math.max(0.1 * h, 13 * k)));
  const ref = child.cell.kind === 'module' || child.cell.kind === 'macro' ? s.part.kit.cell.instances![node.instance]!.name.toUpperCase() : '';
  const name = faceName(shut);
  if (size < 7) {
    // Too small for the title; the short name still tells which chip it is.
    const short = Math.min(12, bh * 0.5, bw / 2.2);
    if (short >= 7) {
      r.texts.add(ref, x + w / 2, by + bh / 2 + short * 0.36, short, 1, SILK, name, 'center');
    }
    return;
  }
  // The short name above belongs to what is centred.
  const top = by + bh / 2 - (((lines.length - 1) * 1.15 - 1.75) * size) / 2;
  lines.forEach((line, i) => r.texts.add(line, x + w / 2, top + i * size * 1.15, size, 1, SILK, name, 'center'));
  r.texts.add(ref, x + w / 2, top - size * 1.35, size * 0.85, 0, SILK_DIM, name, 'center');
}

/** Marks the corner of pin 1. */
function notch(ctx: CanvasRenderingContext2D, x: number, y: number, w: number, k: number, square: boolean): void {
  ctx.fillStyle = MASK;
  ctx.beginPath();
  if (square) {
    ctx.arc(x + 7 * k, y + 7 * k, 2.4 * k, 0, Math.PI * 2);
  } else {
    ctx.arc(x + w / 2, y, 5 * k, 0, Math.PI);
  }
  ctx.fill();
}

function pad(r: Renderer, s: Sight, child: Kit, x: number, y: number, w: number, h: number): void {
  const { ctx } = r;
  const value = child.cell.value ?? 0;
  ring(ctx, x + w / 2, y + h / 2, w * 0.46, METAL);
  ring(ctx, x + w / 2, y + h / 2, w * 0.2, MASK_DEEP);
  const size = Math.min(13, 7.4 * s.k);
  if (size >= 6.5 && r.look.filters.labels && child.cell.ports[0]!.width === 1) {
    r.texts.add(value > 0 ? '+5 V' : value < 0 ? '\u22125 V' : '0 V', x + w + 5 * s.k, y + h / 2 + size * 0.36, size, 0, SILK_DIM, 1, 'left');
  }
}

/** The package seen from inside: wall, cavity, die, and the bond wires between them. */
export function openPackage(r: Renderer, s: Sight): void {
  const { ctx } = r;
  const die = s.part.kit.inside!.die!;
  const { k } = s;
  const wall = die.wall * k;
  ctx.globalAlpha = s.alpha;
  ctx.fillStyle = BODY;
  ctx.fillRect(s.x + wall, s.y + wall, s.w - 2 * wall, s.h - 2 * wall);
  ctx.strokeStyle = BODY_EDGE;
  ctx.lineWidth = Math.min(3, Math.max(1, k));
  ctx.strokeRect(s.x + wall, s.y + wall, s.w - 2 * wall, s.h - 2 * wall);
  ctx.fillStyle = ground(1);
  ctx.fillRect(s.x + die.x * k, s.y + die.y * k, die.w * k, die.h * k);
  ctx.strokeStyle = SILK_DIM;
  ctx.globalAlpha = s.alpha * 0.55;
  ctx.lineWidth = 1;
  ctx.strokeRect(s.x + die.x * k, s.y + die.y * k, die.w * k, die.h * k);
  ctx.globalAlpha = 1;
}

/** Bond wires are the only slanted lines on the board: one per trit, thinner than a hair. */
export function bondWires(r: Renderer, s: Sight): void {
  const { ctx } = r;
  const { levels } = s.part;
  const inside = s.part.kit.inside!;
  const die = inside.die!;
  const { k } = s;
  ctx.lineWidth = Math.min(2.4, Math.max(0.8, 1.2 * k));
  ctx.lineJoin = 'round';
  ctx.globalAlpha = s.alpha * 0.9;
  for (let at = 0; at <= LEVEL_UNKNOWN; at++) {
    let any = false;
    ctx.beginPath();
    for (const bond of die.bonds) {
      for (let t = 0; t < bond.count; t++) {
        if ((levels ? levels[bond.first + t]! : LEVEL_UNKNOWN) !== at) {
          continue;
        }
        const path = bondPath(inside, bond, t);
        for (let i = 0; i < path.length; i += 2) {
          ctx[i === 0 ? 'moveTo' : 'lineTo'](s.x + path[i]! * k, s.y + path[i + 1]! * k);
        }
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

/** The names of the legs within an open package, the same as on the closed chip. */
export function nameLegs(r: Renderer, s: Sight): void {
  if (!r.look.filters.labels) {
    return;
  }
  for (const { port, side, x, y, room, straight } of legNames(s.part.kit.inside!)) {
    const size = Math.min(12, room * s.k * 1.05);
    // A name that is much longer than the straight wires would lie on those that turn. It comes at a deeper zoom.
    if (size < TINY || pinText(port).length * size * 0.5 > straight * s.k * 1.4) {
      continue;
    }
    const [px, py] = [s.x + x * s.k, s.y + y * s.k];
    const turn = side === 'N' || side === 'S';
    // Turned text runs upward, so on the upper side it ends at the wall.
    const ends = side === 'E' || side === 'N';
    r.texts.add(pinText(port), turn ? px + size * 0.34 : ends ? px - 5 : px + 5, turn ? (ends ? py + 5 : py - 5) : py + size * 0.34, size, 0, SILK, s.alpha, ends ? 'right' : 'left', turn);
  }
}

function box(ctx: CanvasRenderingContext2D, x: number, y: number, w: number, h: number, radius: number, k: number, color: string, edge: string): void {
  ctx.fillStyle = color;
  ctx.strokeStyle = edge;
  ctx.beginPath();
  ctx.roundRect(x * k, y * k, w * k, h * k, radius * k);
  ctx.fill();
  ctx.stroke();
}

function fill(ctx: CanvasRenderingContext2D, color: string, x: number, y: number, w: number, h: number): void {
  ctx.fillStyle = color;
  ctx.fillRect(x, y, w, h);
}

function ring(ctx: CanvasRenderingContext2D, x: number, y: number, radius: number, color: string): void {
  ctx.fillStyle = color;
  ctx.beginPath();
  ctx.arc(x, y, radius, 0, Math.PI * 2);
  ctx.fill();
}

/** An electrolytic capacitor from above: a dark can with a printed stripe on its negative side. */
function can(ctx: CanvasRenderingContext2D, radius: number, k: number): void {
  ring(ctx, 0, 0, radius * k, METAL_DARK);
  ring(ctx, 0, 0, (radius - 1.4) * k, BODY);
  ctx.fillStyle = METAL;
  ctx.beginPath();
  ctx.arc(0, 0, (radius - 1.4) * k, -0.5, 0.5);
  ctx.closePath();
  ctx.fill();
  ctx.strokeStyle = BODY_EDGE;
  ctx.beginPath();
  ctx.arc(0, 0, radius * 0.62 * k, 0, Math.PI * 2);
  ctx.stroke();
}

/** Level of the signal that feeds a lamp through its resistor. */
function signal(s: Sight, index: number): number {
  const trit = s.part.kit.lampTrits[index]!;
  return trit >= 0 && s.part.levels ? s.part.levels[trit]! : LEVEL_UNKNOWN;
}

/** How strongly a lamp shines between two levels: 0, 1 or 2 steps of 5 V. */
function brighter(anode: number, cathode: number): number {
  return anode > LEVEL_PLUS || cathode > LEVEL_PLUS ? 0 : Math.max(0, anode - cathode) / 2;
}

function lamp(ctx: CanvasRenderingContext2D, radius: number, k: number, color: string, strength: number): void {
  if (strength > 0) {
    ctx.fillStyle = color;
    ctx.globalAlpha = 0.16;
    ring(ctx, 0, 0, radius * 2.1 * k, color);
    ctx.globalAlpha = 0.28;
    ring(ctx, 0, 0, radius * 1.5 * k, color);
    ctx.globalAlpha = 1;
  }
  ring(ctx, 0, 0, radius * k, METAL_DARK);
  ring(ctx, 0, 0, (radius - 1) * k, strength > 0 ? color : BODY);
  if (strength > 0) {
    ctx.globalAlpha = 0.7;
    ring(ctx, -radius * 0.3 * k, -radius * 0.3 * k, radius * 0.26 * k, SILK);
    ctx.globalAlpha = 1;
  }
}

function switches(ctx: CanvasRenderingContext2D, node: GeoNode, child: Kit, w: number, h: number, k: number, s: Sight, index: number): void {
  if (child.cell.partValue?.startsWith('push')) {
    box(ctx, -w / 2 + 3, -h / 2 + 3, w - 6, h - 6, 3, k, BODY, BODY_EDGE);
    ring(ctx, 0, 0, 8 * k, METAL);
    ring(ctx, 0, 0, 6 * k, METAL_DARK);
    return;
  }
  box(ctx, -w / 2, -h / 2 + 4, w, h - 8, 1.5, k, BODY, BODY_EDGE);
  const pin = node.pins.findIndex((p) => p.port === 'OUT');
  const count = pin < 0 ? 0 : node.pins[pin]!.width;
  const first = pin < 0 ? -1 : s.part.kit.pinTrits[index]![pin]!;
  const slot = (h - 14) / 3;
  for (let i = 0; i < count; i++) {
    const x = (i - (count - 1) / 2) * 12;
    fill(ctx, MASK_DEEP, (x - 3) * k, (-h / 2 + 7) * k, 6 * k, (h - 14) * k);
    const level = first >= 0 && s.part.levels ? s.part.levels[first + i]! : 1;
    // Up is +, the middle is 0, down is -.
    const at = level > LEVEL_PLUS ? 1 : LEVEL_PLUS - level;
    fill(ctx, SILK, (x - 2.4) * k, (-h / 2 + 7.4 + at * slot) * k, 4.8 * k, (slot - 0.8) * k);
  }
}

function connector(ctx: CanvasRenderingContext2D, child: Kit, w: number, h: number, k: number): void {
  const value = child.cell.partValue ?? '';
  const count = Number.parseInt(value, 10) || 2;
  if (value.includes('DIN')) {
    ring(ctx, 0, 0, (w / 2) * k, METAL_DARK);
    ring(ctx, 0, 0, (w / 2 - 2.5) * k, BODY);
    for (let i = 0; i < count; i++) {
      const angle = Math.PI * (0.12 + (0.76 * i) / (count - 1));
      ring(ctx, -Math.cos(angle) * w * 0.27 * k, -Math.sin(angle) * w * 0.27 * k + 2 * k, 2.6 * k, METAL);
    }
    fill(ctx, METAL_DARK, -3 * k, (h / 2 - 9) * k, 6 * k, 5 * k);
    return;
  }
  const rows = value.includes('header') && count > 6 ? 2 : 1;
  const columns = count / rows;
  box(ctx, -w / 2, -h / 2 + 2, w, h - 4, 1.5, k, value.includes('socket') ? METAL_DARK : BODY, value.includes('socket') ? METAL : BODY_EDGE);
  if (value.includes('socket')) {
    box(ctx, -w / 2 + 4, -h / 2 + 7, w - 8, h - 14, 1, k, BODY, BODY_EDGE);
  }
  const step = (w - 10) / columns;
  for (let row = 0; row < rows; row++) {
    for (let i = 0; i < columns; i++) {
      fill(ctx, METAL, ((i - (columns - 1) / 2) * step - 1.3) * k, ((row - (rows - 1) / 2) * 8 - 1.3) * k, 2.6 * k, 2.6 * k);
    }
  }
}
