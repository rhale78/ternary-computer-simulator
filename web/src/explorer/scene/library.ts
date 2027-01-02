import { IN_PAGE } from '../../local/mode';
import { answerWorker } from '../../local/relay';
import { ask } from '../../net/ask';
import { cells } from '../../net/api';
import { isSwitching, type CellDto, type InstanceDto, type TransistorDto } from '../../net/protocol';
import { Blocks, VIEWS } from '../blocks';
import type { LayoutAnswer, LayoutRequest } from '../layout/layout.worker';
import { shareTrits } from '../layout/check';
import { pinRows } from '../layout/labels';
import { tritRoots } from '../layout/netlist';
import { LEG, PITCH } from '../layout/board';
import { padOrder, seat, strandOrder } from '../layout/seat';
import { SHEET } from '../layout/sheet';
import type { CellLayout, GeoNode, Geometry, Outline, Pin, TritRun } from '../layout/types';
import type { Tag } from '../layout/values';
import type { Currents } from './current';
import { selectorOf, storedPorts, type Selector } from './faces';
import { classOf, supplyStubs, type WireClass } from './filters';
import { Schematic } from './schematic';

/** The end of a wire that lies on a wider wire of the same net: which wire, and the direction across it. */
export interface Tap {
  bus: number;
  nx: number;
  ny: number;
}

/** The output of a part inside a module, as trits of that module. */
export interface Field {
  port: string;
  trits: TritRun[];
  width: number;
}

/** What the closed box of a selector or a register shows. */
export interface Way {
  /** Without inputs for a register. */
  selector: Selector;
  /** Trit of the select, or -1. */
  select: number;
  fields: Field[];
}

/** Everything known about a cell, shared by all places where it is used. */
export class Kit {
  outline: Outline;
  /** Parts of a module, in the order of its instances. */
  children: Kit[] = [];
  /** Drawing of the inside of a module. */
  inside: Geometry | null = null;
  /** Bounding box of each wire: left, top, right, bottom. */
  bounds = new Float32Array(0);
  /** For each wire, the taps at its start and at its end. */
  taps: [Tap | null, Tap | null][] = [];
  /** For each part and each of its pins, the first trit of this module the pin is wired to, or -1. */
  pinTrits: Int32Array[] = [];
  /** For each wire, the class that the filters switch. */
  classes: WireClass[] = [];
  /** How many of the wires carry one trit. */
  singles = 0;
  /** Board and schematic only: wires between a small part and the supply. They leave the drawing together with the small parts. */
  stubs: boolean[] = [];
  /** How many trits all nets of the module have together. Null for a cell without nets. */
  readonly trits: number | null;
  /** For each trit, the first trit that is the same wire. */
  roots = new Int32Array(0);
  /** For each part and each of its pins, the direction in which the trits of a bus follow each other. */
  pinOrder: [number, number][][] = [];
  /** Board only: for each lamp, the first trit behind its series resistor, which decides whether it shines; otherwise -1. */
  lampTrits = new Int32Array(0);
  /** A chip on the board: tells how the traces arrive at its legs. */
  legs: ((pin: Pin) => [number, number]) | null = null;
  /** For each pin, the row of its name (see pinRows). */
  readonly pinRows: number[];
  /** Which way the charge goes on wires that several parts drive in turn. */
  currents: Currents | null = null;
  /** For each part: how it connects through or what it holds; null for all others. */
  ways: (Way | null)[] = [];
  /** Places of the numbers on the buses, by zoom step and notation. */
  readonly tags = new Map<string, Tag[]>();
  /** Transistors of a gate or flip-flop. */
  schematic: Schematic | null = null;
  /** When the inside arrived, in page milliseconds. */
  readyAt = 0;
  /** Set once the inside was asked for. */
  asked = false;
  /** The work under way, so that two who ask share it. */
  loading: Promise<void> | null = null;
  /** Why the inside cannot be shown, if so. */
  problem: string | null = null;
  /** The parts and wires inside. For a part that has only a block diagram these are its blocks. */
  readonly cell: CellDto;
  /** Set when the inside is a block diagram that is worked out from the pins. */
  readonly blocks: Blocks | null;

  private other: Kit | null = null;

