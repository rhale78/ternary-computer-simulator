import { turned, type Wheel } from '../../design/pan';
import type { ScrollPane } from '../../design/ScrollBars';
import { Camera, type View } from '../../explorer/scene/camera';
import { JOINT, partOf, type Circuit, type End } from '../model/circuit';
import { addPart, connect, freePlace, joinTouching, movePiece, moveParts, preview, snap, type Target } from '../model/edit';
import { boundsOf, boxOf, nearest, overlaps, pinPoint, STEP, type Box, type Spot } from '../model/geometry';
import { INPUTS, isInstrument, OUTPUTS, shortName, type Pin } from '../model/library';
import { Netlist } from '../model/nets';
import type { Bench } from '../work/bench';
import { advanced, pressed } from './controls';
import { handlesOf, nameIsLeft, NO_MARKS, Painter, pinWords, type Marks } from './painter';

const MIN_SCALE = 0.2;
const MAX_SCALE = 5;
/** Pixels that count as a shaky click, not as pulling. */
const STILL = 4;

type Hand =
  | { does: 'nothing' }
  | { does: 'pan'; x: number; y: number }
  | { does: 'pinch'; gap: number; x: number; y: number }
  | { does: 'press'; part: number; value: number }
  | { does: 'move'; ids: ReadonlySet<number>; from: Spot; original: Circuit; moved: boolean; click: (() => void) | null }
  | { does: 'piece'; wire: number; piece: number; flat: boolean; from: Spot }
  | { does: 'frame'; from: Spot; add: boolean }
  /** A press on a wire that becomes a branch when it is pulled. */
  | { does: 'maybeBranch'; wire: number; from: Spot; add: boolean };

interface Drawing {
  from: Target;
  corners: [number, number][];
  to: Target | null;
  /** Where the preview was computed for. */
  key: string;
  /** The button is still down since the wire began. */
  pulling: boolean;
}

export type Place = { kind: 'pin'; end: End; pin: Pin } | { kind: 'part'; part: number } | { kind: 'wire'; wire: number; at: Spot } | { kind: 'empty' };

/** The canvas of the bench: moves the view and turns pointer and keys into changes of the circuit. */
export class Stage {
  readonly camera = new Camera();
  marks: Marks = NO_MARKS;
  /** A part type picked from the palette that is waiting for a place. */
  carrying: string | null = null;
  readonly reduced = matchMedia('(prefers-reduced-motion: reduce)').matches;
  /** What the mouse wheel does. */
  wheelDoes: Wheel = 'zoom';
  /** Called after every painted frame, for what lies above the canvas. */
  onFrame: () => void = () => undefined;
  /** Called when something else is under the pointer or in the hand. */
  onHand: () => void = () => undefined;

  /** Called when the selected part shall get a name. */
  onRename: () => void = () => undefined;

  private readonly painter: Painter;
  private readonly stops: (() => void)[] = [];
  private frame = 0;
  private closed = false;
  private last = 0;
  private hand: Hand = { does: 'nothing' };
  private drawing: Drawing | null = null;
  private spaceDown = false;
  private readonly pointers = new Map<number, Spot>();
  private pointer: Spot = { x: 0, y: 0 };
  private started: Spot = { x: 0, y: 0 };
  private known: Circuit;
  /** The view that showed everything. As long as nobody moves it, it goes on showing everything when the size changes. */
  private whole: View | null = null;

  constructor(
    readonly canvas: HTMLCanvasElement,
    readonly bench: Bench,
  ) {
    this.painter = new Painter(canvas, bench, this.reduced);
    this.camera.world = { x: -20000, y: -20000, w: 40000, h: 40000 };
    this.camera.minScale = MIN_SCALE;
    this.known = bench.circuit;
    this.stops.push(
      bench.onPaint(() => {
        this.letGo();
        this.redraw();
      }),
    );
    const on = <K extends keyof HTMLElementEventMap>(type: K, act: (event: HTMLElementEventMap[K]) => void, options?: AddEventListenerOptions): void => {
      canvas.addEventListener(type, act, options);
      this.stops.push(() => canvas.removeEventListener(type, act, options));
    };
    on('pointerdown', (event) => this.down(event));
    on('pointermove', (event) => this.move(event));
    on('pointerup', (event) => this.up(event));
    on('pointercancel', () => this.cancel());
    on('pointerleave', () => this.mark({ overPart: null, overWire: null, overPin: null }));
    on('wheel', (event) => this.wheel(event), { passive: false });
    on('contextmenu', (event) => event.preventDefault());
    on('dblclick', () => {
      const part = bench.chosen;
      if (part && this.marks.overPart === part.id && pressed(bench.library, part, bench.sim.input(part.id), this.pointer.x, this.pointer.y) === null) {
        this.onRename();
      }
    });
    on('keydown', (event) => this.key(event));
    on('keyup', (event) => {
      if (event.key === ' ') {
        this.spaceDown = false;
        this.releaseButton();
      }
    });
    on('blur', () => {
      this.spaceDown = false;
      this.releaseButton();
    });
  }

