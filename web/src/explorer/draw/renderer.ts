import { LEVEL_CONFLICT, LEVEL_FLOATING, LEVEL_ZERO } from '../../net/protocol';
import { busPitch, clip, fitName, freeRow, rowBeside, spacedRows, TINY, wirePixels } from '../layout/labels';
import { strandOrder } from '../layout/seat';
import type { GeoNode, GeoWire, Pin } from '../layout/types';
import type { Camera } from '../scene/camera';
import { flowOf } from '../scene/current';
import type { Filters } from '../scene/filters';
import type { Kit, Library, Tap } from '../scene/library';
import type { Part } from '../scene/part';
import type { NetTrace } from '../scene/trace';
import type { NumberFormat } from '../../design/number';
import { placeValues, stepOf, TAG_HEIGHT, TAG_LETTER, TAG_SIZE, type Tag } from '../layout/values';
import { chosenInput } from '../scene/faces';
import { carriesInstruction } from '../names/instruction';
import { lettersOf, numberText } from '../scene/number';
import { sheetGround, sheetPart, sheetPrint } from './sheet';
import { drawNames } from '../names/draw';
import { pinText } from '../names/words';
import { RectBatch, TextBatch } from './batch';
import { paintBlock, paintNote } from '../blocks/paint';
import { legNames } from '../layout/seat';
import { boardGround, boardPart, boardPrint, bondWires, nameLegs, openPackage } from './board';
import { cutOut, DotBatch } from './dots';
import { atRest, sign, strengthOf } from './levels';
import { CODE_FONT, face, GOLD, ground, LEVELS, LEVEL_UNKNOWN, MASK_DEEP, SILK, SILK_DIM, UI_FONT, WEIGHT } from './palette';
import { drawSchematic } from './schematic';
import { LEAD, leadLength, lookOf, traceBody, traceDetail, type SymbolLook } from './symbols';

/** What the user pointed at, inside the explorer. */
/** `node` is the wire between transistors under the pointer, in a part that shows them. */
/** `close` tells that the camera is in the part, or so near that a card about it would cover what one looks at. */
export type Spot = { kind: 'part'; part: Part; node?: number; pin?: PinSpot; close?: true } | { kind: 'net'; trace: NetTrace; at: Part; wire: number; pin?: PinSpot };

/** A pin with a text about it: the card at the pointer speaks of the pin then. */
export interface PinSpot {
  part: Part;
  port: string;
}

export interface Look {
  filters: Filters;
  now: number;
  /** 1 when changes are slow enough to follow, 0 when they blur into a shimmer. */
  pace: number;
  reduced: boolean;
  /** Notation of the numbers; decimal when nothing is said. */
  format?: NumberFormat;
  /** The machine stands still: since when, in page milliseconds. What changed then stays marked. Null while it runs. */
  stoodAt?: number | null;
  hover: Spot | null;
  selection: Spot | null;
  /** Paths of the gates on the slowest way through the circuit, and of everything that contains them. */
  critical: ReadonlySet<string> | null;
}

/** A module (or gate) whose inside is on screen: where its box is and how large one inside unit is. */
export interface Sight {
  part: Part;
  x: number;
  y: number;
  w: number;
  h: number;
  /** CSS pixels per unit of the inside. */
  k: number;
  alpha: number;
  depth: number;
}

/** Box size in pixels at which the inside starts to show, and at which it has replaced the face. */
const OPEN_FROM = 180;
const OPEN_TO = 330;
/** From this size on one sees the inside rather than the part. */
export const HALF_OPEN = (OPEN_FROM + OPEN_TO) / 2;
const ASK_FROM = 90;

const TBUF: SymbolLook = lookOf('tbuf');

/** One number for how large a box looks, whatever its shape. */
export const sizeOf = (w: number, h: number): number => Math.sqrt(w * h * 1.4);

export class Renderer {
  readonly ctx: CanvasRenderingContext2D;
  readonly rects = new RectBatch();
  readonly texts = new TextBatch();
  readonly dots = new DotBatch();
  /** Insides drawn in the latest frame, outermost first. */
  readonly sights: Sight[] = [];
  count = 0;
  objects = 0;
  look!: Look;
  /** True when the picture will look different in the next frame without anything else happening. */
  alive = false;

  /** The part whose wires are being drawn, and which way the charge goes on them. */
  private placed = false;
  private flowing: Part | null = null;
  private flow: ReturnType<typeof flowOf> = [];
  private width = 0;
  private height = 0;
  /** Colour slots of the batch above: one per level, and the neutral ones. */
  readonly levels = LEVELS.map((color) => this.rects.slot(color));
  readonly gold = this.rects.slot(GOLD);
  readonly silk = this.rects.slot(SILK);
  readonly dim = this.rects.slot(SILK_DIM);
  private readonly fonts: [string, string, string] = [UI_FONT, UI_FONT, CODE_FONT];

  constructor(
    private readonly canvas: HTMLCanvasElement,
    private readonly library: Library,
  ) {
    this.ctx = canvas.getContext('2d', { alpha: false })!;
  }

  draw(root: Part, camera: Camera, look: Look): void {
    const dpr = this.canvas.width / camera.width;
    this.look = look;
    this.flowing = null;
    this.width = camera.width;
    this.height = camera.height;
    this.alive = false;
    this.placed = false;
    this.objects = 0;
    this.count = 0;
    const ctx = this.ctx;
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.fillStyle = MASK_DEEP;
    ctx.fillRect(0, 0, this.width, this.height);
    this.rects.begin(0, 0, this.width, this.height, camera.moving ? 0 : dpr);
    this.dots.begin(this.width, this.height);
    if (!root.kit.inside) {
      return;
    }
    const { x, y, scale } = camera.view;
    this.push(root, this.width / 2 - x * scale, this.height / 2 - y * scale, root.kit.inside.w * scale, root.kit.inside.h * scale, 1, 0);

    // Sights are found level by level, so whole levels can be painted together, outermost first.
    let done = 0;
    while (done < this.count) {
      const end = this.count;
      for (let i = done; i < end; i++) {
        this.lookInside(this.sights[i]!);
      }
      this.paint(done, end);
      done = end;
    }
    for (let i = this.count; i < this.sights.length && i < this.count + 8; i++) {
      this.sights[i]!.w = 0;
    }
  }

