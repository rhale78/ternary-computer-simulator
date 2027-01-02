import { LEVEL_CONFLICT, LEVEL_FLOATING, LEVEL_MINUS, LEVEL_PLUS, LEVEL_ZERO } from '../../net/protocol';
import { RectBatch, TextBatch } from '../../explorer/draw/batch';
import { DotBatch } from '../../explorer/draw/dots';
import { CODE_FONT, GOLD, INK, LEVELS, LEVEL_UNKNOWN, MASK, MASK_DEEP, MASK_RAISED, SILK, SILK_DIM, UI_FONT, WEIGHT } from '../../explorer/draw/palette';
import { wirePixels } from '../../explorer/draw/renderer';
import { leadLength, lookOf, traceBody, traceDetail } from '../../explorer/draw/symbols';
import type { Camera } from '../../explorer/scene/camera';
import { endKey, JOINT, newPart, type Circuit, type End, type Part, type Wire } from '../model/circuit';
import { boxOf, STEP, type Box, type Spot } from '../model/geometry';
import { contactName, freshContact, isContact } from '../model/contacts';
import { INPUTS, isInstrument, shortName, type Pin, type Shape } from '../model/library';
import { PHASES } from '../sim/simulator';
import { signOf } from '../sim/words';
import { TRACE, type Bench } from '../work/bench';

/** What the hand is doing, as far as it can be seen. */
export interface Marks {
  /** Part, wire or pin under the pointer. */
  overPart: number | null;
  overWire: number | null;
  overPin: End | null;
  /** The pin that the keyboard points at. */
  cursor: End | null;
  frame: Box | null;
  /** A wire that is being drawn. */
  pending: { points: number[]; good: boolean } | null;
  /** While a wire is being drawn all free pins light up. */
  wiring: boolean;
  /** Place where a wire would be joined. */
  joint: Spot | null;
  ghost: { type: string; x: number; y: number } | null;
}

export const NO_MARKS: Marks = { overPart: null, overWire: null, overPin: null, cursor: null, frame: null, pending: null, wiring: false, joint: null, ghost: null };

const FONTS: [string, string, string] = [UI_FONT, UI_FONT, CODE_FONT];
const BUTTON_RADIUS = 13;

/** Paints the bench: the board, the wires with their levels, the parts, and what the hand is doing. */
export class Painter {
  /** The picture will change by itself: charge is moving or a mark is fading. */
  alive = false;

  private readonly ctx: CanvasRenderingContext2D;
  private readonly rects = new RectBatch();
  private readonly texts = new TextBatch();
  private readonly dots = new DotBatch();
  private readonly levels = LEVELS.map((color) => this.rects.slot(color));
  private readonly gold = this.rects.slot(GOLD);
  private readonly silk = this.rects.slot(SILK);
  private readonly dim = this.rects.slot(SILK_DIM);
  private readonly line = this.rects.slot('#2c6a5d');
  private readonly ink = this.rects.slot(MASK_DEEP);

  private ox = 0;
  private oy = 0;
  private k = 1;
  private now = 0;

  constructor(
    private readonly canvas: HTMLCanvasElement,
    private readonly bench: Bench,
    private readonly reduced: boolean,
  ) {
    this.ctx = canvas.getContext('2d', { alpha: false })!;
  }