  close(): void {
    this.closed = true;
    cancelAnimationFrame(this.frame);
    this.stops.forEach((stop) => stop());
  }

  resize(width: number, height: number): void {
    const again = this.camera.width <= 1 || this.camera.goal === this.whole;
    this.canvas.width = Math.max(1, Math.round(width * devicePixelRatio));
    this.canvas.height = Math.max(1, Math.round(height * devicePixelRatio));
    this.camera.width = Math.max(1, width);
    this.camera.height = Math.max(1, height);
    if (again) {
      this.fit(false);
    }
    this.paint();
  }

  redraw(): void {
    if (this.frame === 0 && !this.closed) {
      this.frame = requestAnimationFrame(() => {
        this.frame = 0;
        this.paint();
      });
    }
  }

  private paint(): void {
    if (this.closed) {
      return;
    }
    const now = performance.now();
    const moving = this.camera.tick(now);
    if (this.bench.moving) {
      this.bench.tick(this.last === 0 ? 0 : (now - this.last) / 1000);
      this.last = now;
    } else {
      this.last = 0;
    }
    this.painter.draw(this.camera, this.marks, now);
    this.onFrame();
    this.watchers.forEach((moved) => moved());
    if (moving || this.painter.alive || this.bench.moving) {
      this.redraw();
    }
  }

  /** The circuit may change while something is in the hand, by a key or a button of a panel. What is gone cannot be held. */
  private letGo(): void {
    const { circuit } = this.bench;
    if (circuit === this.known) {
      return;
    }
    this.known = circuit;
    const { hand, drawing, marks } = this;
    const lost = (end: End): boolean => {
      const part = partOf(circuit, end.part);
      return !part || !this.bench.library.pin(part, end.pin);
    };
    const from = drawing?.from;
    if (
      hand.does === 'move' ||
      hand.does === 'piece' ||
      hand.does === 'maybeBranch' ||
      (from && (from.kind === 'pin' ? lost(from.end) : !circuit.wires.some((wire) => wire.id === from.wire && nearest(wire.points, from.x, from.y).gap === 0))) ||
      (marks.cursor && lost(marks.cursor))
    ) {
      this.cancel();
      return;
    }
    this.marks = { ...marks, overPin: marks.overPin && lost(marks.overPin) ? null : marks.overPin };
    if (drawing) {
      drawing.key = '';
    }
  }

  /** Moves the view just far enough to show a place that the keyboard went to. */
  private reveal({ x, y, w, h }: Box): void {
    const { camera } = this;
    const { goal } = camera;
    const room = 50;
    const push = (from: number, to: number, size: number, middle: number): number => {
      const half = size / 2 / goal.scale;
      const edge = Math.min(room / goal.scale, half / 2);
      return to + edge > middle + half ? to + edge - half : from - edge < middle - half ? from - edge + half : middle;
    };
    const next = { x: push(x, x + w, camera.width, goal.x), y: push(y, y + h, camera.height, goal.y), scale: goal.scale };
    if (next.x !== goal.x || next.y !== goal.y) {
      camera.fly(next, performance.now(), this.reduced);
      this.redraw();
    }
  }

  // -- View -----------------------------------------------------------------------------------------------------------

  toScreen(spot: Spot): Spot {
    const { x, y, scale } = this.camera.view;
    return { x: this.camera.width / 2 + (spot.x - x) * scale, y: this.camera.height / 2 + (spot.y - y) * scale };
  }

  private world(event: { clientX: number; clientY: number }): Spot {
    const box = this.canvas.getBoundingClientRect();
    const [x, y] = this.camera.toWorld(event.clientX - box.left, event.clientY - box.top);
    return { x, y };
  }

  private readonly watchers = new Set<() => void>();

  /** For the scroll bars: they lead over the parts, and as far beside them as somebody has moved. */
  readonly pane: ScrollPane = {
    seen: () => {
      const { view, width, height } = this.camera;
      return { x: view.x - width / 2 / view.scale, y: view.y - height / 2 / view.scale, width: width / view.scale, height: height / view.scale };
    },
    all: () => {
      const { x, y, w, h } = this.extent();
      return { x, y, width: w, height: h };
    },
    to: (x, y) => {
      const { view, width, height } = this.camera;
      this.camera.pan((view.x - width / 2 / view.scale - x) * view.scale, (view.y - height / 2 / view.scale - y) * view.scale);
      this.redraw();
    },
    watch: (moved) => {
      this.watchers.add(moved);
      return () => this.watchers.delete(moved);
    },
  };

