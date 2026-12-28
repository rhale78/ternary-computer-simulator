import type { NumberFormat } from '../../design/number';
import type { Box, Wheel } from '../../design/pan';
import type { ScrollPane } from '../../design/ScrollBars';
import type { DesignDto } from '../../net/protocol';
import { Renderer, type Look, type Sight, type Spot } from '../draw/renderer';
import { Camera, type Rect, type View } from './camera';
import { DEFAULT_FILTERS, type Filters } from './filters';
import { Library } from './library';
import { LiveLevels } from './live';
import { Part } from './part';
import { range } from '../layout/netlist';
import { cardFor, pick } from './pick';
import { NetTrace } from './trace';

const VISITS = 60;
/** Height of the path that lies over the top of the canvas. */
const TOP = 30;
/** The board gets this long for itself before the drawings of the processor are prepared. */
const WARM_UP = 1500;
/** The sheet about the selection: beside the drawing, or below it where that is too narrow. Same numbers as in explorer.css. */
const SHEET_WIDTH = 316;
const SHEET_SHARE = 0.46;
const NARROW = 640;
/** The schematic of the board has names everywhere. In a window that is narrower than this it begins at its left instead of getting smaller. */
const READABLE = 1080;
/** Air around a part, as a share of its size, that the scroll bars still count to it. */
const EDGE = 0.02;
/** The picture must not move away between the two clicks of a double-click. */
const DOUBLE_CLICK = 320;

/** What the page around the canvas shows. */
export interface Place {
  /** Innermost open part around the middle of the canvas. */
  at: Part | null;
  hover: Spot | null;
  selection: Spot | null;
  canBack: boolean;
  canForward: boolean;
  problem: string | null;
  /** The top level is drawn as a schematic instead of as a board. */
  sheet: boolean;
  /** The board can be seen. */
  ready: boolean;
}

/** Owns the canvas: draws when something changed, moves the camera, and knows what lies under the pointer. */
export class Stage {
  readonly camera = new Camera();
  readonly library: Library;
  root: Part | null = null;
  filters: Filters = DEFAULT_FILTERS;
  critical: ReadonlySet<string> | null = null;
  pace = 1;
  format: NumberFormat = 'decimal';
  /** What the mouse wheel does. */
  wheel: Wheel = 'zoom';
  /** Set while the machine stands still: when its last step came. */
  stoodAt: number | null = null;
  /** Where the pointer is on the canvas, and who wants to know when it moves. */
  pointer: readonly [number, number] = [0, 0];
  pointed: (() => void) | null = null;
  private readonly calm = matchMedia('(prefers-reduced-motion: reduce)');
  place: Place = { at: null, hover: null, selection: null, canBack: false, canForward: false, problem: null, sheet: false, ready: false };
  /** Frames per second over the last second of animation, for the tests and the curious. */
  fps = 0;
  objects = 0;

  /** People switch this in their system while the page is open, so it is asked for each time. */
  get reduced(): boolean {
    return this.calm.matches;
  }

  private readonly renderer: Renderer;
  private readonly live: LiveLevels;
  private readonly listeners = new Set<() => void>();
  private frame = 0;
  /** The part that the camera was sent to, while nobody has moved the picture by hand. */
  private framed: { part: Part; inside: boolean; all?: boolean } | null = null;
  /** Counts what the user asked for, so that a place that took long to load does not pull the picture away later. */
  private wish = 0;
  private closed = false;
  /** The latest visit that was asked for. It is over when `wish` has moved on. */
  private bound: { wish: number; path: string; inside: boolean } | null = null;
  private settle = 0;
  private later = 0;
  private readonly times: number[] = [];
  private readonly back: View[] = [];
  private readonly forward: View[] = [];

  constructor(
    readonly canvas: HTMLCanvasElement,
    readonly design: DesignDto,
  ) {
    this.library = new Library(design.hash, () => this.redraw());
    this.live = new LiveLevels(() => this.redraw());
    this.renderer = new Renderer(canvas, this.library);
    this.critical = withParents(design.criticalPath);
    this.camera.top = TOP;
    this.calm.addEventListener('change', this.recalm);
    void this.open();
  }