  draw(camera: Camera, marks: Marks, now: number): void {
    const { ctx, bench } = this;
    const { width, height } = camera;
    const dpr = this.canvas.width / width;
    this.k = camera.view.scale;
    this.ox = width / 2 - camera.view.x * this.k;
    this.oy = height / 2 - camera.view.y * this.k;
    this.now = now;
    this.alive = false;
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.fillStyle = MASK;
    ctx.fillRect(0, 0, width, height);
    this.rects.begin(0, 0, width, height, camera.moving ? 0 : dpr);
    this.dots.begin(width, height);
    this.grid(width, height);
    this.rects.flush(ctx);

    const circuit = bench.shown;
    const { selection } = bench;
    const visible = (box: Box): boolean => this.x(box.x + box.w) > -160 && this.y(box.y + box.h) > -40 && this.x(box.x) < width + 160 && this.y(box.y) < height + 40;
    for (const wire of circuit.wires) {
      const chosen = selection.wires.has(wire.id);
      if (chosen || marks.overWire === wire.id) {
        this.way(wire.points, this.gold, chosen ? 0.75 : 0.4, wirePixels(1, this.k) + (chosen ? 7 : 5));
      }
    }
    for (const wire of circuit.wires) {
      this.wire(circuit, wire);
    }
    if (marks.pending) {
      this.way(marks.pending.points, marks.pending.good ? this.gold : this.dim, 1, Math.max(2, wirePixels(1, this.k) * 1.2));
    }
    const parts = circuit.parts.filter((part) => part.type === JOINT || visible(boxOf(bench.library, part)));
    parts.filter((part) => part.type === JOINT).forEach((part) => this.joint(part, selection.parts.has(part.id)));
    this.rects.flush(ctx);
    this.dots.flush(ctx);

    const used = new Set(circuit.wires.flatMap((wire) => [endKey(wire.from), endKey(wire.to)]));
    for (const part of parts) {
      if (part.type !== JOINT) {
        this.part(part, 1, (pin) => used.has(endKey({ part: part.id, pin: pin.name })));
        const chosen = selection.parts.has(part.id);
        if (chosen || marks.overPart === part.id) {
          const box = boxOf(bench.library, part);
          this.frame(this.x(box.x) - 4, this.y(box.y) - 4, box.w * this.k + 8, box.h * this.k + 8, chosen ? 1 : 0.6, chosen ? 2 : 1.2, this.gold);
        }
      }
    }
    if (marks.ghost) {
      this.part(newPart(-1, marks.ghost.type, marks.ghost.x, marks.ghost.y, isContact(marks.ghost.type) ? { value: freshContact(circuit, marks.ghost.type) } : {}), 0.65, () => false);
    }
    this.flush();
    this.handles(circuit);
    this.pins(parts, marks);
    this.rects.flush(ctx);
    if (marks.frame) {
      const { x, y, w, h } = marks.frame;
      ctx.fillStyle = GOLD;
      ctx.globalAlpha = 0.12;
      ctx.fillRect(this.x(x), this.y(y), w * this.k, h * this.k);
      ctx.globalAlpha = 1;
      ctx.strokeStyle = GOLD;
      ctx.lineWidth = 1;
      ctx.strokeRect(this.x(x), this.y(y), w * this.k, h * this.k);
    }
  }

  private x(v: number): number {
    return this.ox + v * this.k;
  }

  private y(v: number): number {
    return this.oy + v * this.k;
  }

  private flush(): void {
    this.rects.flush(this.ctx);
    this.texts.flush(this.ctx, FONTS);
  }

  private grid(width: number, height: number): void {
    const pitch = 20 * this.k;
    if (pitch < 9) {
      return;
    }
    const alpha = Math.min(1, (pitch - 9) / 8);
    for (let x = ((this.ox % pitch) + pitch) % pitch; x < width; x += pitch) {
      for (let y = ((this.oy % pitch) + pitch) % pitch; y < height; y += pitch) {
        this.rects.add(this.line, alpha, x - 0.75, y - 0.75, 1.5, 1.5);
      }
    }
  }

  // -- Wires ----------------------------------------------------------------------------------------------------------

  /** Points along the current may differ for a moment while something is moved; ends that are known help out. */
  private levelOf(wire: Wire): number {
    const live = this.bench.live.get(wire.id);
    return live ? live.level : this.levelAt(wire.from);
  }

  private levelAt(end: End): number {
    const { sim } = this.bench;
    const net = sim.netlist.at(end);
    return net < 0 ? LEVEL_UNKNOWN : sim.levels[net]!;
  }

  private wire(circuit: Circuit, wire: Wire): void {
    const level = this.levelOf(wire);
    const thickness = Math.max(level === LEVEL_ZERO || level >= LEVEL_FLOATING ? 1.2 : 1.8, wirePixels(1, this.k) * WEIGHT[level]! * 1.15);
    const p = wire.points;
    if (level === LEVEL_CONFLICT) {
      this.zigzag(p, thickness);
      return;
    }
    if (level === LEVEL_FLOATING) {
      for (let i = 2; i < p.length; i += 2) {
        this.rects.dashes(this.levels[level]!, 1, this.x(p[i - 2]!), this.y(p[i - 1]!), this.x(p[i]!), this.y(p[i + 1]!), thickness * 1.2, 6, 5);
      }
      return;
    }
    this.way(p, this.levels[level]!, 1, thickness);
    this.electrons(circuit, wire);
  }