  /** The room that parts take with their names, all of them or some. */
  private extent(some?: ReadonlySet<number>): Box {
    const { library, circuit } = this.bench;
    const box = boundsOf(library, circuit, some) ?? { x: 0, y: 0, w: 400, h: 200 };
    let [left, right] = [box.x - 20, box.x + box.w + 20];
    for (const part of circuit.parts) {
      if (isInstrument(part.type) && part.type !== 'text' && (!some || some.has(part.id))) {
        const name = part.name.length * 9 + 20;
        if (nameIsLeft(part)) {
          left = Math.min(left, part.x - name);
        } else {
          right = Math.max(right, part.x + library.shape(part).w + name);
        }
      }
    }
    return { x: left, y: box.y - 30, w: right - left, h: box.h + 70 };
  }

  /** Shows everything, or the selection. Small circuits are not blown up. */
  fit(animate = true): void {
    const { camera } = this;
    const { circuit, selection } = this.bench;
    const some = selection.parts.size > 1 ? selection.parts : undefined;
    const goal = camera.fit(this.extent(some), 1);
    const to = { ...goal, scale: Math.min(1.5, goal.scale) };
    this.whole = some || circuit.parts.length === 0 ? null : to;
    camera.fly(to, performance.now(), this.reduced || !animate);
    this.redraw();
  }

  zoom(factor: number, px = this.camera.width / 2, py = this.camera.height / 2, smooth = true): void {
    const { scale } = this.camera.goal;
    const wanted = Math.min(MAX_SCALE, Math.max(MIN_SCALE, scale * factor));
    this.camera.zoom(Math.log(wanted / scale), px, py, smooth && !this.reduced);
    this.redraw();
  }

  private wheel(event: WheelEvent): void {
    event.preventDefault();
    const box = this.canvas.getBoundingClientRect();
    const way = turned(event, this.wheelDoes, box.height);
    if ('zoom' in way) {
      this.zoom(Math.exp(Math.max(-0.5, Math.min(0.5, way.zoom))), event.clientX - box.left, event.clientY - box.top, !way.pinch);
    } else {
      this.camera.pan(-way.x, -way.y);
      this.redraw();
    }
  }

  // -- Looking --------------------------------------------------------------------------------------------------------

  /** What lies at a place of the bench. Pins come first, then parts, then wires. */
  at(spot: Spot, reach = 9): Place {
    const { shown: circuit, library } = this.bench;
    const near = reach / this.camera.view.scale;
    let best: { gap: number; end: End; pin: Pin } | null = null;
    for (const part of circuit.parts) {
      if (part.type !== JOINT) {
        for (const pin of library.shape(part).pins) {
          const out = STEP[pin.side];
          // A pin reaches further outward than into its part, where the part itself wants to be gripped.
          const gap = Math.hypot(part.x + pin.x + out.x * 2 - spot.x, part.y + pin.y + out.y * 2 - spot.y);
          if (gap <= Math.min(near, 12) && gap < (best?.gap ?? Infinity)) {
            best = { gap, end: { part: part.id, pin: pin.name }, pin };
          }
        }
      }
    }
    if (best) {
      return { kind: 'pin', end: best.end, pin: best.pin };
    }
    for (let i = circuit.parts.length - 1; i >= 0; i--) {
      const part = circuit.parts[i]!;
      const box = boxOf(library, part);
      if (part.type !== JOINT && spot.x >= box.x && spot.x <= box.x + box.w && spot.y >= box.y && spot.y <= box.y + box.h) {
        return { kind: 'part', part: part.id };
      }
    }
    let wire: { gap: number; id: number; at: Spot } | null = null;
    for (const other of circuit.wires) {
      const place = nearest(other.points, spot.x, spot.y);
      if (place.gap <= Math.min(near * 0.8, 9) && place.gap < (wire?.gap ?? Infinity)) {
        wire = { gap: place.gap, id: other.id, at: { x: snap(place.x), y: snap(place.y) } };
      }
    }
    return wire ? { kind: 'wire', wire: wire.id, at: wire.at } : { kind: 'empty' };
  }

  private mark(change: Partial<Marks>): void {
    const next = { ...this.marks, ...change };
    const changed = (Object.keys(change) as (keyof Marks)[]).some((key) => JSON.stringify(this.marks[key]) !== JSON.stringify(next[key]));
    if (changed) {
      this.marks = next;
      this.redraw();
      this.onHand();
    }
  }