  /** @param view Shows a real circuit as a block diagram. */
  constructor(
    private readonly real: CellDto,
    outline: Outline,
    view = false,
  ) {
    this.blocks = view ? Blocks.viewOf(real) : Blocks.of(real);
    const cell = this.blocks?.cell ?? real;
    this.cell = cell;
    this.trits = cell.nets?.reduce((sum, net) => sum + net.width, 0) ?? null;
    this.outline = outline;
    this.pinRows = pinRows(outline.pins);
  }

  /** A real circuit that can also be shown as blocks. */
  get hasViews(): boolean {
    return VIEWS.has(this.real.name);
  }

  /** The same part as blocks, or from there as the circuit. */
  get otherView(): Kit {
    if (!this.other) {
      this.other = new Kit(this.real, this.outline, true);
      this.other.legs = this.legs;
      this.other.other = this;
    }
    return this.other;
  }

  /** Something can be seen when zooming in. */
  get opens(): boolean {
    return this.problem === null && (this.blocks !== null || this.cell.kind === 'module' || isSwitching(this.cell));
  }

  get ready(): boolean {
    return this.inside !== null || this.schematic !== null;
  }

  private readonly turned = new Map<string, Schematic>();

  /** The transistors with their wires led to the given pins. Inputs of equal rank may lie in another order than in the outline. */
  schematicFor(pins: readonly Pin[]): Schematic | null {
    const own = this.outline.pins;
    if (!this.schematic || pins.every((pin) => own.some((p) => p.port === pin.port && Math.abs(p.x - pin.x) < 0.05 && Math.abs(p.y - pin.y) < 0.05))) {
      return this.schematic;
    }
    const key = pins.map((pin) => `${pin.port} ${pin.x.toFixed(1)} ${pin.y.toFixed(1)}`).join();
    let schematic = this.turned.get(key);
    if (!schematic) {
      schematic = new Schematic(this.schematic.drawing, { ...this.outline, pins: [...pins] });
      this.turned.set(key, schematic);
    }
    return schematic;
  }
}

/** Loads cell definitions and drawings when the camera comes near them. */
export class Library {
  private readonly kits = new Map<string, Promise<Kit>>();
  private readonly worker: Worker;
  private readonly drawings = new Map<string, Promise<CellLayout>>();
  private readonly waiting = new Map<string, { resolve: (layout: CellLayout) => void; reject: (error: Error) => void }>();

  constructor(
    readonly hash: string,
    private readonly changed: () => void,
  ) {
    this.worker = new Worker(new URL('../layout/layout.worker.ts', import.meta.url), { type: 'module' });
    this.worker.onmessage = (message: MessageEvent<LayoutAnswer>) => {
      if (IN_PAGE && answerWorker(message, ask)) {
        return;
      }
      const { name, layout, error } = message.data;
      const wait = this.waiting.get(name);
      this.waiting.delete(name);
      if (layout) {
        wait?.resolve(layout);
      } else {
        wait?.reject(new Error(error ?? 'No drawing.'));
      }
    };
  }

  close(): void {
    this.worker.terminate();
  }

  kit(name: string): Promise<Kit> {
    let kit = this.kits.get(name);
    if (!kit) {
      kit = Promise.all([cells.cell(name), this.layout(name)]).then(([cell, layout]) => {
        const made = new Kit(cell, layout.outline);
        this.layouts.set(made, layout);
        return made;
      });
      this.kits.set(name, kit);
      kit.catch(() => this.kits.delete(name));
    }
    return kit;
  }

  /** Fetches what is needed to draw the inside. Safe to call in every frame. */
  open(kit: Kit): void {
    if (kit.asked || !kit.opens) {
      return;
    }
    kit.asked = true;
    this.load(kit).then(this.changed, (error: unknown) => {
      kit.problem = error instanceof Error ? error.message : String(error);
      this.changed();
    });
  }

  /** Works out the drawings of a cell and of everything in it ahead of time. */
  prepare(name: string): void {
    this.layout(name).catch(() => undefined);
  }

  load(kit: Kit): Promise<void> {
    kit.asked = true;
    kit.loading ??= this.fetch(kit).catch((error: unknown) => {
      kit.loading = null;
      throw error;
    });
    return kit.loading;
  }