  private push(part: Part, x: number, y: number, w: number, h: number, alpha: number, depth: number): void {
    let sight = this.sights[this.count];
    if (!sight) {
      sight = { part, x, y, w, h, k: 1, alpha, depth };
      this.sights.push(sight);
    }
    sight.part = part;
    sight.x = x;
    sight.y = y;
    sight.w = w;
    sight.h = h;
    sight.k = w / part.insideWidth;
    sight.alpha = alpha;
    sight.depth = depth;
    this.count++;
  }

  private visible(x: number, y: number, w: number, h: number): boolean {
    return x < this.width && y < this.height && x + w > 0 && y + h > 0;
  }

  /** 0 while a box is closed, 1 when its inside has taken over. */
  openness(kit: Kit, w: number, h: number): number {
    const size = sizeOf(w, h);
    if (size < OPEN_FROM || !kit.ready) {
      return 0;
    }
    const t = Math.min(1, (size - OPEN_FROM) / (OPEN_TO - OPEN_FROM));
    const loaded = this.look.reduced ? 1 : Math.min(1, (this.look.now - kit.readyAt) / 300);
    if (loaded < 1) {
      this.alive = true;
    }
    return t * t * (3 - 2 * t) * loaded;
  }

  private lookInside(sight: Sight): void {
    const inside = sight.part.kit.inside;
    if (!inside) {
      return;
    }
    const { x, y, k, part } = sight;
    for (let i = 0; i < inside.nodes.length; i++) {
      const node = inside.nodes[i]!;
      const w = node.w * k;
      const h = node.h * k;
      if (w < ASK_FROM || !this.visible(x + node.x * k, y + node.y * k, w, h)) {
        continue;
      }
      const kit = part.kit.children[i]!;
      this.library.open(kit);
      const open = this.openness(kit, w, h);
      if (open > 0.01) {
        this.push(part.child(i), x + node.x * k, y + node.y * k, w, h, open * sight.alpha, sight.depth + 1);
      }
    }
  }

  private paint(from: number, to: number): void {
    const ctx = this.ctx;
    for (let i = from; i < to; i++) {
      const s = this.sights[i]!;
      if (s.part.kit.inside?.board) {
        boardGround(this, s);
        continue;
      }
      if (s.part.kit.inside?.die) {
        openPackage(this, s);
        continue;
      }
      ctx.globalAlpha = s.alpha;
      ctx.fillStyle = ground(s.depth);
      const x = Math.max(-4, s.x);
      const y = Math.max(-4, s.y);
      ctx.fillRect(x, y, Math.min(this.width + 4, s.x + s.w) - x, Math.min(this.height + 4, s.y + s.h) - y);
      if (s.part.kit.inside?.sheet) {
        sheetGround(this, s);
      }
    }
    ctx.globalAlpha = 1;
    for (let i = from; i < to; i++) {
      const s = this.sights[i]!;
      if (s.part.kit.inside) {
        this.wires(s);
      }
    }
    this.rects.flush(ctx);
    this.dots.flush(ctx);
    for (let i = from; i < to; i++) {
      const s = this.sights[i]!;
      if (s.part.kit.inside) {
        if (s.part.kit.inside.die) {
          bondWires(this, s);
          nameLegs(this, s);
        }
        this.parts(s);
        this.numbers(s);
        drawNames(this, s);
        paintNote(this, s);
        boardPrint(this, s);
        sheetPrint(this, s);
      } else if (s.part.kit.schematic) {
        drawSchematic(this, s);
      }
    }
    this.rects.flush(ctx);
    this.dots.flush(ctx);
    for (let i = from; i < to; i++) {
      this.header(this.sights[i]!);
    }
    this.texts.flush(ctx, this.fonts);
  }

  // -- Wires ----------------------------------------------------------------------------------------------------------

  private wires(s: Sight): void {
    const { kit, levels } = s.part;
    const g = kit.inside!;
    const { bounds, classes } = kit;
    const { filters } = this.look;
    const left = -s.x / s.k;
    const top = -s.y / s.k;
    const right = left + this.width / s.k;
    const bottom = top + this.height / s.k;
    const margin = 4;
    const hover = this.look.hover?.kind === 'net' ? this.look.hover.trace.inside(s.part) : null;
    const chosen = this.look.selection?.kind === 'net' ? this.look.selection.trace.inside(s.part) : null;
    const glow = hover ?? chosen;
    const rest = atRest(s.k, kit.singles);
    for (let i = 0; i < g.wires.length; i++) {
      if (!filters[classes[i]!] || (!filters.passives && kit.stubs[i])) {
        continue;
      }
      const b = i * 4;
      if (bounds[b]! > right + margin || bounds[b + 1]! > bottom + margin || bounds[b + 2]! < left - margin || bounds[b + 3]! < top - margin) {
        continue;
      }
      const wire = g.wires[i]!;
      this.objects++;
      const marked = glow !== null && carries(kit, wire, glow);
      if (marked) {
        this.polyline(s, wire.points, this.gold, s.alpha * (hover ? 0.6 : 0.5), wirePixels(wire.width, s.k) + 6);
      }
      if (wire.width === 1) {
        const trit = wire.trits[0]![0];
        const level = levels ? levels[trit]! : LEVEL_UNKNOWN;
        const strength = marked || rest === 1 || !levels ? 1 : strengthOf(level, rest, this.freshness(s.part.changed[trit]!));
        this.thinWire(s, i, wire, level, s.alpha * strength);
      } else {
        this.bus(s, i, wire, levels);
      }
    }
    if (s.k > 0.35) {
      for (let i = 0; i < g.dots.length; i += 3) {
        const wire = g.wires[g.dots[i]!]!;
        if (!filters[classes[g.dots[i]!]!]) {
          continue;
        }
        if (levels && wire.width > 1 && this.pitch(s, wire.width) >= SPLIT) {
          continue;
        }
        const level = levels && wire.width === 1 ? levels[wire.trits[0]![0]]! : levels ? sign(levels, wire) : LEVEL_UNKNOWN;
        if (wire.width > 1 && s.part.kit.inside!.board) {
          continue;
        }
        const size = junctionSize(wire.width, s.k, level);
        this.rects.add(this.levels[level]!, s.alpha, s.x + g.dots[i + 1]! * s.k - size / 2, s.y + g.dots[i + 2]! * s.k - size / 2, size, size);
      }
    }
    for (const bar of g.bars) {
      this.rects.add(bar.kind === 'shared' ? this.silk : this.dim, s.alpha, s.x + bar.x * s.k, s.y + bar.y * s.k, Math.max(1.5, bar.w * s.k), bar.h * s.k);
    }
  }