  /** One line about what is under the pointer or in the hand. */
  words(): string {
    const { bench, marks } = this;
    if (this.carrying) {
      return `Click where ${bench.library.title(this.carrying).toLowerCase()} should go. Esc puts it back.`;
    }
    if (this.drawing) {
      return this.drawing.pulling ? 'Let go on a pin, a part or a wire.' : 'Click a pin, a part or a wire to end the wire there. A click on the free board makes a corner, Esc stops.';
    }
    if (marks.cursor) {
      return 'Arrow keys go from pin to pin. Enter begins and ends a wire, Esc stops.';
    }
    const circuit = bench.circuit;
    const end = marks.overPin;
    const part = partOf(circuit, end?.part ?? marks.overPart ?? -1);
    if (end && part) {
      return `${part.name || shortName(part.type)}, ${pinWords(part, bench.library.pin(part, end.pin)!)}. Pull a wire from here.`;
    }
    if (part && part.type !== 'text') {
      return `${bench.library.title(part.type)}${part.name ? ` ${part.name}` : ''}. ${bench.library.summary(part.type)}`;
    }
    if (marks.overWire !== null) {
      return 'Pull to branch off. Click to select, then move its pieces with the grips.';
    }
    return '';
  }

  // -- Pointer --------------------------------------------------------------------------------------------------------

  private down(event: PointerEvent): void {
    this.canvas.focus({ preventScroll: true });
    try {
      this.canvas.setPointerCapture(event.pointerId);
    } catch {
      // The pointer is already gone, for example after a very quick tap.
    }
    this.pointers.set(event.pointerId, { x: event.clientX, y: event.clientY });
    this.started = { x: event.clientX, y: event.clientY };
    this.pointer = this.world(event);
    this.mark({ cursor: null });
    if (this.pointers.size === 2) {
      this.cancel();
      this.hand = { does: 'pinch', ...this.fingers() };
      return;
    }
    if (event.button === 1 || (event.button === 0 && this.spaceDown)) {
      this.hand = { does: 'pan', x: event.clientX, y: event.clientY };
      return;
    }
    if (event.button === 2) {
      if (this.drawing || this.carrying) {
        this.cancel();
      } else {
        this.hand = { does: 'pan', x: event.clientX, y: event.clientY };
      }
      return;
    }
    if (this.carrying) {
      this.drop(this.carrying, this.pointer, event.shiftKey);
      return;
    }
    if (this.drawing) {
      this.aim(this.pointer);
      this.endWire(false);
      return;
    }
    this.grip(event);
  }

  private grip(event: PointerEvent): void {
    const { bench } = this;
    const spot = this.pointer;
    const handle = handlesOf(bench.circuit, bench.selection.wires).find((h) => Math.hypot(h.x - spot.x, h.y - spot.y) * this.camera.view.scale < 10);
    if (handle) {
      this.hand = { does: 'piece', wire: handle.wire, piece: handle.piece, flat: handle.flat, from: spot };
      return;
    }
    const place = this.at(spot, event.pointerType === 'touch' ? 18 : 9);
    const add = event.shiftKey || event.ctrlKey || event.metaKey;
    switch (place.kind) {
      case 'pin':
        this.beginWire({ kind: 'pin', end: place.end }, true);
        break;
      case 'part': {
        const part = partOf(bench.circuit, place.part)!;
        const value = pressed(bench.library, part, bench.sim.input(part.id), spot.x, spot.y);
        if (part.type === 'button' && value !== null) {
          bench.select([part.id]);
          bench.setInput(part.id, 1);
          this.hand = { does: 'press', part: part.id, value: -1 };
          break;
        }
        const { parts, wires } = bench.selection;
        if (add) {
          bench.select(parts.has(part.id) ? [...parts].filter((id) => id !== part.id) : [...parts, part.id], wires);
        } else if (!parts.has(part.id)) {
          bench.select([part.id]);
        }
        const click = value !== null && !add ? () => bench.setInput(part.id, value) : !add && parts.size > 1 ? () => bench.select([part.id]) : null;
        this.hand = { does: 'move', ids: bench.selection.parts, from: spot, original: bench.circuit, moved: false, click };
        break;
      }
      case 'wire':
        this.hand = { does: 'maybeBranch', wire: place.wire, from: place.at, add };
        break;
      default:
        if (event.pointerType === 'touch') {
          bench.select([]);
          this.hand = { does: 'pan', x: event.clientX, y: event.clientY };
        } else {
          if (!add && bench.selection.parts.size + bench.selection.wires.size > 0) {
            bench.select([]);
          }
          this.hand = { does: 'frame', from: spot, add };
        }
    }
  }

