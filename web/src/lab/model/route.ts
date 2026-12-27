import { GRID, JOINT, type Circuit, type Wire } from './circuit';
import { boxOf, tidy, type Spot } from './geometry';
import { SIDES, type PartLibrary, type Side } from './library';

/** Where a wire begins or ends. Without a side it may leave in any direction. */
export interface Terminal extends Spot {
  side?: Side;
  /** A direction it must not leave in. */
  not?: Side;
}

const DX = [1, 0, -1, 0];
const DY = [0, 1, 0, -1];
const MARGIN = 9;

/** Prices, in steps of the grid. */
const BEND = 5;
const CROSS = 3;
const NEAR_PART = 1.2;
const NEAR_PIN = 3;
const ON_WIRE = 40;
const ON_CORNER = 30;
const IN_PART = 80;
/** Running along a wire of the same net costs little, so that wires with a common beginning share it. */
const SHARED = 0.3;
/** Places of the grid up to which every way is searched completely. */
const SMALL = 15_000;

/**
 * Finds the way of a wire on the grid: short, with few corners, around parts and never along a foreign wire. The other
 * wires are not touched, so nothing jumps.
 */
export class RouteMap {
  private readonly left: number;
  private readonly top: number;
  private readonly cols: number;
  private readonly rows: number;
  /** Net number plus one of a wire that passes flat, or upright; and of corners, joints and ends. */
  private readonly flat: Int32Array;
  private readonly upright: Int32Array;
  private readonly corner: Int32Array;
  /** 1 in a part, 2 beside a part, 3 in front of a pin. */
  private readonly ground: Uint8Array;
  private readonly cost: Float32Array;
  private readonly from: Int32Array;
  private readonly heap = new Heap();
  /** Steps of the grid that the wires of each net take. */
  private readonly lengths = new Map<number, number>();
  /**
   * On a large bench the search heads straight for its goal and may miss a slightly cheaper way, so that dragging
   * stays smooth. On a small one it is 1 and the way is the best there is.
   */
  private readonly haste: number;

  /**
   * @param netOf Net number of a wire. Wires of one net may share their way.
   * @param room Points that have to lie on the map although nothing is there yet.
   */
  constructor(circuit: Circuit, library: PartLibrary, private readonly netOf: (wire: Wire) => number, skip: ReadonlySet<number>, room: readonly Spot[]) {
    let [left, top, right, bottom] = [Infinity, Infinity, -Infinity, -Infinity];
    const include = (x: number, y: number): void => {
      left = Math.min(left, x);
      right = Math.max(right, x);
      top = Math.min(top, y);
      bottom = Math.max(bottom, y);
    };
    room.forEach((spot) => include(spot.x, spot.y));
    const wires = circuit.wires.filter((wire) => !skip.has(wire.id));
    for (const part of circuit.parts) {
      const box = boxOf(library, part);
      include(box.x, box.y);
      include(box.x + box.w, box.y + box.h);
    }
    for (const wire of wires) {
      for (let i = 0; i < wire.points.length; i += 2) {
        include(wire.points[i]!, wire.points[i + 1]!);
      }
    }
    this.left = Math.floor(left / GRID) - MARGIN;
    this.top = Math.floor(top / GRID) - MARGIN;
    this.cols = Math.ceil(right / GRID) + MARGIN - this.left + 1;
    this.rows = Math.ceil(bottom / GRID) + MARGIN - this.top + 1;
    const size = this.cols * this.rows;
    this.haste = Math.min(1.5, Math.max(1, size / SMALL));
    this.flat = new Int32Array(size);
    this.upright = new Int32Array(size);
    this.corner = new Int32Array(size);
    this.ground = new Uint8Array(size);
    this.cost = new Float32Array(size * 4);
    this.from = new Int32Array(size * 4);
    for (const part of circuit.parts) {
      if (part.type !== JOINT) {
        const { x, y, w, h } = boxOf(library, part);
        // The name of a gate is written below it.
        this.fill(x - GRID, y - GRID, w + 2 * GRID, h + (library.cell(part.type) ? 3 : 2) * GRID, 2);
      }
    }
    for (const part of circuit.parts) {
      for (const pin of part.type === JOINT ? [] : library.shape(part).pins) {
        const way = SIDES.indexOf(pin.side);
        this.fill(part.x + pin.x + DX[way]! * GRID, part.y + pin.y + DY[way]! * GRID, 0, 0, 3);
      }
    }
    for (const part of circuit.parts) {
      if (part.type !== JOINT) {
        const { x, y, w, h } = boxOf(library, part);
        this.fill(x, y, w, h, 1);
      }
    }
    wires.forEach((wire) => this.add(wire));
  }