  /** Dots run from the driver while a wire falls and back to it while it rises, as electrons do. */
  private electrons(circuit: Circuit, wire: Wire): void {
    const live = this.bench.live.get(wire.id);
    const { pace } = this.bench;
    const life = 500 + 800 * pace;
    const age = live ? this.now - live.changed : Infinity;
    if (!live || age > life) {
      return;
    }
    this.alive = true;
    const direction = -live.rose * (this.fromDriver(circuit).get(wire.id) ?? 1);
    const strength = (1 - age / life) * (0.45 + 0.55 * pace);
    const travel = this.reduced ? 0 : this.now * (0.05 + 0.05 * pace);
    this.dots.run(wire.points, wire.points.length, this.ox, this.oy, this.k, direction, travel, strength, Math.min(3.2, Math.max(1.4, 1.7 * Math.sqrt(this.k))), this.reduced);
  }

  private direction: { circuit: Circuit; ways: Map<number, number> } | null = null;

  /** For each wire 1 when its points lead away from the output that drives it, otherwise -1. */
  private fromDriver(circuit: Circuit): ReadonlyMap<number, number> {
    if (this.direction?.circuit === circuit) {
      return this.direction.ways;
    }
    const ways = new Map<number, number>();
    const at = new Map<string, Wire[]>();
    const queue: End[] = [];
    for (const wire of circuit.wires) {
      for (const end of [wire.from, wire.to]) {
        const list = at.get(endKey(end));
        if (list) {
          list.push(wire);
          continue;
        }
        at.set(endKey(end), [wire]);
        const part = circuit.parts.find((other) => other.id === end.part)!;
        if (this.bench.library.pin(part, end.pin)?.direction === 'out') {
          queue.push(end);
        }
      }
    }
    while (queue.length > 0) {
      const here = queue.shift()!;
      for (const wire of at.get(endKey(here)) ?? []) {
        if (!ways.has(wire.id)) {
          const forward = endKey(wire.from) === endKey(here);
          ways.set(wire.id, forward ? 1 : -1);
          queue.push(forward ? wire.to : wire.from);
        }
      }
    }
    this.direction = { circuit, ways };
    return ways;
  }

  private way(p: readonly number[], slot: number, alpha: number, thickness: number): void {
    for (let i = 2; i < p.length; i += 2) {
      this.rects.line(slot, alpha, this.x(p[i - 2]!), this.y(p[i - 1]!), this.x(p[i]!), this.y(p[i + 1]!), thickness);
    }
  }

  private zigzag(p: readonly number[], thickness: number): void {
    const { ctx } = this;
    this.rects.flush(ctx);
    ctx.strokeStyle = LEVELS[LEVEL_CONFLICT]!;
    ctx.lineWidth = thickness;
    ctx.beginPath();
    for (let i = 2; i < p.length; i += 2) {
      const [x1, y1, x2, y2] = [this.x(p[i - 2]!), this.y(p[i - 1]!), this.x(p[i]!), this.y(p[i + 1]!)];
      const steps = Math.min(400, Math.max(2, Math.round(Math.hypot(x2 - x1, y2 - y1) / 5)));
      ctx.moveTo(x1, y1);
      for (let step = 1; step < steps; step++) {
        const side = step % 2 === 0 ? 3 : -3;
        const t = step / steps;
        ctx.lineTo(x1 + (x2 - x1) * t + (x1 === x2 ? side : 0), y1 + (y2 - y1) * t + (y1 === y2 ? side : 0));
      }
      ctx.lineTo(x2, y2);
    }
    ctx.stroke();
  }

  private joint(part: Part, chosen: boolean): void {
    const wire = this.bench.shown.wires.find((other) => other.from.part === part.id || other.to.part === part.id);
    const level = wire ? this.levelOf(wire) : LEVEL_UNKNOWN;
    const size = Math.min(12, Math.max(4.5, 6.5 * this.k));
    if (chosen) {
      this.rects.add(this.gold, 0.75, this.x(part.x) - size / 2 - 3, this.y(part.y) - size / 2 - 3, size + 6, size + 6);
    }
    this.rects.add(this.levels[level]!, 1, this.x(part.x) - size / 2, this.y(part.y) - size / 2, size, size);
  }

  // -- Parts ----------------------------------------------------------------------------------------------------------

