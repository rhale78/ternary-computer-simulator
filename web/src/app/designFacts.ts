import { formatHz } from '../design/clock';
import type { DesignDto } from '../net/protocol';

type Numbers = Pick<DesignDto, 'gates' | 'flops' | 'transistors' | 'depth' | 'maxHz'>;

const count = (value: number): string => value.toLocaleString('en');

/** The size and the speed limit of the circuit, name and value. */
export const designFacts = ({ gates, flops, transistors, depth, maxHz }: Numbers): [string, string][] => [
  ['Gates', count(gates)],
  ['Flip-flops', count(flops)],
  ['Transistors', count(transistors)],
  ['Longest way', `${depth} gates`],
  ['Highest safe clock', formatHz(maxHz)],
];

/** The simulation always waits until the circuit is done. A real board would not. */
export const clockNote = (clockHz: number, maxHz: number): string | null =>
  clockHz > maxHz ? 'The clock is set higher than that. A real board would begin to make mistakes; the simulation does not.' : null;