  add(wire: Wire): void {
    const net = this.netOf(wire) + 1;
    const p = wire.points;
    this.corner[this.cell(p[0]!, p[1]!)] = net;
    for (let i = 2; i < p.length; i += 2) {
      const dx = Math.sign(p[i]! - p[i - 2]!);
      const dy = Math.sign(p[i + 1]! - p[i - 1]!);
      const steps = (Math.abs(p[i]! - p[i - 2]!) + Math.abs(p[i + 1]! - p[i - 1]!)) / GRID;
      const lane = dy === 0 ? this.flat : this.upright;
      let cell = this.cell(p[i - 2]!, p[i - 1]!);
      lane[cell] = net;
      for (let k = 0; k < steps; k++) {
        cell += dx + dy * this.cols;
        lane[cell] = net;
      }
      this.corner[cell] = net;
      this.lengths.set(net, (this.lengths.get(net) ?? 0) + steps);
    }
  }

  /**
   * @param own Nets that the wire joins.
   * @param share May run along wires of its own net. Not wanted where the user chose the place of a branch.
   */
  route(from: Terminal, to: Terminal, own: readonly number[], share = true): number[] {
    if (from.x === to.x && from.y === to.y) {
      return [from.x, from.y];
    }
    const start = this.cell(from.x, from.y);
    const goal = this.cell(to.x, to.y);
    const goalColumn = goal % this.cols;
    const goalRow = (goal - goalColumn) / this.cols;
    const middleX = (from.x + to.x) / (2 * GRID) - this.left;
    const middleY = (from.y + to.y) / (2 * GRID) - this.top;
    const arrive = to.side === undefined ? -1 : (SIDES.indexOf(to.side) + 2) % 4;
    const mine = (net: number): boolean => own.includes(net - 1);
    // How much running along the wires of the own nets can save at most.
    const saving = share ? (1 - SHARED) * own.reduce((sum, net) => sum + (this.lengths.get(net + 1) ?? 0), 0) : 0;
    /** What the rest of the way costs at least. The closer to the truth, the fewer places are looked at. */
    const ahead = (column: number, row: number, way: number): number => {
      const right = goalColumn - column;
      const down = goalRow - row;
      const steps = Math.abs(right) + Math.abs(down);
      const forward = right * DX[way]! + down * DY[way]!;
      const aside = Math.abs(right * DY[way]!) + Math.abs(down * DX[way]!);
      const bends = aside === 0 ? (forward < 0 ? 2 : 0) : forward < 0 ? 2 : 1;
      return Math.max(steps * SHARED, steps - saving) + bends * BEND;
    };
    const { cost, heap } = this;
    const haste = this.haste;
    cost.fill(Infinity);
    heap.clear();
    for (let way = 0; way < 4; way++) {
      if (SIDES[way] !== from.not && (from.side === undefined || SIDES[way] === from.side)) {
        cost[start * 4 + way] = 0;
        this.from[start * 4 + way] = -1;
        heap.push(0, start * 4 + way);
      }
    }
    while (heap.size > 0) {
      const state = heap.pop();
      const cell = state >> 2;
      const way = state & 3;
      const spent = cost[state]!;
      if (cell === goal && (arrive < 0 || way === arrive)) {
        return this.trace(state);
      }
      const column = cell % this.cols;
      const row = (cell - column) / this.cols;
      if (heap.key > spent + haste * ahead(column, row, way) + 1e-3) {
        continue; // A cheaper way to this place has been followed already.
      }
      for (let turn = -1; turn <= 1; turn++) {
        const next = (way + turn + 4) % 4;
        if (spent === 0 && cell === start && turn !== 0) {
          continue;
        }
        const c = column + DX[next]!;
        const r = row + DY[next]!;
        if (c < 0 || r < 0 || c >= this.cols || r >= this.rows) {
          continue;
        }
        const target = r * this.cols + c;
        const flat = DY[next] === 0;
        const lane = flat ? this.flat : this.upright;
        const other = flat ? this.upright : this.flat;
        let price = 1;
        if (lane[cell]! > 0 && lane[cell] === lane[target] && mine(lane[target]!)) {
          price = share ? SHARED : 1.6;
        } else if (target !== goal) {
          if (lane[target]! > 0 && !mine(lane[target]!)) {
            price += ON_WIRE;
          }
          if (other[target]! > 0 && !mine(other[target]!)) {
            price += CROSS;
          }
        }
        if (target !== goal) {
          if (this.corner[target]! > 0 && !mine(this.corner[target]!)) {
            price += ON_CORNER;
          }
          const ground = this.ground[target]!;
          price += ground === 1 ? IN_PART : ground === 2 ? NEAR_PART : ground === 3 ? NEAR_PIN : 0;
        }
        if (turn !== 0) {
          price += BEND;
        }
        // Among equal ways the one that turns halfway looks best.
        price += Math.min(0.03, Math.abs(flat ? r - middleY : c - middleX) * 0.002);
        const total = spent + price;
        const key = target * 4 + next;
        if (total < cost[key]! - 1e-6) {
          cost[key] = total;
          this.from[key] = state;
          heap.push(total + haste * ahead(c, r, next), key);
        }
      }
    }
    return tidy([from.x, from.y, to.x, from.y, to.x, to.y]);
  }