  private move(event: PointerEvent): void {
    if (this.pointers.has(event.pointerId)) {
      this.pointers.set(event.pointerId, { x: event.clientX, y: event.clientY });
    }
    const spot = this.world(event);
    this.pointer = spot;
    const still = Math.hypot(event.clientX - this.started.x, event.clientY - this.started.y) < STILL;
    const { hand, bench } = this;
    if (this.carrying) {
      this.carry(spot);
      return;
    }
    if (this.drawing) {
      this.aim(spot);
      return;
    }
    switch (hand.does) {
      case 'pan':
        this.camera.pan(event.clientX - hand.x, event.clientY - hand.y);
        hand.x = event.clientX;
        hand.y = event.clientY;
        this.redraw();
        break;
      case 'pinch': {
        const now = this.fingers();
        const box = this.canvas.getBoundingClientRect();
        this.camera.pan(now.x - hand.x, now.y - hand.y);
        this.zoom(now.gap / hand.gap, now.x - box.left, now.y - box.top, false);
        this.hand = { does: 'pinch', ...now };
        break;
      }
      case 'move': {
        if (!hand.moved && still) {
          break;
        }
        hand.moved = true;
        const next = moveParts(hand.original, bench.library, hand.ids, snap(spot.x - hand.from.x), snap(spot.y - hand.from.y));
        bench.show(next);
        break;
      }
      case 'piece':
        bench.show(movePiece(bench.circuit, bench.library, hand.wire, hand.piece, snap(hand.flat ? spot.y - hand.from.y : spot.x - hand.from.x)));
        break;
      case 'frame':
        if (!still) {
          const box = { x: Math.min(hand.from.x, spot.x), y: Math.min(hand.from.y, spot.y), w: Math.abs(spot.x - hand.from.x), h: Math.abs(spot.y - hand.from.y) };
          this.mark({ frame: box, overPart: null, overWire: null, overPin: null });
        }
        break;
      case 'maybeBranch':
        if (!still) {
          this.hand = { does: 'nothing' };
          this.beginWire({ kind: 'wire', wire: hand.wire, ...hand.from }, true);
          this.aim(spot);
        }
        break;
      case 'nothing':
        this.hover(spot);
        break;
    }
  }

  private hover(spot: Spot): void {
    const place = this.at(spot);
    this.mark({
      overPin: place.kind === 'pin' ? place.end : null,
      overPart: place.kind === 'part' ? place.part : null,
      overWire: place.kind === 'wire' ? place.wire : null,
    });
    const { bench } = this;
    const part = place.kind === 'part' ? partOf(bench.circuit, place.part) : undefined;
    const handle = handlesOf(bench.circuit, bench.selection.wires).find((h) => Math.hypot(h.x - spot.x, h.y - spot.y) * this.camera.view.scale < 10);
    this.canvas.style.cursor = handle
      ? handle.flat
        ? 'ns-resize'
        : 'ew-resize'
      : place.kind === 'pin' || place.kind === 'wire'
        ? 'crosshair'
        : part
          ? pressed(bench.library, part, bench.sim.input(part.id), spot.x, spot.y) === null
            ? 'move'
            : 'pointer'
          : '';
  }

  private up(event: PointerEvent): void {
    this.pointers.delete(event.pointerId);
    const { hand, bench } = this;
    this.hand = { does: 'nothing' };
    if (this.drawing?.pulling) {
      const still = Math.hypot(event.clientX - this.started.x, event.clientY - this.started.y) < STILL;
      this.drawing.pulling = false;
      if (still) {
        this.onHand();
      } else {
        this.aim(this.world(event));
        this.endWire(true);
      }
      return;
    }
    switch (hand.does) {
      case 'press':
        bench.setInput(hand.part, hand.value);
        break;
      case 'move':
        if (hand.moved && bench.preview) {
          bench.edit(joinTouching(bench.preview, bench.library, hand.ids));
        } else if (!hand.moved) {
          hand.click?.();
        } else {
          bench.show(null);
        }
        break;
      case 'piece':
        if (bench.preview) {
          bench.edit(bench.preview);
        }
        break;
      case 'frame':
        if (this.marks.frame) {
          this.selectIn(this.marks.frame, hand.add);
        }
        this.mark({ frame: null });
        break;
      case 'maybeBranch': {
        const { parts, wires } = bench.selection;
        bench.select(hand.add ? parts : [], hand.add ? [...wires, hand.wire] : [hand.wire]);
        break;
      }
      default:
        break;
    }
  }

  private selectIn(box: Box, add: boolean): void {
    const { circuit, library, selection } = this.bench;
    const inside = (x: number, y: number): boolean => x >= box.x && x <= box.x + box.w && y >= box.y && y <= box.y + box.h;
    const parts = circuit.parts.filter((part) => (part.type === JOINT ? inside(part.x, part.y) : overlaps(boxOf(library, part), box))).map((part) => part.id);
    const wires = circuit.wires.filter((wire) => wire.points.every((_, i) => i % 2 === 1 || inside(wire.points[i]!, wire.points[i + 1]!))).map((wire) => wire.id);
    this.bench.select(add ? [...selection.parts, ...parts] : parts, add ? [...selection.wires, ...wires] : wires);
  }

