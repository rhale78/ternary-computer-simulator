import { REGISTER_NAMES, type CpuBlock, type RegisterName, type Status, type Trit } from '../net/protocol';

/** Up to this clock rate the register on show may change with the instructions. Faster, the name itself would flicker. */
const CALM_HZ = 3;

/** The register that one step changed. Where it changed two, as `LD A, [X]+` does, the one with the data. */
export function changedRegister(before: CpuBlock['registers'], after: CpuBlock['registers']): RegisterName | null {
  return REGISTER_NAMES.find((name) => before[name] !== after[name]) ?? null;
}

/** Whether single instructions can be followed with the eye. */
export const isCalm = ({ running, clockHz }: Pick<Status, 'running' | 'clockHz'>): boolean => !running || (clockHz > 0 && clockHz <= CALM_HZ);

/** The S flag: the sign of the last result that set the flags. */
export const resultWords = (s: Trit): string => (s === 1 ? 'positive' : s === 0 ? 'zero' : 'negative');

/** The C flag: what did not fit into 18 trits. */
export const carryWords = (c: Trit): string => (c === 1 ? '+1' : c === 0 ? 'none' : '-1');