  /** An arrow function, so that it can be handed to React as it is. */
  readonly subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };

  close(): void {
    this.closed = true;
    cancelAnimationFrame(this.frame);
    clearTimeout(this.settle);
    clearTimeout(this.later);
    this.calm.removeEventListener('change', this.recalm);
    this.live.close();
    this.library.close();
  }

  resize(width: number, height: number): void {
    const dpr = devicePixelRatio;
    this.canvas.width = Math.max(1, Math.round(width * dpr));
    this.canvas.height = Math.max(1, Math.round(height * dpr));
    this.camera.width = Math.max(1, width);
    this.camera.height = Math.max(1, height);
    this.cover();
    this.limits();
    // What was fitted to the old size is fitted to the new one, unless somebody moved the picture since.
    if (this.framed) {
      this.camera.jump(this.frameOf(this.framed.part, this.framed.inside, this.framed.all));
    }
    this.draw();
  }

  private readonly recalm = (): void => this.redraw();

  redraw(): void {
    if (this.frame === 0 && !this.closed) {
      this.frame = requestAnimationFrame(() => {
        this.frame = 0;
        this.draw();
      });
    }
  }

  /**
   * The place to come back to: where the view is going, what it is fitted to, or else the part it is in. The part alone is not
   * enough, because the view is only in a part when its inside has been drawn.
   */
  get destination(): { path: string; inside: boolean } | null {
    if (this.bound?.wish === this.wish) {
      return { path: this.bound.path, inside: this.bound.inside };
    }
    if (this.framed) {
      return { path: this.framed.part.path, inside: this.framed.inside };
    }
    return this.place.at && { path: this.place.at.path, inside: true };
  }

  // -- Movement -------------------------------------------------------------------------------------------------------

  /**
   * Shows a part among its neighbours, or its inside. Loads everything on the way, and meanwhile waits in front of what
   * is still being drawn. Returns null when somebody went elsewhere before it arrived.
   */
  async visit(path: string, inside: boolean, animate = true, arriving?: (part: Part) => void): Promise<Part | null> {
    const wish = ++this.wish;
    this.bound = { wish, path, inside };
    let waited = false;
    const part = await this.find(path, (door) => {
      if (wish === this.wish && !this.closed) {
        if (!waited) {
          this.remember();
        }
        waited = true;
        this.framed = null;
        this.camera.fly(this.frameOf(door, true), performance.now(), this.reduced || !animate);
        this.redraw();
      }
    });
    if (wish !== this.wish || this.closed) {
      return null;
    }
    if (part) {
      arriving?.(part);
      this.flyTo(part, inside, animate, !waited);
    }
    return part;
  }

  /** Walks down a path and loads each level. Returns the deepest part that exists. `waiting` hears of each part that has to be drawn first. */
  async find(path: string, waiting?: (door: Part) => void): Promise<Part | null> {
    await this.ready;
    let part = this.root;
    if (!part || path === '') {
      return part;
    }
    for (const name of path.split('/')) {
      if (!part.kit.inside) {
        waiting?.(part);
        await this.library.load(part.kit);
      }
      let index: number = part.kit.cell.instances?.findIndex((i) => i.name === name) ?? -1;
      if (index < 0) {
        part = await this.circuitOf(part);
        index = part.kit.cell.instances?.findIndex((i) => i.name === name) ?? -1;
      }
      if (index < 0) {
        break;
      }
      part = part.child(index);
    }
    return part;
  }

  zoom(amount: number, px: number, py: number, smooth: boolean): void {
    if (!this.camera.moving) {
      this.remember();
    }
    this.wish++;
    clearTimeout(this.later);
    this.framed = null;
    this.camera.zoom(amount, px, py, smooth && !this.reduced);
    this.redraw();
  }

  pan(dx: number, dy: number): void {
    this.wish++;
    clearTimeout(this.later);
    this.framed = null;
    this.camera.pan(dx, dy);
    this.redraw();
  }

  private readonly watchers = new Set<() => void>();

  /** For the scroll bars. They lead over the open part; its surroundings belong to them only while they are in sight. */
  readonly pane: ScrollPane = {
    seen: () => (this.root?.kit.inside ? this.seen() : null),
    all: () => {
      const part = this.place.at ?? this.root!;
      const { x, y, w, h } = part.kit.inside ? part.innerRect(part.worldRect()) : part.worldRect();
      return { x: x - w * EDGE, y: y - h * EDGE, width: w * (1 + 2 * EDGE), height: h * (1 + 2 * EDGE) };
    },
    to: (x, y) => {
      const now = this.seen();
      this.pan((now.x - x) * this.camera.view.scale, (now.y - y) * this.camera.view.scale);
    },
    watch: (moved) => {
      this.watchers.add(moved);
      return () => this.watchers.delete(moved);
    },
  };

  private seen(): Box {
    const { x, y, w, h } = this.free;
    const { scale } = this.camera.view;
    const [left, top] = this.camera.toWorld(x, y);
    return { x: left, y: top, width: w / scale, height: h / scale };
  }

  /** Zooms toward the middle of what can be seen. */
  zoomMiddle(factor: number): void {
    const { x, y, w, h } = this.free;
    this.zoom(Math.log(factor), x + w / 2, y + h / 2, true);
  }

  /** Shows all of the open part, also of a schematic that began at a corner. */
  whole(): void {
    const part = this.place.at;
    if (part && part === this.roots.sheet) {
      this.move(this.frameOf(part, true, true));
      this.framed = { part, inside: true, all: true };
    } else if (part) {
      this.flyTo(part, true);
    }
  }

  /** Where a part lies on the canvas, in CSS pixels, once the camera stands still. */
  onScreen(part: Part): Rect {
    const { x, y, w, h } = part.worldRect();
    const { goal, width, height } = this.camera;
    return { x: (x - goal.x) * goal.scale + width / 2, y: (y - goal.y) * goal.scale + height / 2, w: w * goal.scale, h: h * goal.scale };
  }

  /** Makes sure that a part can be seen, at a size where it can be recognised. */
  reveal(part: Part): void {
    const box = this.onScreen(part);
    if (box.w > this.free.w * 0.95 || box.h > this.free.h * 0.95 || box.w < 14) {
      this.flyTo(part, false);
    } else {
      this.uncover(part);
    }
  }

  /** Changes between the circuit of a part and its block diagram. The camera stays where it is. */
  turn(part: Part): Part {
    const { parent, index, kit } = part;
    if (!parent || !kit.hasViews) {
      return part;
    }
    parent.kit.children[index] = kit.otherView;
    parent.children[index] = undefined;
    const turned = parent.child(index);
    this.update({ at: turned, hover: null, selection: null });
    this.redraw();
    return turned;
  }

  /** The circuit of a part, for whoever names a part or wire in it. Its other view does not have them. */
  private async circuitOf(part: Part): Promise<Part> {
    if (!part.kit.hasViews || !part.kit.blocks) {
      return part;
    }
    const circuit = this.turn(part);
    await this.library.load(circuit.kit);
    return circuit;
  }

  /** Moves the picture only as far as needed to bring a part out from under the sheet or the border. */
  private uncover(part: Part): void {
    const box = this.onScreen(part);
    const { goal } = this.camera;
    const { x, y, w, h } = this.free;
    const margin = Math.max(0, Math.min(40, (w - box.w) / 2, (h - box.h) / 2));
    if (box.w > w || box.h > h) {
      return;
    }
    const dx = Math.max(0, box.x + box.w + margin - (x + w)) || Math.min(0, box.x - margin - x);
    const dy = Math.max(0, box.y + box.h + margin - (y + h)) || Math.min(0, box.y - margin - y);
    if (dx !== 0 || dy !== 0) {
      this.move({ x: goal.x + dx / goal.scale, y: goal.y + dy / goal.scale, scale: goal.scale });
    }
  }

  /** The part of the canvas that nothing covers. */
  private get free(): Rect {
    const { width, height, inset, top, bottom } = this.camera;
    return { x: 0, y: top, w: width - inset, h: height - top - bottom };
  }

  private cover(): void {
    const open = this.place.selection !== null;
    const beside = this.camera.width >= NARROW;
    this.camera.inset = open && beside ? SHEET_WIDTH : 0;
    this.camera.bottom = open && !beside ? this.camera.height * SHEET_SHARE : 0;
  }

  flyTo(part: Part, inside: boolean, animate = true, remember = true): void {
    this.move(this.frameOf(part, inside), animate, remember);
    const framed = { part, inside };
    this.framed = framed;
    if (inside && part.kit.opens && !part.kit.ready) {
      // Only the drawing itself tells where in the box the interesting part lies.
      this.library.load(part.kit).then(
        () => {
          if (this.framed === framed && !this.closed) {
            this.camera.fly(this.frameOf(part, inside), performance.now(), this.reduced || !animate);
            this.redraw();
          }
        },
        () => undefined,
      );
    }
  }

  private frameOf(part: Part, inside: boolean, all = false): View {
    const box = part.worldRect();
    if (part === this.roots.sheet && !all) {
      return this.camera.begin(part.innerRect(box), 0.96, READABLE / box.w);
    }
    return this.camera.fit(inside ? part.innerRect(box) : box, part.parent === null ? 0.96 : inside ? 0.94 : 0.3);
  }

  move(to: View, animate = true, remember = true): void {
    this.wish++;
    clearTimeout(this.later);
    this.framed = null;
    const { goal } = this.camera;
    if (remember && (Math.abs(Math.log(goal.scale / to.scale)) > 0.01 || Math.hypot(goal.x - to.x, goal.y - to.y) * to.scale > 2)) {
      this.remember();
    }
    this.camera.fly(to, performance.now(), this.reduced || !animate);
    this.redraw();
  }

  /** Puts the present view on the list of visited places. */
  remember(): void {
    // In the middle of a flight the place is where it goes, not the point it happens to be at.
    const view = this.camera.goal;
    const last = this.back.at(-1);
    if (!last || Math.abs(Math.log(last.scale / view.scale)) > 0.1 || Math.abs(last.x - view.x) * view.scale > 20 || Math.abs(last.y - view.y) * view.scale > 20) {
      this.back.push(view);
      if (this.back.length > VISITS) {
        this.back.shift();
      }
    }
    this.forward.length = 0;
    this.update({ canBack: this.back.length > 0, canForward: false });
  }

  goBack(): void {
    this.travel(this.back, this.forward);
  }

  goForward(): void {
    this.travel(this.forward, this.back);
  }

  home(animate = true): void {
    if (this.root?.kit.inside) {
      this.flyTo(this.root, true, animate);
    }
  }

  /** The part around the present one, or the whole board. */
  up(): void {
    const at = this.place.at;
    const { scale } = this.camera.goal;
    if (!at || at.parent === null) {
      this.select(null);
      this.home();
      return;
    }
    // First step back to see the whole part, then leave it.
    if (scale > this.frameOf(at, true).scale * 1.15) {
      this.flyTo(at, true);
    } else {
      // The part that was left stays marked, so that the arrow keys continue from there.
      this.select({ kind: 'part', part: at });
      this.flyTo(at.parent, true);
    }
  }

  // -- Pointing -------------------------------------------------------------------------------------------------------

  at(px: number, py: number): Spot | null {
    return this.root?.kit.inside ? pick(this.renderer, px, py) : null;
  }

  /** Without a place the pointer has left the drawing. `rests` tells that a mouse stays there, whatever the picture does. */
  hover(under: Spot | null, at?: readonly [number, number], rests = false): void {
    const spot = cardFor(under);
    if (at) {
      this.pointer = at;
    }
    this.rests = rests;
    if (!sameSpot(spot, this.place.hover)) {
      this.update({ hover: spot });
      this.redraw();
    } else {
      this.pointed?.();
    }
  }

  /** Whether a mouse lies on the drawing, and which piece of it was drawn last. */
  private rests = false;
  private shown: View = { x: 0, y: 0, scale: 0 };
  private slid = false;

  /** When the picture moves away under the pointer, the card about the old wire goes; at rest the new wire is asked for. */
  private follow(): void {
    const { x, y, scale } = this.camera.view;
    const { shown, rests } = this;
    if (shown.x !== x || shown.y !== y || shown.scale !== scale) {
      this.shown = { x, y, scale };
      this.slid = true;
      if (this.place.hover) {
        this.hover(null, undefined, rests);
      }
      // One more frame tells whether this was all.
      this.redraw();
    } else if (this.slid) {
      this.slid = false;
      if (rests) {
        this.hover(this.at(...this.pointer), undefined, true);
      }
    }
  }

  /** Points at the next wire of the open part, for people who use the keyboard. */
  nextWire(by: 1 | -1): void {
    const { hover, at } = this.place;
    const part = hover?.kind === 'net' && this.sights.some((s) => s.part === hover.at) ? hover.at : at;
    const s = this.sights.find((sight) => sight.part === part);
    const wires = part?.kit.inside?.wires;
    if (!part || !s || !wires) {
      return;
    }
    let i = hover?.kind === 'net' && hover.at === part ? hover.wire : by > 0 ? -1 : wires.length;
    for (let tries = 0; tries < wires.length; tries++) {
      i = (i + by + wires.length) % wires.length;
      const { points: p, trits } = wires[i]!;
      const half = Math.floor(p.length / 4) * 2;
      const [x, y] = [s.x + ((p[half - 2]! + p[half]!) / 2) * s.k, s.y + ((p[half - 1]! + p[half + 1]!) / 2) * s.k];
      if (x > 0 && y > 0 && x < this.camera.width && y < this.camera.height && this.filters[part.kit.classes[i]!]) {
        this.hover({ kind: 'net', at: part, wire: i, trace: NetTrace.from(part, trits.flatMap(([first, count]) => range(first, count))) }, [x, y]);
        return;
      }
    }
  }

  /** Selects a whole net of a module, unless the user has selected something else in the meantime. */
  async showNet(path: string, index: number): Promise<void> {
    const before = this.place.selection;
    const found = await this.find(path);
    const owner = found && (await this.circuitOf(found));
    if (owner && !owner.kit.inside) {
      // Without its inside the module does not know yet which trits are one wire.
      await this.library.load(owner.kit);
    }
    const net = owner?.path === path ? owner.kit.cell.nets?.[index] : undefined;
    // Going back to the circuit has cleared the selection.
    if (owner && net && this.place.selection === (owner === found ? before : null)) {
      this.selectNet(owner, Array.from({ length: net.width }, (_, i) => net.offset + i));
    }
  }

  /** Selects the wire that carries some trits of a module. */
  selectNet(at: Part, trits: Iterable<number>): void {
    this.select({ kind: 'net', at, wire: -1, trace: NetTrace.from(at, trits) });
  }

  select(spot: Spot | null): void {
    this.update({ selection: spot });
    this.cover();
    clearTimeout(this.later);
    if (spot?.kind === 'part') {
      this.later = window.setTimeout(() => this.closed || this.uncover(spot.part), DOUBLE_CLICK);
    }
    this.redraw();
  }

  /** The parts that are open on screen, outermost first. */
  get sights(): readonly Sight[] {
    return this.renderer.sights.slice(0, this.renderer.count);
  }

  // -- Inside ---------------------------------------------------------------------------------------------------------

  private opened: () => void = () => undefined;
  private readonly ready: Promise<void> = new Promise((resolve) => {
    this.opened = resolve;
  });

  private async open(): Promise<void> {
    try {
      const kit = await this.library.kit(this.design.top);
      await this.library.load(kit);
      if (this.closed) {
        return;
      }
      this.root = new Part(null, 0, kit, null);
      this.limits();
      this.framed = { part: this.root, inside: true };
      this.camera.jump(this.frameOf(this.root, true));
      this.opened();
      this.update({ ready: true });
      this.redraw();
      // Most people look into the processor first, and its drawing takes some seconds when it is not in the cache yet.
      const cpu = kit.cell.instances?.find((i) => i.name === this.design.cpu.split('/')[0]);
      if (cpu) {
        setTimeout(() => this.closed || this.library.prepare(cpu.cell), WARM_UP);
      }
    } catch (error) {
      this.update({ problem: error instanceof Error ? error.message : String(error) });
    }
  }

  private readonly roots: { board: Part | null; sheet: Part | null } = { board: null, sheet: null };

  /** Changes between the picture of the board and its schematic. The same part stays selected and in view. */
  async showSheet(sheet: boolean): Promise<void> {
    await this.ready;
    if (sheet === this.place.sheet) {
      return;
    }
    const wish = ++this.wish;
    try {
      this.roots.board ??= this.root;
      if (sheet && !this.roots.sheet) {
        this.roots.sheet = new Part(null, 0, await this.library.sheet(this.design.top), null);
      }
    } catch (error) {
      this.update({ problem: error instanceof Error ? error.message : String(error) });
      return;
    }
    if (wish !== this.wish || this.closed) {
      return;
    }
    const { at, selection } = this.place;
    this.root = sheet ? this.roots.sheet : this.roots.board;
    // Visited places are positions in the other drawing.
    this.back.length = 0;
    this.forward.length = 0;
    this.update({ sheet, at: this.root, hover: null, selection: null, canBack: false, canForward: false });
    this.cover();
    this.limits();
    this.flyTo(this.root!, true, false, false);
    const path = at?.path ?? '';
    if (path !== '') {
      await this.visit(path, true, false);
    }
    if (selection?.kind === 'part') {
      const part = await this.find(selection.part.path);
      if (part?.path === selection.part.path && this.place.sheet === sheet && this.place.selection === null) {
        this.select({ kind: 'part', part });
      }
    } else if (selection?.kind === 'net') {
      if (this.place.sheet === sheet && this.place.selection === null) {
        await this.showNet(selection.trace.owner.path, selection.trace.net);
      }
    }
  }

  private limits(): void {
    if (this.root?.kit.inside) {
      const world: Rect = this.root.worldRect();
      this.camera.world = world;
      this.camera.minScale = Math.min(this.camera.width / world.w, this.camera.height / world.h) * 0.5;
    }
  }

  private travel(from: View[], to: View[]): void {
    const view = from.pop();
    if (view) {
      this.wish++;
      this.framed = null;
      to.push(this.camera.goal);
      this.camera.fly(view, performance.now(), this.reduced);
      this.update({ canBack: this.back.length > 0, canForward: this.forward.length > 0 });
      this.redraw();
    }
  }

  private draw(): void {
    if (this.closed || !this.root) {
      return;
    }
    const now = performance.now();
    const moving = this.camera.tick(now);
    const look: Look = {
      filters: this.filters,
      now,
      pace: this.pace,
      reduced: this.reduced,
      format: this.format,
      stoodAt: this.stoodAt,
      hover: this.place.hover,
      selection: this.place.selection,
      critical: this.critical,
    };
    this.renderer.draw(this.root, this.camera, look);
    this.objects = this.renderer.objects;
    this.live.follow(this.renderer.sights, this.renderer.count, now);
    this.locate();
    this.follow();
    this.measure(now);
    this.watchers.forEach((moved) => moved());
    clearTimeout(this.settle);
    if (moving || this.renderer.alive) {
      this.redraw();
    } else {
      // One more, sharper picture once everything is still; it also lets go of parts that left the screen.
      this.settle = window.setTimeout(() => this.live.follow(this.renderer.sights, this.renderer.count, performance.now()), 1300);
    }
  }

  private locate(): void {
    let at: Part = this.root!;
    const { width, height } = this.camera;
    for (let i = 0; i < this.renderer.count; i++) {
      const s = this.renderer.sights[i]!;
      const holdsMiddle = s.x < width / 2 && s.x + s.w > width / 2 && s.y < height / 2 && s.y + s.h > height / 2;
      if (holdsMiddle && s.alpha > 0.6 && (s.w > width * 0.55 || s.h > height * 0.55)) {
        at = s.part;
      }
    }
    if (at !== this.place.at) {
      this.update({ at });
    }
  }

  private measure(now: number): void {
    this.times.push(now);
    while (this.times.length > 0 && now - this.times[0]! > 1000) {
      this.times.shift();
    }
    this.fps = this.times.length;
  }

  private update(change: Partial<Place>): void {
    this.place = { ...this.place, ...change };
    this.listeners.forEach((listener) => listener());
  }
}

function sameSpot(a: Spot | null, b: Spot | null): boolean {
  if (a === null || b === null) {
    return a === b;
  }
  if (a.pin?.port !== b.pin?.port || a.pin?.part !== b.pin?.part) {
    return false;
  }
  if (a.pin) {
    return a.kind === b.kind;
  }
  return a.kind === 'part' ? b.kind === 'part' && a.part === b.part && a.node === b.node : b.kind === 'net' && a.at === b.at && a.wire === b.wire && a.wire >= 0;
}

/** A set of paths together with everything that contains them. */
export function withParents(paths: readonly string[]): ReadonlySet<string> {
  const all = new Set<string>();
  for (const path of paths) {
    for (let end = path.length; end > 0; end = path.lastIndexOf('/', end - 1)) {
      all.add(path.slice(0, end));
    }
  }
  return all;
}
