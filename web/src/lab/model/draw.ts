import { EMPTY, type Circuit, type End, type Part } from './circuit';
import { isContact } from './contacts';
import { addPart, connect } from './edit';
import { isInstrument, type PartLibrary } from './library';

/** Type, position and settings of a part. */
export type Sketched = readonly [type: string, x: number, y: number, more?: Partial<Part>];

/** A circuit written down by hand: parts by name, and wires such as "A.Y > sum.A". */
export interface Sketch {
  parts: Record<string, Sketched>;
  wires: readonly string[];
}

/** Draws a sketch. Instruments carry their name in the sketch, gates stay nameless unless they are given one. */
export function draw(library: PartLibrary, sketch: Sketch): Circuit {
  let circuit = EMPTY;
  const ids = new Map<string, number>();
  for (const [name, [type, x, y, more]] of Object.entries(sketch.parts)) {
    circuit = addPart(circuit, library, { type, x, y, name: isInstrument(type) && type !== 'level' && type !== 'clock' && !isContact(type) ? name : '', ...more });
    ids.set(name, circuit.parts.at(-1)!.id);
  }
  const end = (text: string): End => {
    const [name, pin] = text.trim().split('.') as [string, string];
    const part = ids.get(name);
    if (part === undefined || !library.pin(circuit.parts.find((p) => p.id === part)!, pin)) {
      throw new Error(`The sketch has no pin ${text.trim()}.`);
    }
    return { part, pin };
  };
  for (const wire of sketch.wires) {
    const [from, to] = wire.split('>') as [string, string];
    const next = connect(circuit, library, { kind: 'pin', end: end(from) }, { kind: 'pin', end: end(to) });
    if (next === circuit) {
      throw new Error(`The wire ${wire} joins what is already joined.`);
    }
    circuit = next;
  }
  return circuit;
}

export const withParts = (sketch: Sketch, parts: Record<string, Sketched>, wires: readonly string[]): Sketch => ({
  parts: { ...sketch.parts, ...parts },
  wires: [...sketch.wires, ...wires],
});
