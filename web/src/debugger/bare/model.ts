import type { BareProgramInfo, BareRequest, BareStart } from '../../net/protocol';

/** What stands in the dialog. */
export interface Draft {
  name: string;
  text: string;
  /** A translated program, which is not text: from a drive of TernDOS or from this computer. */
  program: { path: string } | { base64: string } | null;
  address: string;
  start: string;
  from: BareStart;
}

export const EMPTY: Draft = { name: 'PROGRAM.ASM', text: '', program: null, address: '', start: '', from: 'memory' };

export function requestOf({ name, text, program, address, start, from }: Draft): BareRequest {
  return {
    name,
    ...(program ?? { text }),
    ...(address.trim() && { address: address.trim() }),
    ...(start.trim() && { start: start.trim() }),
    ...(from !== 'memory' && { from }),
  };
}

/** Where a line of the text begins and ends, to mark it in the field. */
export function rangeOfLine(text: string, line: number): [number, number] {
  let first = 0;
  for (let i = 1; i < line; i++) {
    const end = text.indexOf('\n', first);
    if (end < 0) {
      return [text.length, text.length];
    }
    first = end + 1;
  }
  const end = text.indexOf('\n', first);
  return [first, end < 0 ? text.length : end];
}

const WAYS: Record<BareStart, string> = { memory: '', disk: ', loaded from a disk by the BIOS', rom: ', copied there from the ROM' };

export function placeOf({ base, size, start, from }: BareProgramInfo): string {
  const number = (value: number): string => value.toLocaleString('en-US');
  return `${number(size)} ${size === 1 ? 'tryte' : 'trytes'} from address ${number(base)}${start === base ? '' : `, start at ${number(start)}`}${WAYS[from]}`;
}

export const isProgram = (name: string): boolean => /\.exe$/i.test(name);
export const isOpenable = (name: string): boolean => /\.(asm|exe|txt)$/i.test(name);