  private fingers(): { gap: number; x: number; y: number } {
    const [a, b] = [...this.pointers.values()] as [Spot, Spot];
    return { gap: Math.max(1, Math.hypot(a.x - b.x, a.y - b.y)), x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 };
  }

  /** Stops whatever is under way and leaves the circuit as it was. */
  cancel(): boolean {
    const busy = this.drawing !== null || this.carrying !== null || this.hand.does !== 'nothing' || this.marks.cursor !== null;
    if (this.hand.does === 'press') {
      this.bench.setInput(this.hand.part, this.hand.value);
    }
    this.hand = { does: 'nothing' };
    this.drawing = null;
    this.carrying = null;
    if (this.bench.preview) {
      this.bench.show(null);
    }
    this.marks = NO_MARKS;
    this.redraw();
    this.onHand();
    return busy;
  }

  // -- Placing --------------------------------------------------------------------------------------------------------

  /** Takes a part from the palette. It hangs on the pointer until it is dropped. */
  pick(type: string): void {
    this.cancel();
    this.carrying = type;
    this.onHand();
  }

  /** The pointer moves while a part is carried, also when it comes from outside the canvas. */
  carryTo(event: { clientX: number; clientY: number }): void {
    this.carry(this.world(event));
  }

  private carry(spot: Spot): void {
    if (this.carrying) {
      this.mark({ ghost: { type: this.carrying, ...this.corner(this.carrying, spot) } });
    }
  }

  /** Ends pulling a part from the palette. Outside the canvas it goes back. */
  dropAt(event: { clientX: number; clientY: number }): void {
    const box = this.canvas.getBoundingClientRect();
    const type = this.carrying;
    if (type && event.clientX >= box.left && event.clientX <= box.right && event.clientY >= box.top && event.clientY <= box.bottom) {
      this.drop(type, this.world(event), false);
    } else {
      this.cancel();
    }
  }

  private corner(type: string, spot: Spot): Spot {
    const { w, h } = this.bench.library.shape({ type, turn: 0, mirror: false, name: 'Note' });
    return { x: snap(spot.x - w / 2), y: snap(spot.y - h / 2) };
  }

  private drop(type: string, spot: Spot, more: boolean): void {
    const { bench } = this;
    this.cancel();
    bench.edit(addPart(bench.circuit, bench.library, { type, ...this.corner(type, spot) }));
    bench.select([bench.circuit.parts.filter((part) => part.type !== JOINT).at(-1)!.id]);
    this.canvas.focus({ preventScroll: true });
    if (more) {
      this.pick(type);
    }
  }

  /** Puts a part near the middle of the view, for the keyboard. */
  put(type: string): void {
    const { bench } = this;
    this.cancel();
    const shape = bench.library.shape({ type, turn: 0, mirror: false, name: 'Note' });
    const chosen = bench.chosen;
    const box = chosen && boxOf(bench.library, chosen);
    // Inputs go below inputs and outputs below outputs; everything else goes on to the right, as the signals do.
    const below = chosen && [INPUTS, OUTPUTS].some((kind) => kind.has(chosen.type) && kind.has(type));
    const near = box ? (below ? { x: box.x, y: box.y + box.h + 40 } : { x: box.x + box.w + 60, y: box.y }) : { x: this.camera.view.x - shape.w / 2, y: this.camera.view.y - shape.h / 2 };
    bench.edit(addPart(bench.circuit, bench.library, { type, ...freePlace(bench.circuit, bench.library, shape, near) }));
    const added = bench.circuit.parts.filter((part) => part.type !== JOINT).at(-1)!;
    bench.select([added.id]);
    this.reveal(boxOf(bench.library, added));
  }

  // -- Wiring ---------------------------------------------------------------------------------------------------------

  private beginWire(from: Target, pulling: boolean): void {
    this.drawing = { from, corners: [], to: null, key: '', pulling };
    this.mark({ wiring: true, overPart: null, overWire: null });
  }

