/** A circuit on the bench as it is kept and undone: plain data, never changed in place. All positions lie on the grid. */

export const GRID = 10;

export type Turn = 0 | 1 | 2 | 3;

export interface Part {
  id: number;
  /** A cell of the server such as SUM, or an instrument of the bench such as switch. */
  type: string;
  /** Top left corner of the box, after turning. */
  x: number;
  y: number;
  /** Quarter turns to the right, after mirroring. */
  turn: Turn;
  /** Inputs on the right, outputs on the left. */
  mirror: boolean;
  /** What the user calls it. The text of a label. */
  name: string;
  /** Position of a switch, a constant, or the number of a number input when the circuit is opened. */
  value?: number;
  /** Trits of a display. */
  width?: number;
  /** Cycles per second of a clock. */
  hz?: number;
}

/** A pin of a part. A joint has the single pin J. */
export interface End {
  part: number;
  pin: string;
}

export interface Wire {
  id: number;
  from: End;
  to: End;
  /** Corners including both ends: x, y, x, y, ... Every piece is horizontal or vertical. */
  points: number[];
  /** The user gave it its shape, so it is bent along instead of being laid anew. */
  manual?: boolean;
}

export interface Circuit {
  parts: readonly Part[];
  wires: readonly Wire[];
  /** The next free number for parts and wires. */
  next: number;
}

export const EMPTY: Circuit = { parts: [], wires: [], next: 1 };

export const JOINT = 'joint';
export const JOINT_PIN = 'J';

export const sameEnd = (a: End, b: End): boolean => a.part === b.part && a.pin === b.pin;
export const endKey = (end: End): string => `${end.part}.${end.pin}`;

export const partOf = (circuit: Circuit, id: number): Part | undefined => circuit.parts.find((part) => part.id === id);

export const newPart = (id: number, type: string, x: number, y: number, more: Partial<Part> = {}): Part => ({ id, type, x, y, turn: 0, mirror: false, name: '', ...more });