  private async fetch(kit: Kit): Promise<void> {
    const { blocks } = kit;
    if (kit.cell.kind !== 'module' && !blocks) {
      const drawing: TransistorDto = await cells.transistors(kit.cell.name);
      kit.schematic = new Schematic(drawing, kit.outline);
      kit.readyAt = performance.now();
      return;
    }
    const drawn = async (): Promise<Geometry> => blocks?.draw(kit.outline) ?? (kit.legs ? (await this.layout(kit.cell.name)).inside! : this.layouts.get(kit)!.inside!);
    const inside = kit.legs ? seat(kit.cell, await drawn(), kit.outline, PITCH, LEG, kit.legs) : await drawn();
    kit.children = blocks
      ? blocks.blocks.map((block, i) => new Kit(block, inside.nodes[i]!))
      : await Promise.all(kit.cell.instances!.map((instance, i) => (inside.board || inside.sheet ? this.boardPart(instance.cell, inside, inside.nodes[i]!) : this.kit(instance.cell))));
    if (inside.board || inside.sheet) {
      const small = inside.nodes.filter((_, i) => kit.children[i]!.cell.kind === 'passive');
      kit.stubs = supplyStubs(
        inside.wires.map(({ net, points }) => ({ power: classOf(kit.cell.nets![net]!) === 'power', points })),
        small.flatMap((node) => node.pins.map((pin) => [node.x + pin.x, node.y + pin.y])),
      );
      kit.lampTrits = Int32Array.from(kit.cell.instances!, (instance) => lampTrit(kit.cell, instance));
    }
    kit.pinOrder = inside.nodes.map((node) => node.pins.map((pin) => padOrder(inside, { ...pin, x: node.x + pin.x, y: node.y + pin.y })));
    kit.roots = tritRoots(kit.cell) as Int32Array<ArrayBuffer>;
    kit.bounds = boundsOf(inside);
    kit.taps = inside.wires.map((wire, i) => [tapAt(inside, i, wire.points[0]!, wire.points[1]!), tapAt(inside, i, wire.points.at(-2)!, wire.points.at(-1)!)]);
    kit.classes = inside.wires.map((wire) => classOf(kit.cell.nets![wire.net]!));
    kit.singles = inside.wires.filter((wire) => wire.width === 1).length;
    kit.pinTrits = inside.nodes.map((node) =>
      Int32Array.from(node.pins, (pin) => {
        const slice = kit.cell.instances![node.instance]!.connections[pin.port]?.[0];
        return slice ? kit.cell.nets![slice[0]]!.offset + slice[1] : -1;
      }),
    );
    kit.ways = kit.cell.instances!.map((instance, i) => wayOf(kit.cell, instance, kit.children[i]!.cell));
    kit.readyAt = performance.now();
    kit.inside = inside;
  }

  /** The schematic of the board: the same parts and nets as the board, in another drawing. */
  async sheet(board: string): Promise<Kit> {
    const [cell, layout] = await Promise.all([cells.cell(board), this.layout(board + SHEET)]);
    const kit = new Kit(cell, layout.outline);
    this.layouts.set(kit, layout);
    await this.load(kit);
    return kit;
  }

  /** Parts of the board have their own bodies. What is inside a chip is only fetched when somebody looks. */
  private async boardPart(name: string, board: Geometry, node: GeoNode): Promise<Kit> {
    const kit = new Kit(await cells.cell(name), node);
    if (kit.cell.kind === 'module' || kit.blocks) {
      kit.legs = (pin) => padOrder(board, { ...pin, x: node.x + pin.x, y: node.y + pin.y });
    }
    return kit;
  }

  private readonly layouts = new WeakMap<Kit, CellLayout>();

  private layout(name: string): Promise<CellLayout> {
    let drawing = this.drawings.get(name);
    if (!drawing) {
      drawing = new Promise((resolve, reject) => {
        this.waiting.set(name, { resolve, reject });
        this.worker.postMessage({ hash: this.hash, name } satisfies LayoutRequest);
      });
      this.drawings.set(name, drawing);
      drawing.catch(() => this.drawings.delete(name));
    }
    return drawing;
  }
}