  private part(part: Part, alpha: number, wired: (pin: Pin) => boolean): void {
    const shape = this.bench.library.shape(part);
    if (isInstrument(part.type)) {
      this.instrument(part, shape, alpha, wired);
      return;
    }
    const cell = this.bench.library.cell(part.type)!;
    if (cell.kind === 'flop') {
      this.flop(part, shape, alpha, wired);
      return;
    }
    const { ctx, k } = this;
    const look = lookOf(cell.kind === 'tristate' ? 'tbuf' : cell.symbol!);
    const upright = this.bench.library.upright(part);
    const [w, h] = [upright.w, upright.h];
    ctx.save();
    ctx.translate(this.x(part.x), this.y(part.y));
    ctx.scale(k, k);
    let [bw, bh] = part.turn % 2 === 0 ? [w, h] : [h, w];
    for (let i = 0; i < part.turn; i++) {
      // The last quarter turn comes first, because every transformation applies to what is drawn after it.
      ctx.transform(0, 1, -1, 0, bw, 0);
      [bw, bh] = [bh, bw];
    }
    if (part.mirror) {
      ctx.transform(-1, 0, 0, 1, w, 0);
    }
    ctx.globalAlpha = alpha;
    ctx.fillStyle = MASK_RAISED;
    ctx.strokeStyle = SILK;
    ctx.lineWidth = Math.min(2.2, Math.max(0.9, 1.4 * k)) / k;
    ctx.beginPath();
    traceBody(ctx, look, 0, 0, w, h, 1);
    ctx.fill();
    traceDetail(ctx, look, cell.kind === 'gate' && cell.ports.some((port) => !port.binary), 0, 0, w, h, 1);
    ctx.stroke();
    ctx.restore();
    shape.pins.forEach((pin, i) => {
      const plain = upright.pins[i]!;
      this.lead(part, pin, leadLength(look, plain.side, plain.x, plain.y, w, h), alpha, wired(pin));
    });
    if (cell.symbol === 'mux3' || cell.symbol === 'mux2') {
      this.pinMarks(part, shape, cell.symbol === 'mux3' ? { N: '-', Z: '0', P: '+' } : { A: '-', B: '+' }, alpha);
    }
    if (part.type === 'LEAD') {
      this.pinMarks(part, shape, { HI: '1', LO: '2' }, alpha);
    }
    this.caption(part, shape, part.name !== '' ? part.name : shortName(part.type), alpha, part.name !== '');
  }

  /** Beside the inputs of a selector: the level of S that chooses them. */
  private pinMarks(part: Part, shape: Shape, marks: Record<string, string>, alpha: number): void {
    const size = Math.min(15, 8.5 * this.k);
    if (size < 7) {
      return;
    }
    for (const pin of shape.pins) {
      const mark = marks[pin.name];
      if (mark) {
        const inward = STEP[pin.side];
        this.texts.add(mark, this.x(part.x + pin.x - inward.x * 15), this.y(part.y + pin.y - inward.y * 15) + size * 0.36, size, 2, SILK_DIM, alpha, 'center');
      }
    }
  }

  private lead(part: Part, pin: Pin, length: number, alpha: number, wired: boolean): void {
    const level = part.id < 0 ? LEVEL_UNKNOWN : this.levelAt({ part: part.id, pin: pin.name });
    const inward = STEP[pin.side];
    const [x, y] = [part.x + pin.x, part.y + pin.y];
    const shown = !wired && pin.direction === 'in' ? LEVEL_UNKNOWN : level;
    const thickness = Math.max(1.2, wirePixels(1, this.k) * WEIGHT[shown]! * 1.15);
    this.rects.line(this.levels[shown]!, alpha, this.x(x), this.y(y), this.x(x - inward.x * length), this.y(y - inward.y * length), thickness);
    if (!wired) {
      // An open end: here a wire can begin.
      const size = Math.max(4, 5 * this.k);
      this.rects.add(this.dim, alpha, this.x(x) - size / 2, this.y(y) - size / 2, size, size);
      this.rects.add(this.ink, alpha, this.x(x) - size / 2 + 1.2, this.y(y) - size / 2 + 1.2, size - 2.4, size - 2.4);
    }
  }

  private caption(part: Part, shape: Shape, text: string, alpha: number, strong: boolean): void {
    const size = Math.min(13, 8 * this.k);
    if (size < 7) {
      return;
    }
    const south = shape.pins.some((pin) => pin.side === 'S');
    const x = this.x(part.x + shape.w / 2) + (south ? 8 : 0);
    this.texts.add(text, x, this.y(part.y + shape.h) + 5 + size, size, strong ? 1 : 0, strong ? SILK : SILK_DIM, alpha, south ? 'left' : 'center');
  }

  private body(x: number, y: number, w: number, h: number, alpha: number, fill = MASK_RAISED): void {
    const { ctx } = this;
    ctx.globalAlpha = alpha;
    ctx.fillStyle = fill;
    ctx.fillRect(this.x(x), this.y(y), w * this.k, h * this.k);
    ctx.globalAlpha = 1;
    this.frame(this.x(x), this.y(y), w * this.k, h * this.k, alpha, Math.min(2.2, Math.max(0.9, 1.4 * this.k)), this.silk);
  }

