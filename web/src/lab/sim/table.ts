import { LEVEL_PLUS, LEVEL_ZERO } from '../../net/protocol';
import { JOINT, newPart, type Circuit, type End, type Part, type Wire } from '../model/circuit';
import { contactName, isContact } from '../model/contacts';
import { INPUTS, OUTPUTS, shortName, type PartLibrary } from '../model/library';
import { Netlist } from '../model/nets';
import { Simulator, tritsOf } from './simulator';
import { signOf } from './words';

export interface Column {
  label: string;
  part: number;
  pin: string;
  binary: boolean;
}

export interface TruthTable {
  inputs: Column[];
  outputs: Column[];
  /** Level codes, inputs then outputs. The last input changes fastest. */
  rows: Uint8Array[];
  /** What limits the meaning of the table. */
  note: string | null;
}

export const MOST_INPUTS = 5;

/** The piece of a circuit that a table is made for: the selected parts with switches and lamps at its open ends. */
export interface Piece {
  circuit: Circuit;
  /** For parts added here, the pin of the original circuit that they stand for. */
  standsFor: Map<number, End>;
}

const byPlace = (a: Part, b: Part): number => a.y - b.y || a.x - b.x;

export function pieceOf(circuit: Circuit, library: PartLibrary, selection: ReadonlySet<number>): Piece {
  const chosen = circuit.parts.filter((part) => selection.has(part.id) && part.type !== JOINT && part.type !== 'text' && part.type !== 'probe');
  // Switches and lamps alone compute nothing. Whoever has one selected wants to see the circuit.
  if (!chosen.some((part) => library.cell(part.type))) {
    return { circuit, standsFor: new Map() };
  }
  const nets = new Netlist(circuit, library);
  const inside = new Set(chosen.map((part) => part.id));
  const parts = [...chosen];
  const wires: Wire[] = [];
  const standsFor = new Map<number, End>();
  let next = circuit.next;
  const nameOf = (end: End): string => {
    const part = circuit.parts.find((other) => other.id === end.part)!;
    return part.name !== '' ? part.name : `${shortName(part.type)}.${end.pin}`;
  };
  for (const net of nets.nets) {
    const mine = net.pins.filter(({ end }) => inside.has(end.part));
    if (mine.length === 0) {
      continue;
    }
    for (let i = 1; i < mine.length; i++) {
      wires.push({ id: next++, from: mine[0]!.end, to: mine[i]!.end, points: [] });
    }
    const driver = mine.find(({ pin }) => pin.direction === 'out');
    const others = net.pins.filter(({ end }) => !inside.has(end.part));
    const add = (type: string, name: string, pin: string, end: End): void => {
      const at = circuit.parts.find((part) => part.id === end.part)!;
      const made = newPart(next++, type, at.x, at.y + library.pin(at, end.pin)!.y, { name });
      parts.push(made);
      standsFor.set(made.id, end);
      wires.push({ id: next++, from: end, to: { part: made.id, pin }, points: [] });
    };
    if (!driver) {
      const source = others.find(({ pin }) => pin.direction === 'out');
      const binary = mine.every(({ pin }) => pin.binary);
      const from = source && circuit.parts.find((part) => part.id === source.end.part)!.name !== '' ? source.end : mine[0]!.end;
      add(binary ? 'toggle' : 'switch', nameOf(from), 'Y', mine[0]!.end);
    } else if ((others.some(({ pin }) => pin.direction === 'in') || mine.length === 1) && !INPUTS.has(typeOf(circuit, driver.end))) {
      const lamp = others.find(({ end }) => OUTPUTS.has(typeOf(circuit, end)));
      add('lamp', nameOf(lamp && lamp.pin.name === 'A' ? lamp.end : driver.end), 'A', driver.end);
    }
  }
  return { circuit: { parts, wires, next }, standsFor };
}

const typeOf = (circuit: Circuit, end: End): string => circuit.parts.find((part) => part.id === end.part)!.type;

export function columnsOf(circuit: Circuit, library: PartLibrary): { inputs: Column[]; outputs: Column[] } {
  const columns = (types: ReadonlySet<string>): Column[] =>
    circuit.parts
      .filter((part) => types.has(part.type))
      .sort(byPlace)
      .flatMap((part) => {
        const { pins } = library.shape(part);
        // Numbers are written with their highest trit first.
        return [...pins].reverse().map((pin) => ({ label: isContact(part.type) ? part.name || contactName(part.value ?? 0) : pins.length === 1 ? part.name : `${part.name}${pin.label}`, part: part.id, pin: pin.name, binary: pin.binary }));
      });
  return { inputs: columns(new Set([...INPUTS, 'frompin'])), outputs: columns(new Set([...OUTPUTS, 'topin'])) };
}