  private thinWire(s: Sight, index: number, wire: GeoWire, level: number, alpha: number): void {
    const copper = s.part.kit.inside!.board && s.part.kit.classes[index] === 'power' ? 2.2 : 1;
    const thickness = Math.max(level === LEVEL_ZERO || level >= LEVEL_FLOATING ? 1 : 1.4, wirePixels(1, s.k) * WEIGHT[level]! * copper);
    const slot = this.levels[level]!;
    const trit = wire.trits[0]![0];
    const { points } = wire;
    if (level === LEVEL_FLOATING) {
      for (let i = 2; i < points.length; i += 2) {
        this.rects.dashes(slot, alpha, s.x + points[i - 2]! * s.k, s.y + points[i - 1]! * s.k, s.x + points[i]! * s.k, s.y + points[i + 1]! * s.k, thickness, 5, 4);
      }
      return;
    }
    if (level === LEVEL_CONFLICT) {
      this.zigzag(s, points, thickness);
      return;
    }
    let p: ArrayLike<number> = points;
    let length = points.length;
    const taps = s.part.kit.taps[index]!;
    if (taps[0] ?? taps[1]) {
      length = strand(points, 0, STRAND);
      p = STRAND;
      this.reach(s, taps, trit, length, slot);
    }
    this.polyline(s, p, slot, level === LEVEL_UNKNOWN ? alpha * 0.8 : alpha, thickness, length);
    this.electrons(s, index, trit, p, length);
  }

  /** Moves the ends of the line in STRAND from the middle of a bus to the trit it belongs to, and marks the joint. */
  private reach(s: Sight, taps: readonly [Tap | null, Tap | null], trit: number, length: number, slot: number): void {
    const { wires } = s.part.kit.inside!;
    for (let end = 0; end < 2; end++) {
      const tap = taps[end];
      if (!tap || !s.part.levels) {
        continue;
      }
      const bus = wires[tap.bus]!;
      const pitch = this.pitch(s, bus.width);
      const position = pitch >= SPLIT ? positionOf(bus, trit) : -1;
      if (position < 0) {
        continue;
      }
      const shift = ((position - (bus.width - 1) / 2) * pitch) / s.k;
      const at = end === 0 ? 0 : length - 2;
      STRAND[at] = STRAND[at]! + tap.nx * shift;
      STRAND[at + 1] = STRAND[at + 1]! + tap.ny * shift;
      const size = Math.min(8, Math.max(3, pitch * 0.9));
      this.rects.add(slot, s.alpha, s.x + STRAND[at]! * s.k - size / 2, s.y + STRAND[at + 1]! * s.k - size / 2, size, size);
    }
  }

  polyline(s: Sight, p: ArrayLike<number>, slot: number, alpha: number, thickness: number, length = p.length): void {
    for (let i = 2; i < length; i += 2) {
      this.rects.line(slot, alpha, s.x + p[i - 2]! * s.k, s.y + p[i - 1]! * s.k, s.x + p[i]! * s.k, s.y + p[i + 1]! * s.k, thickness);
    }
  }

  /** Distance in pixels between the trits of a bus. On the board it is fixed, elsewhere they move apart as the camera comes closer. */
  private pitch(s: Sight, width: number): number {
    const board = s.part.kit.inside!.board;
    return board ? board.pitch * s.k : busPitch(width, s.k);
  }

  private bus(s: Sight, number: number, wire: GeoWire, levels: Uint8Array | null): void {
    const pitch = this.pitch(s, wire.width);
    // A band while the trits are too close together, then single lines; in between the band fades into the lines.
    const split = levels ? Math.min(1, Math.max(0, (pitch - SPLIT * 0.7) / (SPLIT * 0.3))) : 0;
    if (split < 1) {
      const thickness = Math.max(2.2, pitch * wire.width);
      const level = levels && !wire.bundle ? sign(levels, wire) : LEVEL_UNKNOWN;
      const heavy = Math.min(1, Math.max(0, (thickness - 6) / 18));
      const alpha = s.alpha * (1 - split) * (0.92 - 0.5 * heavy);
      if (level === LEVEL_FLOATING) {
        const p = wire.points;
        if (thickness > 6) {
          this.polyline(s, p, this.levels[level]!, alpha * 0.4, thickness);
        }
        for (let i = 2; i < p.length; i += 2) {
          this.rects.dashes(this.levels[level]!, s.alpha * (1 - split), s.x + p[i - 2]! * s.k, s.y + p[i - 1]! * s.k, s.x + p[i]! * s.k, s.y + p[i + 1]! * s.k, Math.min(2.4, thickness), 6, 5);
        }
      } else {
        this.polyline(s, wire.points, this.levels[level]!, alpha, thickness);
      }
      if (levels && split === 0 && !wire.bundle) {
        this.electrons(s, number, busiest(s.part, wire), wire.points);
      }
    }
    if (split === 0 || !levels) {
      return;
    }
    let index = 0;
    const taps = s.part.kit.taps[number]!;
    const turn = strandOrder(wire.points);
    for (const [first, count] of wire.trits) {
      for (let t = first; t < first + count; t++, index++) {
        const length = strand(wire.points, ((index - (wire.width - 1) / 2) * pitch * turn) / s.k, STRAND);
        const level = levels[t]!;
        const line = Math.min(5, Math.max(1, pitch * 0.4 * WEIGHT[level]!));
        this.reach(s, taps, t, length, this.levels[level]!);
        this.polyline(s, STRAND, this.levels[level]!, s.alpha * split, line, length);
        if (split === 1) {
          this.electrons(s, number, t, STRAND, length);
        }
      }
    }
  }

  /** Dots that run along a wire while its charge moves: from the driver when it falls, back to it when it rises. */
  private electrons(s: Sight, index: number, trit: number, points: ArrayLike<number>, length = points.length): void {
    const { look } = this;
    if (!look.filters.electrons || s.k < 0.22 || trit < 0) {
      return;
    }
    const age = look.now - s.part.changed[trit]!;
    const life = 500 + 700 * look.pace;
    if (age > life || s.part.rose[trit] === 0) {
      return;
    }
    this.alive = true;
    const direction = -s.part.rose[trit]!;
    const strength = (1 - age / life) * (0.45 + 0.55 * look.pace) * s.alpha;
    const { width } = s.part.kit.inside!.wires[index]!;
    const travel = look.reduced ? 0 : look.now * (0.05 + 0.05 * look.pace);
    const radius = Math.min(3.2, Math.max(1.3, 1.6 * Math.sqrt(s.k) + (width > 1 ? 0.5 : 0)));
    if (this.flowing !== s.part) {
      this.flowing = s.part;
      this.flow = flowOf(s.part);
    }
    const spans = this.flow[index];
    if (!spans) {
      this.dots.run(points, length, s.x, s.y, s.k, direction, travel, strength, radius, look.reduced);
      return;
    }
    for (const { from, to } of spans) {
      this.dots.run(STRETCH, cutOut(points, from, to, STRETCH), s.x, s.y, s.k, direction, travel, strength, radius, look.reduced);
    }
  }