  private frame(x: number, y: number, w: number, h: number, alpha: number, edge: number, slot: number): void {
    this.rects.line(slot, alpha, x, y, x + w, y, edge);
    this.rects.line(slot, alpha, x, y + h, x + w, y + h, edge);
    this.rects.line(slot, alpha, x, y, x, y + h, edge);
    this.rects.line(slot, alpha, x + w, y, x + w, y + h, edge);
  }

  private flop(part: Part, shape: Shape, alpha: number, wired: (pin: Pin) => boolean): void {
    this.body(part.x, part.y, shape.w, shape.h, alpha);
    const size = Math.min(14, 9 * this.k);
    for (const pin of shape.pins) {
      this.lead(part, pin, 0, alpha, wired(pin));
      const inward = STEP[pin.side];
      const [px, py] = [this.x(part.x + pin.x), this.y(part.y + pin.y)];
      if (pin.name === 'CLK') {
        const r = 6 * this.k;
        const { ctx } = this;
        ctx.globalAlpha = alpha;
        ctx.strokeStyle = SILK;
        ctx.lineWidth = Math.min(2, Math.max(0.9, 1.3 * this.k));
        ctx.beginPath();
        ctx.moveTo(px + inward.y * r, py + inward.x * r);
        ctx.lineTo(px - inward.x * r * 1.5, py - inward.y * r * 1.5);
        ctx.lineTo(px - inward.y * r, py - inward.x * r);
        ctx.stroke();
        ctx.globalAlpha = 1;
      } else if (size >= 7) {
        const flat = inward.x !== 0;
        this.texts.add(pin.label, px - inward.x * 5 * this.k, flat ? py + size * 0.36 : py - inward.y * 9 * this.k + size * 0.36, size, 0, SILK_DIM, alpha, flat ? (inward.x < 0 ? 'left' : 'right') : 'center');
      }
    }
    const memory = part.id < 0 ? null : this.bench.sim.memory(part.id);
    this.sign(memory?.slave ?? LEVEL_ZERO, part.x + shape.w / 2, part.y + shape.h / 2, 24, alpha);
    this.caption(part, shape, part.name !== '' ? part.name : shortName('DFF'), alpha, part.name !== '');
  }

  /** A large trit in its colour. */
  private sign(level: number, x: number, y: number, size: number, alpha: number, color = LEVELS[level]!): void {
    const px = size * this.k;
    if (px >= 6) {
      this.texts.add(level === LEVEL_MINUS ? '\u2212' : signOf(level), this.x(x), this.y(y) + px * 0.33, px, 2, color, alpha, 'center');
    }
  }