  /** Finds out where the wire would end if it were let go here, and shows its way. */
  private aim(spot: Spot): void {
    const { drawing, bench } = this;
    if (!drawing) {
      return;
    }
    const place = this.at(spot, 13);
    const { from } = drawing;
    let to: Target | null = null;
    let pin: End | null = null;
    let joint: Spot | null = null;
    if (place.kind === 'pin') {
      pin = place.end;
    } else if (place.kind === 'part') {
      pin = this.bestPin(place.part, spot);
    } else if (place.kind === 'wire' && !(from.kind === 'wire' && from.wire === place.wire)) {
      to = { kind: 'wire', wire: place.wire, ...place.at };
      joint = place.at;
    }
    if (pin && !(from.kind === 'pin' && from.end.part === pin.part && from.end.pin === pin.pin)) {
      to = { kind: 'pin', end: pin };
    } else if (place.kind !== 'wire') {
      pin = null;
    }
    drawing.to = to;
    const goal = to ?? { x: snap(spot.x), y: snap(spot.y) };
    const key = JSON.stringify([goal, drawing.corners.length]);
    if (key !== drawing.key) {
      drawing.key = key;
      const points = preview(bench.circuit, bench.library, from, goal, drawing.corners);
      this.mark({ pending: { points, good: true }, overPin: to?.kind === 'pin' ? to.end : from.kind === 'pin' ? from.end : null, joint });
    }
  }

  /** The pin a wire most likely wants when it is dropped on a part: free, of the other direction, and near. */
  private bestPin(id: number, spot: Spot): End | null {
    const { circuit, library } = this.bench;
    const part = partOf(circuit, id)!;
    const { from } = this.drawing!;
    const nets = new Netlist(circuit, library);
    const net = nets.nets[from.kind === 'pin' ? nets.at(from.end) : nets.ofWire(from.wire)]!;
    const driven = net.pins.some(({ pin }) => pin.direction === 'out');
    let best: { end: End; price: number } | null = null;
    for (const pin of library.shape(part).pins) {
      const end = { part: id, pin: pin.name };
      const used = nets.nets[nets.at(end)]!.wires.length > 0;
      const price = Math.hypot(part.x + pin.x - spot.x, part.y + pin.y - spot.y) + ((pin.direction === 'out') === driven ? 1000 : 0) + (used && pin.direction === 'in' ? 500 : 0);
      if (!net.pins.some((other) => other.end.part === id && other.end.pin === pin.name) && price < (best?.price ?? Infinity)) {
        best = { end, price };
      }
    }
    return best?.end ?? null;
  }

  private endWire(pulled: boolean): void {
    const { drawing, bench } = this;
    if (!drawing) {
      return;
    }
    if (drawing.to) {
      const next = connect(bench.circuit, bench.library, drawing.from, drawing.to, drawing.corners);
      const { cursor } = this.marks;
      this.cancel();
      bench.edit(next);
      // Whoever wires by keyboard goes on from here.
      this.mark({ cursor });
      return;
    }
    if (pulled) {
      this.cancel();
      return;
    }
    const corner: [number, number] = [snap(this.pointer.x), snap(this.pointer.y)];
    const last = drawing.corners.at(-1);
    if (!last || last[0] !== corner[0] || last[1] !== corner[1]) {
      drawing.corners.push(corner);
      this.aim(this.pointer);
    }
  }

  // -- Keyboard -------------------------------------------------------------------------------------------------------

  private key(event: KeyboardEvent): void {
    if (this.command(event)) {
      event.preventDefault();
      event.stopPropagation();
    }
  }

  private command(event: KeyboardEvent): boolean {
    const { bench } = this;
    const arrows: Record<string, Spot> = { ArrowRight: { x: 1, y: 0 }, ArrowDown: { x: 0, y: 1 }, ArrowLeft: { x: -1, y: 0 }, ArrowUp: { x: 0, y: -1 } };
    const arrow = arrows[event.key];
    if (event.ctrlKey || event.metaKey) {
      switch (event.key.toLowerCase()) {
        case 'a':
          bench.selectAll();
          return true;
        case 'c':
          return bench.copy();
        case 'x':
          if (bench.copy()) {
            bench.remove();
          }
          return true;
        case 'v':
          bench.paste();
          return true;
        case 'd':
          bench.duplicate();
          return true;
        case 'z':
          this.cancel();
          if (event.shiftKey) {
            bench.redo();
          } else {
            bench.undo();
          }
          return true;
        case 'y':
          this.cancel();
          bench.redo();
          return true;
        default:
          return false;
      }
    }
    if (event.altKey) {
      return false;
    }
    if (this.marks.cursor) {
      if (arrow) {
        this.moveCursor(arrow);
        return true;
      }
      if (event.key === 'Enter' || event.key === ' ') {
        this.useCursor();
        return true;
      }
    }
    if (arrow) {
      const step = event.shiftKey ? 50 : 10;
      if (bench.selection.parts.size > 0) {
        bench.push(arrow.x * step, arrow.y * step);
        this.reveal(boundsOf(bench.library, bench.circuit, bench.selection.parts)!);
      } else {
        this.camera.pan(-arrow.x * 60, -arrow.y * 60);
        this.redraw();
      }
      return true;
    }
    switch (event.key) {
      case 'Escape':
        if (!this.cancel() && bench.selection.parts.size + bench.selection.wires.size > 0) {
          bench.select([]);
          return true;
        }
        return true;
      case 'Delete':
      case 'Backspace':
        bench.remove();
        return true;
      case 'F2':
        if (bench.chosen) {
          this.onRename();
        }
        return true;
      case 'r':
      case 'R':
        bench.turn('turn');
        return true;
      case 'm':
      case 'M':
        bench.turn('mirror');
        return true;
      case 'w':
      case 'W':
        this.startCursor();
        return true;
      case 'f':
      case 'F':
        this.fit();
        return true;
      case '=':
        this.zoom(1.25);
        return true;
      case '.':
      case ',':
        this.next(event.key === '.' ? 1 : -1);
        return true;
      case ' ':
      case 'Enter':
      case '+':
      case '-': {
        const part = bench.chosen;
        if (!part) {
          if (event.key === '+' || event.key === '-') {
            this.zoom(event.key === '+' ? 1.25 : 0.8);
          }
          this.spaceDown = event.key === ' ';
          return true;
        }
        if (part.type === 'button') {
          if (!event.repeat && event.key === ' ') {
            bench.setInput(part.id, 1);
          }
          return true;
        }
        // The level of a constant belongs to the drawing, the position of a switch does not.
        const constant = part.type === 'level';
        // Shift is part of the plus sign on many keyboards.
        const value = advanced(part, constant ? (part.value ?? 0) : bench.sim.input(part.id), event.key === '-' || (event.shiftKey && event.key !== '+'));
        if (value !== null && constant) {
          bench.alter(part.id, { value });
        } else if (value !== null) {
          bench.setInput(part.id, value);
        }
        return true;
      }
      default:
        return false;
    }
  }