  private zigzag(s: Sight, p: number[], thickness: number): void {
    const ctx = this.ctx;
    ctx.strokeStyle = LEVELS[LEVEL_CONFLICT]!;
    ctx.globalAlpha = s.alpha;
    ctx.lineWidth = thickness;
    ctx.beginPath();
    for (let i = 2; i < p.length; i += 2) {
      let [x1, y1, x2, y2] = [s.x + p[i - 2]! * s.k, s.y + p[i - 1]! * s.k, s.x + p[i]! * s.k, s.y + p[i + 1]! * s.k];
      x1 = Math.max(-20, Math.min(this.width + 20, x1));
      x2 = Math.max(-20, Math.min(this.width + 20, x2));
      y1 = Math.max(-20, Math.min(this.height + 20, y1));
      y2 = Math.max(-20, Math.min(this.height + 20, y2));
      const length = Math.hypot(x2 - x1, y2 - y1);
      const steps = Math.max(2, Math.round(length / 4));
      ctx.moveTo(x1, y1);
      for (let step = 1; step < steps; step++) {
        const side = step % 2 === 0 ? 2.5 : -2.5;
        const t = step / steps;
        ctx.lineTo(x1 + (x2 - x1) * t + (y2 !== y1 ? side : 0), y1 + (y2 - y1) * t + (y2 === y1 ? side : 0));
      }
      ctx.lineTo(x2, y2);
    }
    ctx.stroke();
    ctx.globalAlpha = 1;
  }

  // -- Parts ----------------------------------------------------------------------------------------------------------

  private parts(s: Sight): void {
    const { kit } = s.part;
    const g = kit.inside!;
    const ctx = this.ctx;
    const closed = face(s.depth);
    // Boxes first, then gates, each group in one path.
    ctx.lineWidth = Math.min(2, Math.max(0.8, 1.3 * s.k));
    ctx.strokeStyle = SILK;
    for (let i = 0; i < g.nodes.length; i++) {
      const node = g.nodes[i]!;
      const child = kit.children[i]!;
      const x = s.x + node.x * s.k;
      const y = s.y + node.y * s.k;
      const w = node.w * s.k;
      const h = node.h * s.k;
      if (!this.visible(x, y, w, h) || (child.cell.kind === 'passive' && !this.look.filters.passives)) {
        continue;
      }
      this.objects++;
      const open = w < ASK_FROM ? 0 : this.openness(child, w, h);
      this.child(s, node, child, i, x, y, w, h, 1 - open, closed);
    }
  }

  private child(s: Sight, node: GeoNode, child: Kit, index: number, x: number, y: number, w: number, h: number, shut: number, closed: string): void {
    const ctx = this.ctx;
    const alpha = s.alpha;
    const kind = child.cell.kind;
    const busy = this.look.filters.activity ? (s.part.activity?.[index] ?? 0) : 0;
    const symbol = kind === 'gate' ? lookOf(child.cell.symbol!) : kind === 'tristate' ? TBUF : null;

    if (w < 5) {
      this.rects.add(this.dim, alpha * 0.55, x, y, w, h);
      return;
    }
    if (s.part.kit.inside!.sheet && sheetPart(this, s, node, child, x, y, w, h)) {
      this.marks(s, child, index, x, y, w, h);
      return;
    }
    if (s.part.kit.inside!.board) {
      if (kind === 'const' && !this.look.filters.power) {
        return;
      }
      boardPart(this, s, node, child, index, x, y, w, h, shut, busy);
      this.marks(s, child, index, x, y, w, h);
      return;
    }
    const edge = Math.min(2, Math.max(0.8, 1.2 * s.k));
    if (s.part.kit.blocks) {
      paintBlock(this, s, node, index, x, y, w, h);
      this.frame(x, y, w, h, alpha * 0.85, edge);
      this.pads(s, node, index, alpha);
      this.marks(s, child, index, x, y, w, h);
      return;
    }
    if (!symbol || shut < 1) {
      // The outline stays while the inside appears within it.
      this.frame(x, y, w, h, symbol ? alpha * (1 - shut) * 0.8 : alpha * (w < 26 ? 0.6 : 0.85), edge);
    }
    if (shut > 0) {
      ctx.globalAlpha = alpha * shut;
      ctx.fillStyle = closed;
      if (symbol && w >= 14) {
        const k = s.k;
        const ternary = kind === 'gate' && child.cell.ports.some((p) => !p.binary);
        ctx.beginPath();
        traceBody(ctx, symbol, x, y, node.w, node.h, k);
        ctx.fill();
        this.tint(busy, alpha * shut);
        ctx.strokeStyle = SILK;
        ctx.lineWidth = Math.min(2.2, Math.max(0.9, 1.3 * k));
        traceDetail(ctx, symbol, ternary, x, y, node.w, node.h, k);
        ctx.stroke();
        this.leads(s, node, index, symbol, shut);
        this.through(s, node, index, LEAD, shut);
      } else if (symbol) {
        ctx.fillRect(x + w * 0.15, y + h * 0.1, w * 0.7, h * 0.8);
        this.frame(x + w * 0.15, y + h * 0.1, w * 0.7, h * 0.8, alpha * 0.6, 0.8);
      } else {
        ctx.fillRect(x, y, w, h);
        if (busy > 0) {
          ctx.beginPath();
          ctx.rect(x, y, w, h);
          this.tint(busy, alpha * shut);
        }
        this.through(s, node, index, 0, shut);
        this.boxFace(s, node, child, x, y, w, h, shut);
      }
      ctx.globalAlpha = 1;
    }
    if (!symbol) {
      this.pads(s, node, index, alpha);
    }
    this.marks(s, child, index, x, y, w, h);
    if (this.look.filters.labels && symbol && shut > 0 && s.k * 7 > TINY) {
      const size = Math.min(12, 7 * s.k);
      this.texts.add(clip(readable(child, s, index), (node.w + 14) / 4), x + w / 2, y + h + 4 + size * 0.95, size, 0, SILK_DIM, alpha * shut * fade(size), 'center');
    }
  }

