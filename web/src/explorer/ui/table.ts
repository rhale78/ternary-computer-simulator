import { LEVEL_PLUS, LEVEL_ZERO, type CellDto } from '../../net/protocol';

/** One line of a truth table. A null input does not matter; an output can be the name of the input that passes. */
export interface Row {
  inputs: (number | null)[];
  output: number | string;
}

export function truthTable(cell: CellDto): { inputs: string[]; rows: Row[] } {
  const inputs = cell.inputs ?? [];
  const table = cell.table ?? [];
  const binary = inputs.map((name) => cell.ports.find((port) => port.name === name)?.binary ?? false);
  const rows: Row[] = [];
  for (let i = 0; i < table.length; i++) {
    let rest = i;
    const levels = inputs.map(() => {
      const level = rest % 3;
      rest = Math.floor(rest / 3);
      return level;
    });
    if (!levels.some((level, k) => binary[k] && level === LEVEL_ZERO)) {
      rows.push({ inputs: levels, output: table[i]! });
    }
  }
  return { inputs, rows: selectorRows(inputs, rows) ?? rows };
}

/** A gate whose first input only picks one of the others needs one line per position, not one per combination. */
function selectorRows(inputs: string[], rows: Row[]): Row[] | null {
  if (inputs.length < 3) {
    return null;
  }
  const short: Row[] = [];
  for (let level = 0; level <= LEVEL_PLUS; level++) {
    const some = rows.filter((row) => row.inputs[0] === level);
    if (some.length > 0) {
      const passed = inputs.findIndex((_, k) => k > 0 && some.every((row) => row.output === row.inputs[k]));
      if (passed < 0) {
        return null;
      }
      short.push({ inputs: inputs.map((_, k) => (k === 0 ? level : null)), output: inputs[passed]! });
    }
  }
  return short;
}

/** Whether the present levels of the inputs select this row. */
export function matches(row: Row, levels: readonly number[]): boolean {
  return row.inputs.every((level, k) => level === null || (level === levels[k] && level <= LEVEL_PLUS));
}
