import { LEVEL_MINUS, LEVEL_PLUS, LEVEL_ZERO, type CellDto } from '../../net/protocol';
import { NUMBER_FROM } from '../layout/values';

/** A part that connects one of its inputs through to its output. */
export interface Selector {
  select: string;
  inputs: string[];
  output: string;
}

const GATES: Record<string, Selector> = {
  MUX2: { select: 'S', inputs: ['A', 'B'], output: 'Y' },
  MUX3: { select: 'S', inputs: ['N', 'Z', 'P'], output: 'Y' },
};

/** A selector gate, or a row of them that share their select. */
export function selectorOf(cell: CellDto): Selector | null {
  const selector = GATES[cell.kind === 'gate' ? cell.name : (cell.vectorOf ?? '')];
  const common = cell.ports.some((p) => p.name === selector?.select && p.width === 1);
  return selector && common ? selector : null;
}

/** The input that is connected through at this level of the select, or null when none is. */
export function chosenInput({ inputs }: Selector, level: number): string | null {
  if (level !== LEVEL_MINUS && level !== LEVEL_ZERO && level !== LEVEL_PLUS) {
    return null;
  }
  return inputs.length === 3 ? inputs[level]! : level === LEVEL_MINUS ? inputs[0]! : level === LEVEL_PLUS ? inputs[1]! : null;
}

/** The outputs of a register whose numbers are what it holds. Empty for every other part. */
export function storedPorts(cell: CellDto): string[] {
  if (!cell.ports.some((p) => p.name === 'CLK')) {
    return [];
  }
  const names = new Set(cell.ports.map((p) => p.name));
  const wide = cell.ports.filter((p) => p.direction === 'out' && p.width >= NUMBER_FROM);
  const fields = wide.filter((p) => names.has(`NEXT_${p.name}`));
  return (fields.length > 0 ? fields : wide.filter((p) => p.name === 'Q' && (cell.vectorOf !== undefined || names.has('D') || names.has('WD1')))).map((p) => p.name);
}