  /** Lightens the current path by how busy the part is. */
  tint(busy: number, alpha: number): void {
    if (busy > 0.004) {
      const { ctx } = this;
      ctx.globalAlpha = alpha * Math.min(0.5, 0.12 + busy * 0.8);
      ctx.fillStyle = '#9ff0c4';
      ctx.fill();
      ctx.globalAlpha = alpha;
    }
  }

  frame(x: number, y: number, w: number, h: number, alpha: number, edge: number, slot = this.silk): void {
    this.rects.line(slot, alpha, x, y, x + w, y, edge);
    this.rects.line(slot, alpha, x, y + h, x + w, y + h, edge);
    this.rects.line(slot, alpha, x, y, x, y + h, edge);
    this.rects.line(slot, alpha, x + w, y, x + w, y + h, edge);
  }

  /** The short wires between the border of a gate and its body. */
  private leads(s: Sight, node: GeoNode, index: number, symbol: SymbolLook, shut: number): void {
    const trits = s.part.kit.pinTrits[index]!;
    const { levels } = s.part;
    for (let i = 0; i < node.pins.length; i++) {
      const pin = node.pins[i]!;
      const level = levels && trits[i]! >= 0 ? levels[trits[i]!]! : LEVEL_UNKNOWN;
      const length = leadLength(symbol, pin.side, pin.x, pin.y, node.w, node.h);
      const x1 = s.x + (node.x + pin.x) * s.k;
      const y1 = s.y + (node.y + pin.y) * s.k;
      const dx = pin.side === 'W' ? length : pin.side === 'E' ? -length : 0;
      const dy = pin.side === 'N' ? length : pin.side === 'S' ? -length : 0;
      const thickness = Math.max(1, wirePixels(1, s.k) * WEIGHT[level]!);
      this.rects.line(this.levels[level]!, s.alpha * shut, x1, y1, x1 + dx * s.k, y1 + dy * s.k, thickness);
    }
  }

  /** In a selector: the way from the input that is connected through to the output. */
  private through(s: Sight, node: GeoNode, index: number, lead: number, shut: number): void {
    const way = s.part.kit.ways[index];
    const { levels } = s.part;
    if (!way || !levels || way.select < 0 || node.w * s.k < 26) {
      return;
    }
    const input = chosenInput(way.selector, levels[way.select]!);
    const from = node.pins.find((p) => p.port === input);
    const to = node.pins.find((p) => p.port === way.selector.output);
    const field = way.fields.find((f) => f.port === way.selector.output);
    if (!from || !to || !field) {
      return;
    }
    const level = sign(levels, field);
    const left = s.x + (node.x + lead) * s.k;
    const right = s.x + (node.x + node.w - lead) * s.k;
    const [y1, y2] = [s.y + (node.y + from.y) * s.k, s.y + (node.y + to.y) * s.k];
    const turn = left + (right - left) * THROUGH;
    const thickness = Math.min(5, Math.max(1.6, wirePixels(field.width, s.k) * 0.8));
    const slot = this.levels[level]!;
    const alpha = s.alpha * shut * 0.9;
    this.rects.line(slot, alpha, left, y1, turn, y1, thickness);
    this.rects.line(slot, alpha, turn, y1, turn, y2, thickness);
    this.rects.line(slot, alpha, turn, y2, right, y2, thickness);
    if (lead === 0 && node.w * s.k > 60) {
      // The ends of the others show that they are cut off.
      for (const pin of node.pins) {
        if (pin !== from && way.selector.inputs.includes(pin.port)) {
          const y = s.y + (node.y + pin.y) * s.k;
          this.rects.line(this.dim, alpha * 0.6, left, y, left + node.w * s.k * 0.12, y, 1.2);
          this.rects.line(this.dim, alpha * 0.6, left + node.w * s.k * 0.12, y - 3, left + node.w * s.k * 0.12, y + 3, 1.2);
        }
      }
    }
  }

  /** Contacts on the border, where the wires of both sides meet. */
  private pads(s: Sight, node: GeoNode, index: number, alpha: number): void {
    if (s.k < 0.4) {
      return;
    }
    const trits = s.part.kit.pinTrits[index]!;
    const { levels } = s.part;
    for (let i = 0; i < node.pins.length; i++) {
      const pin = node.pins[i]!;
      if (trits[i]! < 0) {
        continue;
      }
      const level = levels && pin.width === 1 ? levels[trits[i]!]! : levels ? -1 : LEVEL_UNKNOWN;
      const across = Math.max(3, wirePixels(pin.width, s.k) + 2);
      const along = Math.min(8, Math.max(2.5, 3.2 * s.k));
      const vertical = pin.side === 'W' || pin.side === 'E';
      const w = vertical ? along : across;
      const h = vertical ? across : along;
      const slot = level >= 0 ? this.levels[level]! : this.silk;
      this.rects.add(slot, alpha, s.x + (node.x + pin.x) * s.k - w / 2, s.y + (node.y + pin.y) * s.k - h / 2, w, h);
    }
  }