  private trace(state: number): number[] {
    const back: number[] = [];
    for (let at = state; at >= 0; at = this.from[at]!) {
      const cell = at >> 2;
      const column = cell % this.cols;
      back.push(((cell - column) / this.cols + this.top) * GRID, (column + this.left) * GRID);
    }
    return tidy(back.reverse());
  }

  private cell(x: number, y: number): number {
    return (Math.round(y / GRID) - this.top) * this.cols + Math.round(x / GRID) - this.left;
  }

  private fill(x: number, y: number, w: number, h: number, value: number): void {
    const first = this.cell(x, y);
    for (let r = 0; r <= h / GRID; r++) {
      this.ground.fill(value, first + r * this.cols, first + r * this.cols + w / GRID + 1);
    }
  }
}

/** Smallest first. */
class Heap {
  size = 0;
  /** Of the entry that was taken last. */
  key = 0;
  private keys = new Float32Array(1024);
  private values = new Int32Array(1024);

  clear(): void {
    this.size = 0;
  }

  push(key: number, value: number): void {
    if (this.size === this.keys.length) {
      const keys = new Float32Array(this.size * 2);
      keys.set(this.keys);
      this.keys = keys;
      const values = new Int32Array(this.size * 2);
      values.set(this.values);
      this.values = values;
    }
    let i = this.size++;
    while (i > 0) {
      const parent = (i - 1) >> 1;
      if (this.keys[parent]! <= key) {
        break;
      }
      this.keys[i] = this.keys[parent]!;
      this.values[i] = this.values[parent]!;
      i = parent;
    }
    this.keys[i] = key;
    this.values[i] = value;
  }

  pop(): number {
    const top = this.values[0]!;
    this.key = this.keys[0]!;
    const key = this.keys[--this.size]!;
    const value = this.values[this.size]!;
    let i = 0;
    for (;;) {
      let child = 2 * i + 1;
      if (child >= this.size) {
        break;
      }
      if (child + 1 < this.size && this.keys[child + 1]! < this.keys[child]!) {
        child++;
      }
      if (this.keys[child]! >= key) {
        break;
      }
      this.keys[i] = this.keys[child]!;
      this.values[i] = this.values[child]!;
      i = child;
    }
    this.keys[i] = key;
    this.values[i] = value;
    return top;
  }
}