  private instrument(part: Part, shape: Shape, alpha: number, wired: (pin: Pin) => boolean): void {
    const { sim } = this.bench;
    const flipX = part.mirror;
    /** From the left edge of the body, whichever way the part looks. */
    const body = shape.pins.some((pin) => pin.side === 'W') ? part.x + 10 : part.x;
    const lead = part.type === 'lamp' ? 6 : 10;
    shape.pins.forEach((pin) => this.lead(part, pin, lead, alpha, wired(pin)));
    const value = part.id < 0 ? (part.value ?? (part.type === 'toggle' || part.type === 'button' ? -1 : 0)) : sim.input(part.id);
    const outer = (text: string): void => this.outerName(part, shape, text, alpha);
    switch (part.type) {
      case 'switch':
      case 'toggle': {
        const levels = part.type === 'switch' ? [LEVEL_MINUS, LEVEL_ZERO, LEVEL_PLUS] : [LEVEL_MINUS, LEVEL_PLUS];
        this.body(body, part.y + 4, shape.w - 10, 32, alpha, MASK_DEEP);
        levels.forEach((level, i) => {
          const x = body + 5 + i * 20;
          const on = level === value + 1;
          if (on) {
            this.ctx.globalAlpha = alpha;
            this.ctx.fillStyle = LEVELS[level]!;
            this.ctx.fillRect(this.x(x), this.y(part.y + 9), 20 * this.k, 22 * this.k);
            this.ctx.globalAlpha = 1;
          }
          this.sign(level, x + 10, part.y + 20, 18, alpha, on ? INK : SILK_DIM);
        });
        outer(part.name);
        break;
      }
      case 'button': {
        this.body(body, part.y, shape.w - 10, shape.h, alpha, MASK_DEEP);
        const down = value > 0;
        this.disc(body + 20, part.y + 20, BUTTON_RADIUS - (down ? 1.5 : 0), alpha, down ? LEVELS[LEVEL_PLUS]! : MASK_RAISED, SILK);
        this.sign(down ? LEVEL_PLUS : LEVEL_MINUS, body + 20, part.y + 20, 16, alpha, down ? INK : SILK_DIM);
        outer(part.name);
        break;
      }
      case 'level': {
        const level = (part.value ?? 0) + 1;
        this.body(body, part.y, shape.w - 10, shape.h, alpha, MASK_DEEP);
        this.sign(level, body + 15, part.y + 10, 17, alpha);
        outer(part.name);
        break;
      }
      case 'clock': {
        this.body(body, part.y, shape.w - 10, shape.h, alpha, MASK_DEEP);
        this.wave(body + 7, part.y + 20, part.id < 0 ? 0 : sim.phase(part.id), alpha);
        outer(part.name);
        break;
      }
      case 'number': {
        this.body(body, part.y, shape.w - 10, shape.h, alpha, MASK_DEEP);
        const middle = body + (flipX ? 40 : 30);
        const size = Math.min(26, 20 * this.k);
        this.texts.add(String(value).replace('-', '\u2212'), this.x(middle), this.y(part.y + 40) + size * 0.35, size, 2, SILK, alpha, 'center');
        for (const [sign, y] of [['+', 13], ['\u2212', 67]] as const) {
          const can = sign === '+' ? value < 13 : value > -13;
          this.frame(this.x(middle - 14), this.y(part.y + y - 8), 28 * this.k, 16 * this.k, alpha * (can ? 0.7 : 0.25), 1, this.dim);
          this.texts.add(sign, this.x(middle), this.y(part.y + y) + 14 * this.k * 0.33, 14 * this.k, 2, SILK, alpha * (can ? 1 : 0.35), 'center');
        }
        this.weights(part, shape, alpha);
        outer(part.name);
        break;
      }
      case 'lamp': {
        const level = part.id < 0 ? LEVEL_ZERO : this.levelAt({ part: part.id, pin: 'A' });
        const open = part.id < 0 || (level === LEVEL_FLOATING && !wired(shape.pins[0]!));
        const lit = !open && (level === LEVEL_PLUS || level === LEVEL_MINUS);
        this.disc(part.x + 20, part.y + 20, 14, alpha, lit ? LEVELS[level]! : MASK_DEEP, open || level === LEVEL_ZERO ? SILK : LEVELS[level]!);
        if (!open) {
          this.sign(level, part.x + 20, part.y + 20, 20, alpha, lit ? INK : LEVELS[level]!);
        }
        outer(part.name);
        break;
      }
      case 'trits': {
        this.body(body, part.y, shape.w - 10, shape.h, alpha, MASK_DEEP);
        const count = shape.pins.length;
        const start = body + (flipX ? 5 : shape.w - 15 - count * 20);
        this.weights(part, shape, alpha);
        shape.pins.forEach((pin, i) => {
          const level = part.id < 0 ? LEVEL_ZERO : this.levelAt({ part: part.id, pin: pin.name });
          this.sign(level, start + (count - 1 - i) * 20 + 10, part.y + shape.h / 2, 24, alpha);
        });
        outer(part.name);
        break;
      }
      case 'decimal': {
        this.body(body, part.y, shape.w - 10, shape.h, alpha, MASK_DEEP);
        const number = part.id < 0 ? 0 : this.decimal(part, shape);
        const size = Math.min(40, 24 * this.k);
        this.texts.add(number === null ? '?' : String(number).replace('-', '\u2212'), this.x(body + (flipX ? shape.w - 34 : shape.w - 20)), this.y(part.y + shape.h / 2) + size * 0.35, size, 2, number === null ? LEVELS[LEVEL_CONFLICT]! : SILK, alpha, 'right');
        this.weights(part, shape, alpha);
        outer(part.name);
        break;
      }
      case 'probe':
        this.body(body, part.y, shape.w - 10, shape.h, alpha, MASK_DEEP);
        this.chart(part, body, alpha);
        outer(part.name);
        break;
      case 'frompin':
      case 'topin': {
        this.body(body, part.y + 4, shape.w - 10, 32, alpha, MASK_DEEP);
        const from = part.type === 'frompin';
        const level = part.id < 0 ? LEVEL_ZERO : from ? value + 1 : this.levelAt({ part: part.id, pin: 'A' });
        const size = Math.min(22, 14 * this.k);
        // The square is the contact on the header, on the side away from the wire.
        const left = from !== flipX;
        this.frame(this.x(body + (left ? 5 : 55)), this.y(part.y + 15), 10 * this.k, 10 * this.k, alpha, 1.5, this.dim);
        this.texts.add(contactName(part.value ?? 0), this.x(body + 35), this.y(part.y + 20) + size * 0.35, size, 2, SILK, alpha, 'center');
        if (level <= LEVEL_PLUS) {
          this.sign(level, body + (left ? 60 : 10), part.y + 20, 18, alpha);
        }
        outer(part.name);
        break;
      }
      case 'text':
        this.texts.add(part.name, this.x(part.x + 5), this.y(part.y + 14), 12 * this.k, 0, SILK, alpha, 'left');
        break;
    }
  }