  private boxFace(s: Sight, node: GeoNode, child: Kit, x: number, y: number, w: number, h: number, shut: number): void {
    const { cell } = child;
    const alpha = s.alpha * faceName(shut);
    if (cell.kind === 'const') {
      const size = Math.min(12, 9 * s.k);
      if (size >= TINY - 1) {
        this.texts.add(String(cell.value ?? 0), x + w / 2, y + h / 2 + size * 0.36, size, 2, SILK, alpha, 'center');
      }
      return;
    }
    if (!this.look.filters.labels) {
      return;
    }
    if (cell.kind === 'flop') {
      this.flopFace(s, node, x, y, w, h, alpha);
      return;
    }
    const reference = s.part.kit.inside!.sheet ? s.part.kit.cell.instances![node.instance]!.name.toUpperCase() : null;
    const name = reference ?? (cell.kind === 'module' || cell.kind === 'macro' ? readable(child, s, node.instance) : cell.title);
    const pinRoom = s.k * 6.5 > TINY ? 26 * s.k : 6;
    const way = s.part.kit.ways[node.instance];
    const selects = way ? way.selector.inputs.length > 0 : false;
    const holds = way?.fields.length === 1 && !selects && this.look.filters.values && s.part.levels !== null && h > 44;
    // The numbers of a register with several fields have the right half for themselves.
    const fields = way !== null && way !== undefined && !selects && way.fields.length > 1 && this.look.filters.values;
    const most = Math.min(16, 13 * Math.sqrt(Math.max(1, s.k)));
    const half = fields ? fitName(name, w * FIELDS - pinRoom - 4, h, most) : null;
    // Where half the box is too narrow for the name, it stands between two numbers.
    const between = fields && (half === null || half.lines.join('').endsWith('\u2026'));
    const room = Math.max(20, selects ? w * (THROUGH - 0.04) - 12 : fields && !between ? w * FIELDS - pinRoom - 4 : w - 2 * (between ? 4 : pinRoom));
    const cx = selects ? x + (w * THROUGH) / 2 : fields && !between ? x + (pinRoom + w * FIELDS - 4) / 2 : x + w / 2;
    const rows = between ? way.fields.map((field) => node.pins.find((p) => p.port === field.port)!.y * s.k) : [];
    let band: [number, number] | null = null;
    let below = y + h / 2;
    // A reference is short and matters more than the room around it.
    const fit = fitName(name, room, reference === null ? h : h * 1.4, most);
    if (fit) {
      const { lines, size } = fit;
      const second = lines.length === 1 && cell.title.toLowerCase() !== name && size > 9 && h > size * 3.4;
      const small = second ? Math.max(TINY, Math.min(size * 0.82, (room / cell.title.length) * 2)) : 0;
      const titled = second && small * cell.title.length * 0.47 < room + 8;
      const block = lines.length * size * 1.14 + (titled ? size * 1.25 : 0);
      const middle = selects ? this.rowOfName(s, node, h, block) : between ? freeRow(h, rows) : h / 2;
      band = between ? [middle - block / 2, middle + block / 2] : null;
      let cy = y + middle - (holds ? size * 0.6 : 0) + size * 0.34 - (titled ? size * 0.62 : (lines.length - 1) * size * 0.57);
      for (const line of lines) {
        this.texts.add(line, cx, cy, size, 1, SILK, alpha * fade(size), 'center');
        cy += size * 1.14;
      }
      if (titled) {
        this.texts.add(cell.title, cx, cy + size * 0.11, small, 0, SILK_DIM, alpha * fade(small), 'center');
      }
      below = cy - size * 1.14 + (titled ? size * 1.25 : 0);
    }
    const size = Math.min(12, 6.5 * s.k);
    if (size >= TINY) {
      for (let i = 0; i < node.pins.length; i++) {
        const pin = node.pins[i]!;
        this.pinName(pin, x + pin.x * s.k, y + pin.y * s.k, size, alpha * fade(size), 4 + 2 * s.k + child.pinRows[i]! * size * 1.2);
      }
    }
    this.held(s, node, x, y, w, h, alpha, below, band);
  }

  /** Where the name of a selector stands: off the wire from the chosen input. */
  private rowOfName(s: Sight, node: GeoNode, h: number, block: number): number {
    const way = s.part.kit.ways[node.instance]!;
    const { levels } = s.part;
    const input = levels && way.select >= 0 ? chosenInput(way.selector, levels[way.select]!) : null;
    const pin = node.pins.find((p) => p.port === input);
    return pin ? rowBeside(h, block, pin.y * s.k, wirePixels(pin.width, s.k) / 2 + 2) : h / 2;
  }

  /** What a register holds: below its name, or for a register with many fields beside the pin of each. */
  private held(s: Sight, node: GeoNode, x: number, y: number, w: number, h: number, alpha: number, below: number, band: [number, number] | null): void {
    const way = s.part.kit.ways[node.instance];
    const { levels } = s.part;
    if (!way || way.selector.inputs.length > 0 || !levels || !this.look.filters.values) {
      return;
    }
    const alone = way.fields.length === 1;
    const pins = way.fields.map((field) => node.pins.find((p) => p.port === field.port)!);
    for (const i of spacedRows(pins.map((pin, n) => ({ y: pin.y * s.k, width: way.fields[n]!.width })), TAG_SIZE + 1)) {
      const field = way.fields[i]!;
      const pin = pins[i]!;
      if (band && pin.y * s.k > band[0] - TAG_SIZE / 2 && pin.y * s.k < band[1] + TAG_SIZE / 2) {
        continue;
      }
      const text = this.valueText(levels, field, field.port);
      const label = alone ? 0 : Math.min(12, 6.5 * s.k) >= TINY ? field.port.length * 6.5 * s.k * 0.55 + 14 : 6;
      const size = Math.min(TAG_SIZE, (((alone ? w - 8 : w * (1 - FIELDS) - label) / text.length) * TAG_SIZE) / TAG_LETTER, alone ? h * 0.3 : 13);
      if (size < TINY || (alone && below + size * 1.9 > y + h)) {
        continue;
      }
      const long = (text.length * TAG_LETTER * size) / TAG_SIZE;
      const middle = alone ? x + w / 2 : x + w - label - long / 2;
      const base = alone ? below + size * 1.45 : y + pin.y * s.k + size * 0.36;
      this.texts.add(text, middle, base, size, 2, SILK, alpha, 'center');
      const fresh = this.freshness(latest(s.part, field));
      if (fresh > 0) {
        this.rects.add(this.gold, alpha * fresh, middle - long / 2, base + 2.5, long, 1.5);
      }
    }
  }

  pinName(pin: Pin, x: number, y: number, size: number, alpha: number, gap: number): void {
    if (pin.side === 'W' || pin.side === 'E') {
      this.texts.add(pinText(pin.port), pin.side === 'W' ? x + gap : x - gap, y + size * 0.34, size, 0, SILK_DIM, alpha, pin.side === 'W' ? 'left' : 'right');
    } else {
      this.texts.add(pinText(pin.port), x, pin.side === 'N' ? y + gap + size * 0.8 : y - gap, size, 0, SILK_DIM, alpha, 'center');
    }
  }

  private flopFace(s: Sight, node: GeoNode, x: number, y: number, w: number, h: number, alpha: number): void {
    const size = Math.min(15, 9 * s.k);
    const { ctx } = this;
    for (const pin of node.pins) {
      const px = x + pin.x * s.k;
      const py = y + pin.y * s.k;
      if (pin.port === 'CLK') {
        const r = 5 * s.k;
        ctx.globalAlpha = alpha;
        ctx.strokeStyle = SILK;
        ctx.lineWidth = Math.min(2, Math.max(0.8, 1.2 * s.k));
        ctx.beginPath();
        ctx.moveTo(px - r, py);
        ctx.lineTo(px, py - r * 1.5);
        ctx.lineTo(px + r, py);
        ctx.stroke();
      } else if (size >= TINY) {
        this.pinName(pin, px, py, size, alpha * fade(size), 3 + 2 * s.k);
      }
    }
    if (size >= TINY && h > 30) {
      const small = Math.min(12, 7 * s.k);
      const name = clip(readable(s.part.kit.children[node.instance]!, s, node.instance), node.w / 4.2);
      this.texts.add(name, x + w / 2, y + h * 0.62 + small * 0.4, small, 0, SILK_DIM, alpha * fade(small), 'center');
    }
  }

