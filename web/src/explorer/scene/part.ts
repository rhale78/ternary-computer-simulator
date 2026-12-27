import { LEVEL_PLUS, type InstanceDto } from '../../net/protocol';
import type { Face } from '../blocks/types';
import type { Rect } from './camera';
import type { Kit } from './library';
import type { Flow, Schematic } from './schematic';

/** Room around the transistors when the camera enters a gate, in units of the drawing. The names of the pins lie in it. */
const ROOM_X = 6;
const ROOM_Y = 3;
/** A wire that turns more often than this keeps the direction it was seen to go in, so that it shimmers instead of trembling. */
const TURN = 80;
/** Changes of one clock step arrive within this time, in milliseconds. */
const ONE_STEP = 60;

/** One placed cell. Parts exist only where the camera has been; levels only where it looks. */
export class Part {
  readonly path: string;
  readonly name: string;
  readonly children: (Part | undefined)[] = [];
  /** Level per trit of the module's nets, or per port trit of another cell. Null while unknown. */
  levels: Uint8Array | null = null;
  /** For each trit: when it changed last, in page milliseconds. */
  changed = new Float64Array(0);
  /** For each trit: its level before the last step that changed it. */
  before = new Uint8Array(0);
  /** For each trit: +1 when it rose, -1 when it fell, 0 when no charge moved because nobody drives it, or did before. */
  rose = new Int8Array(0);
  /** What stands in the blocks of a block diagram, by name of the block. */
  faces: Record<string, Face> | null = null;
  /** Smoothed share of changing wires, 0 to 1, one per child. */
  activity: Float32Array | null = null;
  /** Transistor nodes, then transistors, as the server sends them. */
  fets: Uint8Array | null = null;
  /** Charge on the move since the latest change, and when that was. */
  flows: Flow[] = [];
  flowsFrom = -1e9;

  constructor(
    readonly parent: Part | null,
    /** Position in the parent's instance list. */
    readonly index: number,
    readonly kit: Kit,
    readonly instance: InstanceDto | null,
  ) {
    this.name = instance?.name ?? '';
    this.path = parent === null ? '' : parent.path === '' ? this.name : `${parent.path}/${this.name}`;
  }

  get depth(): number {
    return this.parent === null ? 0 : this.parent.depth + 1;
  }

  /** The name for people: U1 as it is printed on the board, and words without underscores further in. */
  get label(): string {
    if (this.parent === null) {
      return 'Board';
    }
    return this.parent.kit.inside?.board || this.parent.kit.inside?.sheet ? this.name.toUpperCase() : this.name.replaceAll('_', ' ');
  }

  private drawn: Schematic | null = null;

  /** The transistors of a gate, led to where the wires around it arrive. */
  get schematic(): Schematic | null {
    if (!this.drawn && this.kit.schematic) {
      const node = this.parent?.kit.inside?.nodes[this.index];
      this.drawn = node ? this.kit.schematicFor(node.pins) : this.kit.schematic;
    }
    return this.drawn;
  }

  child(index: number): Part {
    let part = this.children[index];
    if (!part) {
      part = new Part(this, index, this.kit.children[index]!, this.kit.cell.instances![index]!);
      this.children[index] = part;
    }
    return part;
  }

  /** Size of the inside in its own units. The box has the same shape, so one scale serves both directions. */
  get insideWidth(): number {
    return this.kit.inside?.w ?? this.kit.schematic?.w ?? this.kit.outline.w;
  }

  /** Position in world units, which are the units of the board's inside. */
  worldRect(): Rect {
    if (this.parent === null) {
      return { x: 0, y: 0, w: this.kit.inside!.w, h: this.kit.inside!.h };
    }
    const outer = this.parent.worldRect();
    const scale = outer.w / this.parent.insideWidth;
    const node = this.parent.kit.inside!.nodes[this.index]!;
    return { x: outer.x + node.x * scale, y: outer.y + node.y * scale, w: node.w * scale, h: node.h * scale };
  }

  /**
   * What the camera shows of a part when it goes inside: the transistors of a gate and the die of a chip, without the
   * empty space around them. `box` is the box of the part, in any units.
   */
  innerRect(box: Rect): Rect {
    const { schematic } = this;
    const { inside } = this.kit;
    const k = box.w / this.insideWidth;
    if (schematic) {
      const { width, height } = schematic.drawing;
      return { x: box.x + (schematic.ox - ROOM_X) * k, y: box.y + (schematic.oy - ROOM_Y) * k, w: (width + 2 * ROOM_X) * k, h: (height + 2 * ROOM_Y) * k };
    }
    if (inside?.die) {
      const { x, y, w, h } = inside.die;
      const [rx, ry] = [Math.min(x, w * 0.14), Math.min(y, h * 0.2)];
      return { x: box.x + (x - rx) * k, y: box.y + (y - ry) * k, w: (w + 2 * rx) * k, h: (h + 2 * ry) * k };
    }
    return box;
  }

  /** Takes over new levels and notes which wires changed. */
  setLevels(levels: Uint8Array, now: number): void {
    // While the processor is built again, the server already speaks of the new circuit and this one is still on the screen.
    const { trits } = this.kit;
    if (trits !== null && levels.length !== trits) {
      return;
    }
    const before = this.levels;
    if (!before || before.length !== levels.length) {
      this.levels = levels.slice();
      this.changed = new Float64Array(levels.length).fill(-1e9);
      this.before = levels.slice();
      this.rose = new Int8Array(levels.length);
      return;
    }
    for (let i = 0; i < levels.length; i++) {
      const level = levels[i]!;
      if (level !== before[i]) {
        const driven = level <= LEVEL_PLUS && before[i]! <= LEVEL_PLUS;
        if (!driven || now - this.changed[i]! > TURN || this.rose[i] === 0) {
          this.rose[i] = !driven ? 0 : level > before[i]! ? 1 : -1;
        }
        // The two halves of a clock step arrive shortly after each other and count as one change.
        if (now - this.changed[i]! > ONE_STEP) {
          this.before[i] = before[i]!;
        }
        this.changed[i] = now;
        before[i] = level;
      }
    }
  }

  /** Follows rises at once and lets go slowly, so that single events stay visible. */
  setActivity(shares: Float32Array): void {
    const { instances } = this.kit.cell;
    if (instances && shares.length !== instances.length) {
      return;
    }
    if (!this.activity || this.activity.length !== shares.length) {
      this.activity = shares.slice();
      return;
    }
    for (let i = 0; i < shares.length; i++) {
      this.activity[i] = Math.max(shares[i]!, this.activity[i]! * 0.82);
    }
  }

  setFets(fets: Uint8Array, now: number): void {
    const before = this.fets;
    // At high speed a flow that is still visible is not cut off by the next one.
    if (before && this.schematic && now - this.flowsFrom > 180) {
      const flows = this.schematic.flows(before, fets);
      if (flows.length > 0) {
        this.flows = flows;
        this.flowsFrom = now;
      }
    }
    this.fets = fets.slice();
  }

  forget(): void {
    this.levels = null;
    this.faces = null;
    this.activity = null;
    this.fets = null;
    this.flows = [];
  }
}