  /** Open inputs count as 0 here, so a display with free upper pins still shows a number. */
  private decimal(part: Part, shape: Shape): number | null {
    let value = 0;
    for (const pin of shape.pins) {
      const level = this.levelAt({ part: part.id, pin: pin.name });
      if (level === LEVEL_CONFLICT) {
        return null;
      }
      value += level > LEVEL_PLUS ? 0 : (level - 1) * 3 ** Number(pin.name.slice(1));
    }
    return value;
  }

  private weights(part: Part, shape: Shape, alpha: number): void {
    const size = Math.min(12, 7.5 * this.k);
    if (size < 7) {
      return;
    }
    for (const pin of shape.pins) {
      const west = pin.side === 'W';
      this.texts.add(pin.label, this.x(part.x + pin.x + (west ? 14 : -14)), this.y(part.y + pin.y) + size * 0.35, size, 2, SILK_DIM, alpha, west ? 'left' : 'right');
    }
  }

  /** The name stands on the side without pins, where it is read first or last. */
  private outerName(part: Part, shape: Shape, name: string, alpha: number): void {
    const size = Math.min(20, 13 * this.k);
    if (name === '' || size < 7) {
      return;
    }
    const left = nameIsLeft(part);
    this.texts.add(name, this.x(left ? part.x - 8 : part.x + shape.w + 8), this.y(part.y + shape.h / 2) + size * 0.35, size, 1, SILK, alpha, left ? 'right' : 'left');
  }

  private disc(x: number, y: number, r: number, alpha: number, fill: string, edge: string): void {
    const { ctx } = this;
    ctx.globalAlpha = alpha;
    ctx.beginPath();
    ctx.arc(this.x(x), this.y(y), r * this.k, 0, Math.PI * 2);
    ctx.fillStyle = fill;
    ctx.fill();
    ctx.strokeStyle = edge;
    ctx.lineWidth = Math.min(2.4, Math.max(1, 1.6 * this.k));
    ctx.stroke();
    ctx.globalAlpha = 1;
  }

  /** One clock cycle with its four steps; the present one stands out. */
  private wave(x: number, y: number, phase: number, alpha: number): void {
    const step = 14;
    const height = (i: number): number => y - (PHASES[i]! - 1) * 10;
    for (let i = 0; i < 4; i++) {
      const slot = this.levels[PHASES[i]!]!;
      const now = i === phase;
      this.rects.line(slot, alpha * (now ? 1 : 0.4), this.x(x + i * step), this.y(height(i)), this.x(x + (i + 1) * step), this.y(height(i)), now ? Math.max(2.5, 3 * this.k) : Math.max(1, 1.2 * this.k));
      if (i > 0) {
        this.rects.line(this.dim, alpha * 0.4, this.x(x + i * step), this.y(height(i - 1)), this.x(x + i * step), this.y(height(i)), Math.max(1, 1.2 * this.k));
      }
    }
  }

  private chart(part: Part, x: number, alpha: number): void {
    const trace = part.id < 0 ? [LEVEL_ZERO] : (this.bench.traces.get(part.id) ?? []);
    const step = 164 / TRACE;
    const height = (level: number): number => part.y + 20 - ((level > LEVEL_PLUS ? LEVEL_ZERO : level) - 1) * 13;
    for (const level of [LEVEL_MINUS, LEVEL_ZERO, LEVEL_PLUS]) {
      this.rects.line(this.line, alpha, this.x(x + 3), this.y(height(level)), this.x(x + 167), this.y(height(level)), 1);
    }
    const start = x + 3 + (TRACE - trace.length) * step;
    trace.forEach((level, i) => {
      const [x1, x2] = [this.x(start + i * step), this.x(start + (i + 1) * step)];
      const thick = Math.max(1.5, 2 * this.k) * WEIGHT[level]!;
      if (level === LEVEL_FLOATING) {
        if (i % 3 !== 2) {
          this.rects.line(this.levels[level]!, alpha, x1, this.y(height(level)), x2, this.y(height(level)), thick);
        }
      } else {
        this.rects.line(this.levels[level]!, alpha, x1, this.y(height(level)), x2, this.y(height(level)), thick);
      }
      const last = trace[i - 1];
      if (last !== undefined && height(last) !== height(level)) {
        this.rects.line(this.dim, alpha * 0.7, x1, this.y(height(last)), x1, this.y(height(level)), 1);
      }
    });
  }

