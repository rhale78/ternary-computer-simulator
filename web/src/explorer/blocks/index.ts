import type { CellDto, DevicesBlock } from '../../net/protocol';
import type { Outline, Geometry } from '../layout/types';
import { build, levelsOf, placesOf, Reader, type Places } from './build';
import { CHARACTERS, PALETTE, PICTURES, RAM_CELLS, ROM_CELLS, UPPER_RAM_CELLS, VIDEO_CELLS } from './arrays';
import { DISK, INPUT, SYSTEM } from './ports';
import { GUARD } from './guard';
import { HOST, HOST_FOLDER } from './host';
import { INTERRUPTS } from './interrupts';
import { MATH } from './math';
import { CACHE, SMALL_CACHE, SMALL_TAG_COPY, NETWORK_MEMORY, ROM, TAG_COPY } from './memories';
import { NETWORK_SOCKET, SERIAL_SOCKET, TIME_RECEIVER } from './sockets';
import { DISK_PLATTER, KEY_MEMORY, KEYS_AND_MOUSE, PIN_SWITCHES, SYSTEM_OUTSIDE } from './outsides';
import { RAM, UPPER_RAM } from './ram';
import { REGISTERS } from './registers';
import { VIDEO } from './video';
import { VIDEO_CIRCUIT } from './videoCircuit';
import type { Diagram, Face } from './types';

const NOTE = 'A block diagram, worked out from the pins and registers. These blocks are not simulated gates.';

export const DIAGRAMS: ReadonlyMap<string, Diagram> = new Map(([RAM, UPPER_RAM, ROM, VIDEO, CACHE, SMALL_CACHE, TAG_COPY, SMALL_TAG_COPY, NETWORK_MEMORY, SERIAL_SOCKET, NETWORK_SOCKET, TIME_RECEIVER, DISK_PLATTER, KEYS_AND_MOUSE, KEY_MEMORY, SYSTEM_OUTSIDE, PIN_SWITCHES, HOST_FOLDER, RAM_CELLS, UPPER_RAM_CELLS, ROM_CELLS, VIDEO_CELLS, CHARACTERS, PALETTE, PICTURES] as unknown as Diagram[]).map((diagram) => [diagram.cell, diagram]));

/** Memory chips that are built of gates have the same pins and do the same, so they are drawn like the quick ones. */
function asCircuit(diagram: Diagram): Diagram {
  const cell = { RamBank: 'RamChip', UpperRamBank: 'UpperRamChip', Rom: 'RomChip' }[diagram.cell]!;
  return { ...diagram, cell, source: 'The same circuit as blocks. The values are worked out from its pins.' };
}

/** Second views of parts that are real circuits. */
export const VIEWS: ReadonlyMap<string, Diagram> = new Map(([REGISTERS, INTERRUPTS, MATH, GUARD, HOST, DISK, INPUT, SYSTEM, VIDEO_CIRCUIT, ...([RAM, UPPER_RAM, ROM] as unknown as Diagram[]).map(asCircuit)] as unknown as Diagram[]).map((diagram) => [diagram.cell, diagram]));

/** What the drawing shows at one moment. */
export interface Shown {
  levels: Uint8Array;
  faces: Record<string, Face>;
}

/** The block diagram of a cell that has one. */
export class Blocks {
  readonly cell: CellDto;
  readonly blocks: CellDto[];
  /** What kind of drawing this is, and what it leaves out. */
  readonly notes: readonly string[];
  readonly noteAt: number;
  readonly width: number;
  private readonly places: Places;
  private readonly count: number;

  private constructor(
    private readonly diagram: Diagram,
    real: CellDto,
  ) {
    const drawn = build(diagram, real);
    this.cell = drawn.cell;
    this.blocks = drawn.blocks;
    this.draw = drawn.draw;
    this.notes = [diagram.source ?? NOTE, diagram.note].filter((line) => line !== '');
    this.noteAt = diagram.noteAt ?? 0;
    this.width = diagram.w;
    // The server sends the nets of a module, and the pins of any other part.
    const sent = real.nets ?? real.ports;
    this.places = placesOf(sent);
    this.count = sent.reduce((sum, net) => sum + net.width, 0);
  }

  readonly draw: (outline: Outline) => Geometry;

  static of(cell: CellDto): Blocks | null {
    const diagram = cell.kind === 'macro' ? DIAGRAMS.get(cell.name) : undefined;
    return diagram ? new Blocks(diagram, cell) : null;
  }

  /** The other view of a real circuit, for those that have one. */
  static viewOf(cell: CellDto): Blocks | null {
    const diagram = VIEWS.get(cell.name);
    return diagram ? new Blocks(diagram, cell) : null;
  }

  /** Null when the levels belong to another circuit: the processor may be built again while this one is on the screen. */
  show(sent: Uint8Array, devices: DevicesBlock | null, part: string): Shown | null {
    if (sent.length !== this.count) {
      return null;
    }
    const pins = new Reader(this.places, sent);
    const facts = this.diagram.derive(pins, devices, part);
    return { levels: levelsOf(this.diagram, this.cell, pins, facts), faces: this.diagram.faces(facts) };
  }
}
