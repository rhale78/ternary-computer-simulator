import { formatValue, type NumberFormat } from '../../design/number';
import type { PipelineBlock } from '../../net/protocol';
import { valueOf, type Levels, type Signal } from './signals';

/** Everything the view knows about one clock cycle, read from the nets and never worked out here. */
export interface Moment {
  cycle: number;
  levels: Levels;
  /** Gives the text of each instruction, and the colours of the pipeline table. */
  pipeline: Pick<PipelineBlock, 'stages' | 'prediction' | 'stall' | 'forwards' | 'history'>;
}

export const STAGES = ['fetch', 'decode', 'execute', 'memory', 'writeback'] as const;
export type Stage = 0 | 1 | 2 | 3 | 4;
export const STAGE_TITLES = ['Fetch', 'Decode', 'Execute', 'Memory', 'Writeback'] as const;
const REGISTERS = ['SP', 'FP', 'Y', 'X', 'A', 'B', 'C', 'D', 'E'];

/** A control line is on. */
export const on = (moment: Moment, signal: Signal): boolean => moment.levels[signal] === '+';
export const trit = (moment: Moment, signal: Signal): string => moment.levels[signal];
export const num = (moment: Moment, signal: Signal): number | null => valueOf(moment.levels[signal]);

export function registerName(moment: Moment, signal: Signal): string {
  const index = num(moment, signal);
  return index === null ? '?' : (REGISTERS[index + 4] ?? '?');
}

/** What a register holds in this cycle, before anything is written into it. */
export const contentOf = (moment: Moment, name: string): number | null => num(moment, `core/registers/${name.toLowerCase()}.Q` as Signal);

/** Some trits of a bus, counted from the lowest. */
export const field = (moment: Moment, signal: Signal, first: number, count: number): string => {
  const text = moment.levels[signal];
  return text.slice(text.length - first - count, text.length - first);
};
/** The second and third tryte of a constant word: in a three-way branch they are two distances. */
const distances = (moment: Moment, signal: Signal, write: Write): [string, string] => [write(valueOf(field(moment, signal, 0, 9)), 9), write(valueOf(field(moment, signal, 9, 9)), 9)];
/** A bus as text. The constant of a three-way branch is no number but two, so it is written as two. */
export function shown(moment: Moment, signal: Signal, write: Write, width = 18): string {
  const branch = (signal === 'core/decode.IMM' && on(moment, 'core/decode.BR3')) || (signal === 'core/decodeExecute.IMM' && on(moment, 'core/decodeExecute.BR3'));
  return branch ? distances(moment, signal, write).join(' | ') : write(num(moment, signal), width);
}
/** What a tryte access writes: the low nine trits of the word on the bus. */
export const lowTryte = (moment: Moment, signal: Signal, write: Write): string => write(valueOf(field(moment, signal, 0, 9)), 9);
const SPECIAL = ['SCR1', 'SCR0', 'CAUSE', 'CYC', 'FLAGS', 'EPC', 'EFL', 'IVEC', 'CFG'];
/** The special register that MFS and MTS name in the rs field. */
export const specialOf = (moment: Moment, signal: Signal): string => SPECIAL[(valueOf(field(moment, signal, 0, 2)) ?? 0) + 4] ?? '?';
/** The register in the rd field of an instruction word. */
export const rdOf = (moment: Moment, signal: Signal): string => REGISTERS[(valueOf(field(moment, signal, 2, 2)) ?? 0) + 4] ?? '?';
/** How many trytes of constant an instruction has: 0, 1 or 2. */
export const constantsOf = (moment: Moment, signal: Signal): number => (valueOf(field(moment, signal, 8, 1)) ?? 0) + 1;

export type Write = (value: number | null, width?: number) => string;

/** Numbers as the user wants to see them. Decimals get separators, because addresses are long. The minus of a trit is as wide as its plus. */
export const writer =
  (format: NumberFormat): Write =>
  (value, width = 18) =>
    value === null ? '~' : format === 'decimal' ? value.toLocaleString('en') : formatValue(value, width, format).replaceAll('-', '−');

/** Whether each stage holds an instruction. Fetch holds one as soon as it has been read. */
export function occupied(moment: Moment, stage: Stage): boolean {
  const signals = ['core/fetch.VALID', 'core/fetchDecode.VALID', 'core/decodeExecute.VALID', 'core/executeMemory.VALID', 'core/memoryWriteback.VALID'] as const;
  return on(moment, signals[stage]);
}

export function addressIn(moment: Moment, stage: Stage): number | null {
  const signals = ['core/fetch.PC', 'core/fetchDecode.PC', 'core/decodeExecute.PC', 'core/executeMemory.PC', 'core/memoryWriteback.PC'] as const;
  return num(moment, signals[stage]);
}

/** The instruction in a stage as assembly text, or an empty string. */
export const textIn = (moment: Moment, stage: Stage): string => {
  const found = moment.pipeline.stages[stage];
  return found?.valid ? found.text : '';
};