  /** Selection, pointer and overlay marks around a part. */
  private marks(s: Sight, child: Kit, index: number, x: number, y: number, w: number, h: number): void {
    const { selection, hover, critical } = this.look;
    const isAt = (spot: Spot | null): boolean => spot?.kind === 'part' && spot.part.parent === s.part && spot.part.index === index;
    if (isAt(selection)) {
      this.frame(x - 3, y - 3, w + 6, h + 6, 1, 2, this.gold);
    } else if (isAt(hover)) {
      this.frame(x - 2, y - 2, w + 4, h + 4, 0.75, 1.2, this.gold);
    }
    if (!child.ready && !s.part.kit.blocks && Math.sqrt(w * h * 1.4) > OPEN_TO) {
      const note = child.problem !== null ? 'The inside cannot be drawn' : child.asked && child.opens ? 'Drawing the inside' : child.cell.kind === 'macro' ? 'Modelled as one block, without gates inside' : null;
      if (note !== null) {
        this.texts.add(note, Math.min(this.width - 90, Math.max(90, x + w / 2)), Math.min(this.height - 40, y + h / 2 + Math.min(h * 0.2, 60)), 12, 0, SILK_DIM, s.alpha, 'center');
      }
    }
    if (this.look.filters.critical && critical) {
      const path = s.part.path === '' ? s.part.kit.cell.instances![index]!.name : `${s.part.path}/${s.part.kit.cell.instances![index]!.name}`;
      if (critical.has(path)) {
        this.rects.add(this.gold, child.opens && w > OPEN_TO ? 0.05 : 0.32, x, y, w, h);
        this.frame(x, y, w, h, 0.9, 1.6, this.gold);
      }
    }
  }

  // -- Names ----------------------------------------------------------------------------------------------------------

  /** Size of the canvas in CSS pixels. */
  get size(): { width: number; height: number } {
    return { width: this.width, height: this.height };
  }

  /** @param name What the wire is called in the design; it tells an instruction from other numbers. */
  valueText(levels: Uint8Array, wire: Pick<GeoWire, 'trits' | 'width'>, name = ''): string {
    return numberText(levels, wire.trits, wire.width, this.look.format ?? 'decimal', carriesInstruction(name));
  }

  /** How strongly a number is marked because it changed: for a moment, or until the next step while the machine stands. */
  freshness(changed: number): number {
    const { now, pace, stoodAt = null } = this.look;
    if (stoodAt !== null) {
      return changed >= stoodAt - SAME_STEP ? 1 : 0;
    }
    const age = now - changed;
    if (age >= MARKED || pace <= 0.3) {
      return 0;
    }
    this.alive = true;
    return 1 - age / MARKED;
  }

  /** What a bundle of single wires is for, written on it. */
  private bundleName(name: string, tag: Tag, x: number, y: number, k: number, alpha: number, plate: string): void {
    const long = tag.room * k;
    const [w, h] = tag.turn ? [TAG_HEIGHT, long] : [long, TAG_HEIGHT];
    this.ctx.globalAlpha = alpha;
    this.ctx.fillStyle = plate;
    this.ctx.fillRect(x - w / 2, y - h / 2, w, h);
    const base = TAG_SIZE * 0.36;
    this.texts.add(name, tag.turn ? x + base : x, tag.turn ? y : y + base, TAG_SIZE + 0.5, 0, SILK, alpha, 'center', tag.turn);
  }

  /** Numbers on the buses, always of the same size and placed for the present zoom. */
  private numbers(s: Sight): void {
    const { kit, levels } = s.part;
    const g = kit.inside!;
    if (!this.look.filters.values || !levels || g.board || s.k < 0.12 || s.w < 260) {
      return;
    }
    const step = stepOf(s.k);
    const format = this.look.format ?? 'decimal';
    const key = `${step} ${format}`;
    let tags = kit.tags.get(key);
    if (!tags) {
      // Placing takes a few milliseconds for the largest modules, so each frame does it for one.
      if (this.placed) {
        this.alive = true;
        return;
      }
      this.placed = true;
      tags = placeValues(g, step, (trits) => lettersOf(trits, format));
      kit.tags.set(key, tags);
    }
    const { ctx } = this;
    const alpha = Math.max(0, s.alpha * 2 - 1);
    if (alpha === 0) {
      return;
    }
    const plate = g.die ? BODY : ground(s.depth);
    for (const tag of tags) {
      const wire = g.wires[tag.wire]!;
      const x = s.x + tag.x * s.k;
      const y = s.y + tag.y * s.k;
      if (!this.look.filters[kit.classes[tag.wire]!] || x < -80 || y < -80 || x > this.width + 80 || y > this.height + 80) {
        continue;
      }
      if (wire.bundle) {
        this.bundleName(wire.bundle, tag, x, y, s.k, alpha, plate);
        continue;
      }
      const text = this.valueText(levels, wire, kit.cell.nets?.[wire.net]?.name);
      const room = tag.room * s.k - 5;
      const size = Math.min(TAG_SIZE, (room / text.length / TAG_LETTER) * TAG_SIZE);
      if (size < TINY) {
        continue;
      }
      const long = (text.length * TAG_LETTER * size) / TAG_SIZE + 6;
      const [w, h] = tag.turn ? [TAG_HEIGHT, long] : [long, TAG_HEIGHT];
      const fresh = this.freshness(latest(s.part, wire));
      ctx.globalAlpha = alpha;
      ctx.fillStyle = plate;
      ctx.fillRect(x - w / 2, y - h / 2, w, h);
      if (fresh > 0) {
        ctx.globalAlpha = alpha * fresh * 0.3;
        ctx.fillStyle = GOLD;
        ctx.fillRect(x - w / 2, y - h / 2, w, h);
        this.frame(x - w / 2, y - h / 2, w, h, alpha * fresh, 1, this.gold);
      }
      this.objects++;
      const base = size * 0.36;
      this.texts.add(text, tag.turn ? x + base : x, tag.turn ? y : y + base, size, 2, SILK, alpha, 'center', tag.turn);
    }
    ctx.globalAlpha = 1;
  }