  private releaseButton(): void {
    const part = this.bench.chosen;
    if (part?.type === 'button' && this.hand.does !== 'press') {
      this.bench.setInput(part.id, -1);
    }
  }

  /** Selects the next part from left to right, top to bottom. */
  private next(way: number): void {
    const { bench } = this;
    const parts = bench.circuit.parts.filter((part) => part.type !== JOINT).sort((a, b) => a.x - b.x || a.y - b.y);
    if (parts.length > 0) {
      const at = parts.findIndex((part) => part.id === bench.chosen?.id);
      const part = parts[at < 0 ? 0 : (at + way + parts.length) % parts.length]!;
      bench.select([part.id]);
      this.reveal(boxOf(bench.library, part));
    }
  }

  private pinsByPlace(): { end: End; x: number; y: number }[] {
    const { circuit, library } = this.bench;
    return circuit.parts.filter((part) => part.type !== JOINT).flatMap((part) => library.shape(part).pins.map((pin) => ({ end: { part: part.id, pin: pin.name }, x: part.x + pin.x, y: part.y + pin.y })));
  }

  private startCursor(): void {
    const { bench } = this;
    const pins = this.pinsByPlace();
    const part = bench.chosen;
    const out = part && bench.library.shape(part).pins.find((pin) => pin.direction === 'out');
    const first = part ? pins.find((pin) => pin.end.part === part.id && (!out || pin.end.pin === out.name)) : pins[0];
    if (first) {
      this.mark({ cursor: first.end });
      this.reveal({ x: first.x, y: first.y, w: 0, h: 0 });
    }
  }

  private moveCursor(way: Spot): void {
    const pins = this.pinsByPlace();
    const { cursor } = this.marks;
    const here = pins.find((pin) => pin.end.part === cursor!.part && pin.end.pin === cursor!.pin)!;
    let best: { price: number; end: End } | null = null;
    for (const pin of pins) {
      const along = (pin.x - here.x) * way.x + (pin.y - here.y) * way.y;
      const across = Math.abs((pin.x - here.x) * way.y) + Math.abs((pin.y - here.y) * way.x);
      if (along > 0 && along + 2 * across < (best?.price ?? Infinity)) {
        best = { price: along + 2 * across, end: pin.end };
      }
    }
    if (best) {
      this.mark({ cursor: best.end });
      const at = pinPoint(this.bench.library, partOf(this.bench.circuit, best.end.part)!, best.end.pin)!;
      this.reveal({ x: at.x, y: at.y, w: 0, h: 0 });
      if (this.drawing) {
        this.aim(at);
      }
    }
  }

  private useCursor(): void {
    const { cursor } = this.marks;
    const part = partOf(this.bench.circuit, cursor!.part)!;
    if (!this.drawing) {
      this.beginWire({ kind: 'pin', end: cursor! }, false);
      return;
    }
    this.aim(pinPoint(this.bench.library, part, cursor!.pin)!);
    if (this.drawing.to) {
      this.endWire(false);
    }
  }
}