  // -- Marks ----------------------------------------------------------------------------------------------------------

  /** Grips on the pieces of a single selected wire. */
  private handles(circuit: Circuit): void {
    for (const { x, y, flat } of handlesOf(circuit, this.bench.selection.wires)) {
      const [w, h] = flat ? [14, 6] : [6, 14];
      this.rects.add(this.gold, 1, this.x(x) - w / 2, this.y(y) - h / 2, w, h);
    }
  }

  private pins(parts: readonly Part[], marks: Marks): void {
    const { ctx } = this;
    const ring = (x: number, y: number, r: number, width: number, alpha: number): void => {
      ctx.globalAlpha = alpha;
      ctx.strokeStyle = GOLD;
      ctx.lineWidth = width;
      ctx.beginPath();
      ctx.arc(this.x(x), this.y(y), r, 0, Math.PI * 2);
      ctx.stroke();
      ctx.globalAlpha = 1;
    };
    const { library } = this.bench;
    if (marks.wiring) {
      for (const part of parts) {
        if (part.type !== JOINT) {
          library.shape(part).pins.forEach((pin) => ring(part.x + pin.x, part.y + pin.y, 4.5, 1.2, 0.7));
        }
      }
    }
    for (const end of [marks.overPin, marks.cursor]) {
      const part = end && parts.find((other) => other.id === end.part);
      const pin = part && library.pin(part, end.pin);
      if (part && pin) {
        ring(part.x + pin.x, part.y + pin.y, 7, 2.4, 1);
        const text = pinWords(part, pin);
        this.label(text, this.x(part.x + pin.x) + STEP[pin.side].x * 12, this.y(part.y + pin.y) + STEP[pin.side].y * 16 - (STEP[pin.side].y === 0 ? 14 : 0), STEP[pin.side].x < 0 ? 'right' : 'left');
      }
    }
    if (marks.joint) {
      ring(marks.joint.x, marks.joint.y, 6, 2.4, 1);
    }
  }

  private label(text: string, x: number, y: number, align: 'left' | 'right'): void {
    const { ctx } = this;
    ctx.font = `550 12px ${UI_FONT}`;
    const w = ctx.measureText(text).width + 10;
    const left = align === 'left' ? x : x - w;
    ctx.fillStyle = GOLD;
    ctx.fillRect(left, y - 9, w, 18);
    ctx.fillStyle = INK;
    ctx.textAlign = 'left';
    ctx.fillText(text, left + 5, y + 4.5);
  }
}

/** Inputs have their name on the left, outputs on the right, away from their wires. */
export const nameIsLeft = (part: Part): boolean => (INPUTS.has(part.type) || part.type === 'level' || part.type === 'clock' || part.type === 'frompin') !== part.mirror;

/** What a pin is called when somebody points at it. */
export function pinWords(part: Part, pin: Pin): string {
  if (isInstrument(part.type)) {
    return /^T\d/.test(pin.name) ? `trit worth ${pin.label}` : pin.direction === 'out' ? 'output' : 'input';
  }
  const known: Record<string, string> = { CLK: 'clock', EN: 'enable', RST: 'reset', S: 'select', D: 'data', Q: 'stored trit', HI: 'high', LO: 'low', Y: 'output' };
  const word = known[pin.name];
  return `${pin.name}${word ? `, ${word}` : ''}${pin.binary && pin.direction === 'in' ? ', - or + only' : ''}`;
}

/** The middle of each piece of the selected wire that is long enough to be gripped. */
export function handlesOf(circuit: Circuit, wires: ReadonlySet<number>): { wire: number; piece: number; x: number; y: number; flat: boolean }[] {
  const wire = wires.size === 1 ? circuit.wires.find((other) => wires.has(other.id)) : undefined;
  const handles: { wire: number; piece: number; x: number; y: number; flat: boolean }[] = [];
  for (let i = 2; wire && i < wire.points.length; i += 2) {
    const [x1, y1, x2, y2] = wire.points.slice(i - 2, i + 2) as [number, number, number, number];
    if (Math.abs(x2 - x1) + Math.abs(y2 - y1) >= 30) {
      handles.push({ wire: wire.id, piece: i / 2 - 1, x: (x1 + x2) / 2, y: (y1 + y2) / 2, flat: y1 === y2 });
    }
  }
  return handles;
}