const REGISTER: Selector = { select: '', inputs: [], output: '' };

function wayOf(cell: CellDto, instance: InstanceDto, part: CellDto): Way | null {
  const selector = selectorOf(part);
  const ports = selector ? [selector.output] : storedPorts(part);
  if (ports.length === 0) {
    return null;
  }
  const trits = (port: string): TritRun[] => (instance.connections[port] ?? []).map(([net, first, count]): TritRun => [cell.nets![net]!.offset + first, count]);
  const fields = ports.map((port): Field => ({ port, trits: trits(port), width: part.ports.find((p) => p.name === port)!.width })).filter((f) => f.trits.length > 0);
  return { selector: selector ?? REGISTER, select: selector ? (trits(selector.select)[0]?.[0] ?? -1) : -1, fields };
}

/** A lamp hangs on a signal through a resistor; the wire between them has no level of its own in the simulation. */
function lampTrit(cell: CellDto, lamp: InstanceDto): number {
  const anode = lamp.connections['A']?.[0]?.[0];
  if (anode === undefined || !('K' in lamp.connections)) {
    return -1;
  }
  for (const other of cell.instances!) {
    const [a, b] = [other.connections['A']?.[0], other.connections['B']?.[0]];
    if (a && b?.[0] === anode && other !== lamp) {
      return cell.nets![a[0]]!.offset + a[1];
    }
  }
  return cell.nets![anode]!.offset;
}

function boundsOf(g: Geometry): Float32Array<ArrayBuffer> {
  const bounds = new Float32Array(g.wires.length * 4);
  g.wires.forEach((wire, i) => {
    let [left, top, right, bottom] = [Infinity, Infinity, -Infinity, -Infinity];
    for (let k = 0; k < wire.points.length; k += 2) {
      left = Math.min(left, wire.points[k]!);
      right = Math.max(right, wire.points[k]!);
      top = Math.min(top, wire.points[k + 1]!);
      bottom = Math.max(bottom, wire.points[k + 1]!);
    }
    bounds.set([left, top, right, bottom], i * 4);
  });
  return bounds;
}

function tapAt(g: Geometry, self: number, x: number, y: number): Tap | null {
  const wire = g.wires[self]!;
  for (let i = 0; i < g.wires.length; i++) {
    const bus = g.wires[i]!;
    if (i === self || (bus.net !== wire.net && !(bus.bundle && shareTrits(bus, wire))) || bus.width <= wire.width) {
      continue;
    }
    const p = bus.points;
    for (let k = 2; k < p.length; k += 2) {
      const dx = Math.sign(p[k]! - p[k - 2]!);
      const dy = Math.sign(p[k + 1]! - p[k - 1]!);
      const on =
        dx !== 0
          ? Math.abs(y - p[k - 1]!) < 0.01 && (x - p[k - 2]!) * dx > -0.01 && (p[k]! - x) * dx > -0.01
          : Math.abs(x - p[k - 2]!) < 0.01 && (y - p[k - 1]!) * dy > -0.01 && (p[k + 1]! - y) * dy > -0.01;
      // At its own ends the bus and the wire share a pin; there is nothing to tap.
      const atEnd = (Math.abs(x - p[0]!) < 0.01 && Math.abs(y - p[1]!) < 0.01) || (Math.abs(x - p.at(-2)!) < 0.01 && Math.abs(y - p.at(-1)!) < 0.01);
      if (on && (!atEnd || p.length > 2)) {
        const turn = strandOrder(p);
        return atEnd && isPin(g, x, y) ? null : { bus: i, nx: -dy * turn, ny: dx * turn };
      }
    }
  }
  return null;
}

const isPin = (g: Geometry, x: number, y: number): boolean =>
  g.ports.some((p) => Math.abs(p.x - x) < 0.01 && Math.abs(p.y - y) < 0.01) ||
  g.nodes.some((n) => n.pins.some((p) => Math.abs(n.x + p.x - x) < 0.01 && Math.abs(n.y + p.y - y) < 0.01)) ||
  g.bars.some((b) => x >= b.x - 0.01 && x <= b.x + b.w + 0.01 && y >= b.y - 0.01 && y <= b.y + b.h + 0.01);