/** Tries every combination of inputs. Answers a sentence when that is not possible. */
export function truthTable(piece: Piece, library: PartLibrary, present?: Simulator): TruthTable | string {
  const { inputs, outputs } = columnsOf(piece.circuit, library);
  if (inputs.length === 0) {
    return 'There is nothing to set. Add a switch, or select the parts you want a table for.';
  }
  if (outputs.length === 0) {
    return 'There is nothing to read. Connect a lamp to an output, or select the parts you want a table for.';
  }
  if (inputs.length > MOST_INPUTS) {
    return `This has ${inputs.length} input trits, so the table would have ${(3 ** inputs.length).toLocaleString('en-US')} rows. Select a smaller piece with at most ${MOST_INPUTS}.`;
  }
  const sim = new Simulator(piece.circuit, library, present);
  const inputLevels = everyInput(inputs);
  let restless = false;
  const read = (levels: Uint8Array): Uint8Array => {
    valuesOf(inputs, levels).forEach((value, part) => sim.setInput(part, value));
    sim.settle();
    restless ||= sim.unstable.size > 0;
    return Uint8Array.from([...levels, ...outputs.map((column) => sim.level({ part: column.part, pin: column.pin }))]);
  };
  const rows = inputLevels.map(read);
  let note: string | null = null;
  if (restless) {
    note = 'With some of these inputs the circuit never comes to rest. Its outputs in those rows are only a snapshot.';
  } else if (sim.remembers) {
    note = 'This circuit has flip-flops. The table is true for the trits they hold now.';
  } else {
    const back = [...inputLevels].reverse().map(read).reverse();
    if (back.some((row, i) => row.some((level, k) => level !== rows[i]![k]))) {
      note = 'This circuit remembers: the same inputs can give different outputs, depending on what came before.';
    }
  }
  return { inputs, outputs, rows, note };
}

function everyInput(inputs: readonly Column[]): Uint8Array[] {
  let rows: number[][] = [[]];
  for (const input of inputs) {
    rows = rows.flatMap((row) => (input.binary ? [0, 2] : [0, 1, 2]).map((level) => [...row, level]));
  }
  return rows.map((row) => Uint8Array.from(row));
}

/** What each part has to be set to for a row. Number inputs take several columns, so their trits are put together. */
export function valuesOf(inputs: readonly Column[], levels: ArrayLike<number>): Map<number, number> {
  const values = new Map<number, number>();
  inputs.forEach((column, i) => {
    const weight = column.pin.startsWith('T') ? 3 ** Number(column.pin.slice(1)) : 1;
    values.set(column.part, (values.get(column.part) ?? 0) + (levels[i]! - 1) * weight);
  });
  return values;
}

/** The row that the circuit shows at this moment, or -1. */
export function presentRow(table: TruthTable, piece: Piece, present: Simulator): number {
  const now = table.inputs.map((column) => {
    const end = piece.standsFor.get(column.part);
    if (end) {
      return present.level(end);
    }
    const width = piece.circuit.parts.find((part) => part.id === column.part)?.type === 'number' ? 3 : 1;
    return tritsOf(present.input(column.part), width)[width === 1 ? 0 : Number(column.pin.slice(1))]! + 1;
  });
  const readable = now.map((level) => (level > LEVEL_PLUS ? LEVEL_ZERO : level));
  return table.rows.findIndex((row) => readable.every((level, i) => row[i] === level));
}

export function tableText(table: TruthTable, title: string): string {
  const columns = [...table.inputs, ...table.outputs];
  const widths = columns.map((column) => Math.max(1, column.label.length));
  const split = table.inputs.length;
  const line = (cells: string[]): string =>
    [cells.slice(0, split), cells.slice(split)].map((part, side) => part.map((cell, i) => cell.padStart(widths[side * split + i]!)).join('  ')).join(' | ');
  const head = line(columns.map((column) => column.label));
  return [title, '', head, head.replace(/[^|]/g, '-').replace('|', '+'), ...table.rows.map((row) => line([...row].map(signOf))), ...(table.note ? ['', table.note] : []), ''].join('\n');
}
