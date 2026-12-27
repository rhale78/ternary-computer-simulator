/** Shapes shared by the layout worker, the cache and the renderer. All numbers are drawing units of one cell. */

export type Side = 'W' | 'E' | 'N' | 'S';

export interface Pin {
  port: string;
  side: Side;
  /** Position on the border, measured from the top left corner of the box. */
  x: number;
  y: number;
  /** Width in trits. */
  width: number;
}

/** How a cell looks from outside. */
export interface Outline {
  w: number;
  h: number;
  pins: Pin[];
}

export interface GeoNode extends Outline {
  /** Index in the cell's instance list. */
  instance: number;
  x: number;
  y: number;
}

/** A run of neighbouring trits of a module: [first trit, count], counted over all nets in offset order. */
export type TritRun = [number, number];

export interface GeoWire {
  /** Net that gives the wire its name and class. */
  net: number;
  /** Trits it carries, lowest first. */
  trits: TritRun[];
  width: number;
  /** Orthogonal polyline from the driver to the reader: x, y, x, y, ... */
  points: number[];
  /** Several nets drawn as one wire for a part of their way: what they are for. Such a wire has no value of its own. */
  bundle?: string;
}

/** Where a bus is split into parts, where parts are joined, or where several drivers share a wire. */
export interface GeoBar {
  kind: 'split' | 'join' | 'shared';
  x: number;
  y: number;
  w: number;
  h: number;
  net: number;
}

/** Free space along a wire where its name fits without touching anything. */
export interface GeoLabel {
  wire: number;
  text: string;
  x: number;
  /** Baseline. */
  y: number;
  /** Free width from x, in units. Holds the name and, when there is space, the value. */
  room: number;
}

/** What makes the drawing of the top module look like a real board. */
export interface BoardArt {
  /** Distance between the traces of a bus, and between the pins of a chip. */
  pitch: number;
  /** Holes that lead to the supply layers inside the board: net, x, y. */
  vias: number[];
  /** One per part: kind of body, and quarter turns to the right. */
  bodies: { shape: string; turn: number }[];
  /** Printed references: text, position, and part. The position is the middle of the text. */
  refs: { text: string; x: number; y: number }[];
  /** Names of the main buses, with space for the value: wire, start of the text, baseline. */
  captions: { wire: number; text: string; x: number; y: number; room: number }[];
}

/** What the schematic of the board has besides boxes and wires. */
export interface SheetArt {
  /** `at` is the left upper corner of the title, where nothing else lies. */
  areas: { title: string; x: number; y: number; w: number; h: number; at: [number, number] }[];
  /** Parts whose name stands above and whose value stands below them. */
  small: number[];
  /** Symbols at the ends of short wires, in place of wires to the supply. */
  supplies: { net: number; node: number; text: string; x: number; y: number; side: Side }[];
}

export interface Geometry {
  cell: string;
  w: number;
  h: number;
  /** The cell's own ports, on the border. */
  ports: Pin[];
  nodes: GeoNode[];
  wires: GeoWire[];
  bars: GeoBar[];
  /** Places where a wire branches: wire index, x, y. */
  dots: number[];
  labels: GeoLabel[];
  board?: BoardArt;
  sheet?: SheetArt;
  /** A chip seen from inside its package. */
  die?: Die;
}

/** The silicon in the middle of a package, and the fine wires from the legs to its edge. */
export interface Die {
  x: number;
  y: number;
  w: number;
  h: number;
  /** Width of the package wall. */
  wall: number;
  bonds: {
    port: string;
    /** Side of the package on which the leg stands. */
    side: Side;
    net: number;
    first: number;
    count: number;
    leg: Spread;
    pad: Spread;
    /** Corners of the die that the wire passes when leg and pad lie on different sides, as shares of width and height. */
    around: [number, number][];
    /** Where between wall and die it does so, from 0 to 1. */
    lane: number;
  }[];
}

/** Evenly spaced points: the middle, and the step from one to the next. */
export interface Spread {
  x: number;
  y: number;
  dx: number;
  dy: number;
}

/** Everything the renderer needs to know about one cell. */
export interface CellLayout {
  outline: Outline;
  /** Only modules have an inside of parts. */
  inside: Geometry | null;
}

/** Raise this when a change here makes cached layouts useless. */
export const LAYOUT_VERSION = 14;
