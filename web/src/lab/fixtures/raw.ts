import { newPart, type Circuit, type End, type Part, type Wire } from '../model/circuit';

/** A circuit without a drawing, for tests of the simulation: parts by name, wires as "A.Y > SUM.A". */
export function raw(parts: Record<string, string | [string, Partial<Part>]>, wires: string[]): Circuit {
  const names = Object.keys(parts);
  const list = names.map((name, i) => {
    const what = parts[name]!;
    const [type, more] = typeof what === 'string' ? [what, {}] : what;
    return newPart(i + 1, type, 0, i * 100, { name, ...more });
  });
  const end = (text: string): End => {
    const [name, pin] = text.trim().split('.') as [string, string];
    return { part: names.indexOf(name) + 1, pin };
  };
  return {
    parts: list,
    wires: wires.map((text, i): Wire => {
      const [from, to] = text.split('>') as [string, string];
      return { id: 1000 + i, from: end(from), to: end(to), points: [] };
    }),
    next: 5000,
  };
}
