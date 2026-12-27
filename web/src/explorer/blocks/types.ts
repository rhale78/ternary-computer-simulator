import type { DevicesBlock, NetRole } from '../../net/protocol';
import type { Side } from '../layout/types';

/**
 * The inside of a part that the simulation models as a whole, as a block diagram: blocks laid by hand, wires between
 * them, and one function that works out the level of every inner wire from the real pins and the device block. It is
 * the same function that the part itself has, so the drawing never says anything else than the pins.
 */
export interface Diagram<F = unknown> {
  /** Name of the cell it belongs to. */
  cell: string;
  /** Size of the drawing. In a chip it is the size of the die. */
  w: number;
  h: number;
  /** Place of every pin of the part on the border of the die. A part inside a chip has its pins where its box has them. */
  ports?: Record<string, [Side, number]>;
  /** Inner wires. The pins of the part are wires already. */
  nets: Record<string, NetPlan>;
  blocks: Record<string, BlockPlan>;
  wires: WirePlan[];
  /** Where a bus is taken apart: net, left, top, height. Its parts begin at the right edge, BAR further on. */
  bars?: [net: string, x: number, y: number, h: number][];
  /** Where the values come from, when they are not worked out from the pins. */
  source?: string;
  /** What the diagram leaves out or simplifies. */
  note: string;
  /** Left edge of these lines, when wires leave below the drawing. */
  noteAt?: number;
  /** Everything the drawing shows, worked out from the pins. Pure, and tested against the function of the part. `part` is its name, for example u4. */
  derive(pins: Pins, devices: DevicesBlock | null, part: string): F;
  /** Puts the levels on the inner wires. What is not written stays without a driver. */
  drive(facts: F, wires: Writer, pins: Pins): void;
  /** What stands in the blocks. */
  faces(facts: F): Record<string, Face>;
}

export interface NetPlan {
  width: number;
  role?: NetRole;
  /** For the card, one sentence. */
  about: string;
}

export interface BlockPlan {
  title: string;
  /** For the card, one sentence. */
  about: string;
  at: [x: number, y: number, w: number, h: number];
  /** Side, and distance from the left upper corner. */
  pins: Record<string, [Side, number]>;
  /** Pins that lead both ways, such as the one on the data bus. */
  both?: string[];
}

/**
 * Net, start, corners, end. The net may be some trits of one: "ROW[6..11]", "SELECT[0]". Start and end are a pin of the part ("ROW"), a pin of a block ("cells.OUT") or a point on
 * another wire of the net or on a bar ([x, y]), where a wire may also end. Corners are where the wire turns: a number is an x after a level piece and a y after
 * an upright one. The last corner may be left out.
 */
export type WirePlan = [net: string, from: string | [number, number], ...rest: (number | string | [number, number])[]];

/** Width of the bar where a bus is taken apart. */
export const BAR = 4;

/** Reads the real pins, or the nets inside a part that is a real circuit. */
export interface Pins {
  /** True when the first trit is +. */
  on(name: string): boolean;
  /** Level code of one trit. */
  level(name: string, trit?: number): number;
  /** Balanced value of some trits, or null when one of them has no valid level. */
  value(name: string, first?: number, count?: number): number | null;
}

export interface Writer {
  /** A number, or null for a wire that nobody drives. */
  value(net: string, value: number | null): void;
  /** A control line: + or 0. */
  flag(net: string, on: boolean): void;
  /** The wire has a level, but nothing tells the page which. */
  unknown(net: string): void;
  /** The same levels as a pin or another wire. */
  copy(net: string, from: string): void;
}

export type Row = [label: string, value: string];

export type Face =
  /** Names and values, one below the other. `mark` is the row that is in use now, `share` a bar below them. */
  | { kind: 'rows'; rows: Row[]; mark?: number; share?: number }
  /**
   * A field of memory cells. Row and column are shares of the height and the width, from the left upper corner; null
   * while nothing is chosen. The lines reach over to the row decoder on the left and the column selector below; `reach`
   * tells how far, in units. `also` is the place that a second user reads at the same time.
   */
  | { kind: 'cells'; reach?: [left: number, below: number]; row: number | null; column: number | null; way: 'read' | 'write' | null; text: string; also?: [row: number, column: number] }
  /** Many lines, of which one is chosen. */
  | { kind: 'decoder'; at: number | null; text: string }
  /** One of many columns is connected through. `way` tells whether to the readers or from the writers. */
  | { kind: 'columns'; at: number | null; way: 'read' | 'write' | null; text: string }
  /** A switch in a wire: closed while the part drives. */
  | { kind: 'driver'; on: boolean }
  /** Lines beside each other through three blocks: a decoder opens some, the registers hold a word each, and selectors take from them. */
  | { kind: 'lines'; part: 'opens'; rows: (string | null)[] }
  | { kind: 'lines'; part: 'holds'; rows: Row[]; lit: boolean[] }
  /** One rail for each selector, above its pin at the lower edge. */
  | { kind: 'lines'; part: 'reads'; rows: string[]; at: (number | null)[]; pins: string[] }
  /** Colours as nine-trit numbers, one of them chosen. */
  | { kind: 'colours'; list: number[]; at: number | null; text: string };
