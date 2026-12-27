import { JOINT, partOf, type Circuit } from '../model/circuit';
import { pinPoint } from '../model/geometry';
import type { PartLibrary } from '../model/library';

/** What must hold for every drawing, whatever the user did. Returns complaints. */
export function complaints(circuit: Circuit, library: PartLibrary): string[] {
  const found: string[] = [];
  const degree = new Map<number, number>();
  for (const wire of circuit.wires) {
    const p = wire.points;
    [wire.from, wire.to].forEach((end, i) => {
      const part = partOf(circuit, end.part);
      const at = part && pinPoint(library, part, end.pin);
      const x = i === 0 ? p[0] : p.at(-2);
      const y = i === 0 ? p[1] : p.at(-1);
      if (!at || at.x !== x || at.y !== y) {
        found.push(`wire ${wire.id} does not reach ${end.part}.${end.pin}`);
      }
      degree.set(end.part, (degree.get(end.part) ?? 0) + 1);
    });
    for (let i = 2; i < p.length; i += 2) {
      const dx = p[i]! - p[i - 2]!;
      const dy = p[i + 1]! - p[i - 1]!;
      if (dx !== 0 && dy !== 0) {
        found.push(`wire ${wire.id} runs diagonally`);
      }
      if (dx === 0 && dy === 0) {
        found.push(`wire ${wire.id} has an empty piece`);
      }
    }
    if (p.some((v) => v % 10 !== 0)) {
      found.push(`wire ${wire.id} is off the grid`);
    }
  }
  for (const part of circuit.parts) {
    if (part.type === JOINT && (degree.get(part.id) ?? 0) < 3) {
      found.push(`joint ${part.id} joins ${degree.get(part.id) ?? 0} wires`);
    }
  }
  const ids = [...circuit.parts, ...circuit.wires].map((item) => item.id);
  if (new Set(ids).size !== ids.length || ids.some((id) => id >= circuit.next)) {
    found.push('numbers are not unique');
  }
  return found;
}