  /** Title and pin names of an open part, along its border. */
  private header(s: Sight): void {
    if (s.depth === 0 || !this.look.filters.labels) {
      return;
    }
    const { kit } = s.part;
    const outline = kit.outline;
    const alpha = Math.max(0, s.alpha * 2 - 1);
    if (alpha === 0) {
      return;
    }
    const scale = s.w / outline.w;
    const wall = kit.inside?.die ? kit.inside.die.wall * s.k : 0;
    // On a chip with a leg at the very top the title stands beside its name.
    const high = kit.inside?.die ? legNames(kit.inside).filter((leg) => leg.side === 'W' && leg.y * s.k < wall + 26).map((leg) => pinText(leg.port).length * 6.5 + 8) : [];
    const indent = wall + 8 + Math.max(0, ...high);
    const firstPin = outline.pins.reduce((least, p) => (p.side === 'N' ? Math.min(least, p.x) : least), outline.w);
    const room = firstPin * scale - 8 - indent;
    const size = Math.min(14, Math.max(9.5, s.h * 0.04));
    const title = s.part.label;
    if (title.length * size * 0.52 < room) {
      this.texts.add(title, s.x + indent, s.y + wall + size * 1.35, size, 1, SILK, alpha, 'left');
      const width = title.length * size * 0.54;
      if (kit.cell.title.toLowerCase() !== title && (title.length + kit.cell.title.length) * size * 0.52 + 14 < room) {
        this.texts.add(kit.cell.title, s.x + indent + width + 10, s.y + wall + size * 1.35, size, 0, SILK_DIM, alpha, 'left');
      }
    }
    // On the board the legs of a chip carry its pin names; a gate has them where its wires enter.
    const ports = kit.inside?.ports ?? s.part.schematic!.outline.pins;
    const k = kit.inside ? s.k : scale;
    const small = kit.inside ? Math.min(12, 8 * s.k) : 12;
    if (small >= TINY) {
      for (const port of ports) {
        const x = s.x + port.x * k;
        const y = s.y + port.y * k;
        if (port.side === 'W' || port.side === 'E') {
          this.texts.add(pinText(port.port), port.side === 'W' ? x + 6 : x - 6, y - 3 - wirePixels(port.width, s.k) / 2, small, 0, SILK_DIM, alpha * fade(small), port.side === 'W' ? 'left' : 'right');
        } else {
          this.texts.add(pinText(port.port), x + 4 + wirePixels(port.width, s.k) / 2, port.side === 'N' ? y + small + 2 : y - 5, small, 0, SILK_DIM, alpha * fade(small), 'left');
        }
      }
    }
  }
}

/** Numbers that change while the machine runs slowly stay marked this long, in milliseconds. */
const MARKED = 1000;
/** Where the way through a selector turns toward the output, as a share of its width. The name stands left of it. */
const THROUGH = 0.86;
/** Share of the box of a register with several fields that belongs to its name; the numbers have the rest. */
const FIELDS = 0.5;
/** Levels and state of one step arrive this close to each other. */
const SAME_STEP = 60;
/** Ground of an open chip. */
const BODY = '#0a1f1a';

const STRAND = new Float64Array(256);
const STRETCH = new Float64Array(256);

/** Distance in pixels between the trits of a bus from which on they are drawn one by one. */
const SPLIT = 2.6;

/** Where a trit lies among the trits of a bus, or -1. */
function positionOf(bus: GeoWire, trit: number): number {
  let before = 0;
  for (const [first, count] of bus.trits) {
    if (trit >= first && trit < first + count) {
      return before + trit - first;
    }
    before += count;
  }
  return -1;
}

/** Shifts an orthogonal line sideways, so that the trits of a bus stay in order around corners. */
export function strand(points: number[], shift: number, out: Float64Array): number {
  const n = Math.min(points.length, out.length);
  for (let i = 0; i < n; i += 2) {
    let nx = 0;
    let ny = 0;
    if (i >= 2) {
      nx = -Math.sign(round(points[i + 1]! - points[i - 1]!));
      ny = Math.sign(round(points[i]! - points[i - 2]!));
    }
    if (i + 2 < n) {
      const mx = -Math.sign(round(points[i + 3]! - points[i + 1]!));
      const my = Math.sign(round(points[i + 2]! - points[i]!));
      nx = nx === 0 ? mx : nx;
      ny = ny === 0 ? my : ny;
    }
    out[i] = points[i]! + nx * shift;
    out[i + 1] = points[i + 1]! + ny * shift;
  }
  return n;
}

const round = (v: number): number => (Math.abs(v) < 1e-6 ? 0 : v);

/** Side of the dot where wires meet. It has to stand out from the line, however heavy the level makes that. */
export const junctionSize = (width: number, k: number, level: number): number =>
  Math.max(2.4, Math.min(6, 3.4 * k), wirePixels(width, k) * (width === 1 ? WEIGHT[level]! * 1.9 : 1.5));

/** The name on a closed part goes before the inside comes, so that they never lie on top of each other. */
export const faceName = (shut: number): number => Math.max(0, shut * 2 - 1);

const fade = (size: number): number => Math.min(1, Math.max(0, (size - TINY + 0.6) / 0.7));

/** The name of a part as words. */
function readable(kit: Kit, s: Sight, index: number): string {
  const { name } = s.part.kit.cell.instances![index]!;
  return name === '' ? kit.cell.title : name.replaceAll('_', ' ');
}

function carries(kit: Kit, wire: GeoWire, trits: ReadonlySet<number>): boolean {
  for (const [first, count] of wire.trits) {
    for (let t = first; t < first + count; t++) {
      if (trits.has(kit.roots[t]!)) {
        return true;
      }
    }
  }
  return false;
}

function busiest(part: Part, wire: Pick<GeoWire, 'trits'>): number {
  let best = -1;
  let time = -1e9;
  for (const [first, count] of wire.trits) {
    for (let t = first; t < first + count; t++) {
      if (part.changed[t]! >= time) {
        time = part.changed[t]!;
        best = t;
      }
    }
  }
  return best;
}

const latest = (part: Part, wire: Pick<GeoWire, 'trits'>): number => {
  const t = busiest(part, wire);
  return t < 0 ? -1e9 : part.changed[t]!;
};

export { wirePixels };
