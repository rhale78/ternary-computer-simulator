import type { Breakpoint, CodeLine, SourceDto } from '../../net/protocol';
import { colourSource, isAssemblyFile, type Span } from './syntax';

/** One line of listing paper. Every row has the same height, so a row number is a place on the paper. */
export type Row =
  | {
      kind: 'source';
      line: number;
      spans: Span[];
      /** Where its code starts, or null for lines without code. */
      address: number | null;
    }
  | {
      kind: 'code';
      code: CodeLine;
      /** The code before it belongs to another source line, although the row above does not. */
      apart: boolean;
    }
  | { kind: 'label'; name: string; address: number }
  /** A stretch of zeros. */
  | { kind: 'empty'; address: number; count: number };

export interface Listing {
  rows: Row[];
  /** Start addresses in rising order with their rows, for finding the row of any address. */
  starts: { address: number; end: number; row: number }[];
}

const EMPTY_AT_LEAST = 8;
const endOf = (code: CodeLine): number => code.address + code.trytes.length;

/** A source file, with or without the assembly under each line. The code must be in address order. */
export function buildSource(source: SourceDto, code: readonly CodeLine[], withAssembly = true): Listing {
  const byLine = new Map<number, CodeLine[]>();
  for (const line of code) {
    if (line.line !== null && line.file?.toLowerCase() === source.file.toLowerCase()) {
      const list = byLine.get(line.line);
      if (list) {
        list.push(line);
      } else {
        byLine.set(line.line, [line]);
      }
    }
  }
  const rows: Row[] = [];
  const starts: Listing['starts'] = [];
  const text = colourSource(source.file, source.text.replace(/\r\n?/g, '\n').replace(/\n$/, ''));
  text.forEach((spans, i) => {
    const own = byLine.get(i + 1) ?? [];
    const row = rows.length;
    rows.push({ kind: 'source', line: i + 1, spans, address: own[0]?.address ?? null });
    own.forEach((line, k) => {
      if (withAssembly) {
        starts.push({ address: line.address, end: endOf(line), row: rows.length });
        rows.push({ kind: 'code', code: line, apart: k > 0 && endOf(own[k - 1]) !== line.address });
      } else {
        starts.push({ address: line.address, end: endOf(line), row });
      }
    });
  });
  starts.sort((a, b) => a.address - b.address);
  return { rows, starts };
}

/** Plain assembly with labels as lines of their own. */
export function buildAssembly(code: readonly CodeLine[]): Listing {
  const rows: Row[] = [];
  const starts: Listing['starts'] = [];
  for (let i = 0; i < code.length; i++) {
    const line = code[i];
    let zeros = 0;
    while (i + zeros < code.length && isZero(code[i + zeros]) && (zeros === 0 || code[i + zeros].label === null)) {
      zeros++;
    }
    if (line.label !== null) {
      rows.push({ kind: 'label', name: line.label, address: line.address });
    }
    if (zeros >= EMPTY_AT_LEAST) {
      starts.push({ address: line.address, end: line.address + zeros, row: rows.length });
      rows.push({ kind: 'empty', address: line.address, count: zeros });
      i += zeros - 1;
    } else {
      starts.push({ address: line.address, end: endOf(line), row: rows.length });
      rows.push({ kind: 'code', code: line, apart: false });
    }
  }
  return { rows, starts };
}

const isZero = (line: CodeLine): boolean => line.trytes.length === 1 && line.trytes[0] === 0;

/** The row that holds an address, or -1. */
export function rowAt(listing: Listing, address: number): number {
  const { starts } = listing;
  let low = 0;
  let high = starts.length - 1;
  while (low <= high) {
    const middle = (low + high) >> 1;
    if (starts[middle].address > address) {
      high = middle - 1;
    } else if (starts[middle].end <= address) {
      low = middle + 1;
    } else {
      return starts[middle].row;
    }
  }
  return -1;
}

/**
 * The breakpoint of each row. One in the middle of a line of C belongs to that line when its assembly is not on the paper,
 * and one at the start of a line is shown at both.
 */
export function stopsOf(listing: Listing, breakpoints: readonly Breakpoint[]): Map<number, Breakpoint> {
  const stops = new Map<number, Breakpoint>();
  for (const item of breakpoints) {
    const row = item.kind === 'code' ? rowAt(listing, item.address) : -1;
    if (row >= 0) {
      stops.set(row, item);
      const owner = listing.rows.findLastIndex((candidate, i) => i <= row && candidate.kind === 'source');
      const source = listing.rows[owner];
      if (source?.kind === 'source' && source.address === item.address) {
        stops.set(owner, item);
      }
    }
  }
  return stops;
}

/** The source file of the instruction at this address, if someone who reads in this language would rather see that. */
export function hasSource(listing: Listing, address: number, language: 'both' | 'c' | 'asm'): string | null {
  const row = listing.rows[rowAt(listing, address)];
  const file = row?.kind === 'code' ? row.code.file : null;
  return file === null || language === 'asm' || (language === 'both' && isAssemblyFile(file)) ? null : file;
}

export interface Jump {
  from: number;
  to: number;
}

/** Branches whose target is on the same paper. Calls come back, so they get no arrow. */
export function jumpsOf(listing: Listing): Jump[] {
  const jumps: Jump[] = [];
  listing.rows.forEach((row, from) => {
    if (row.kind === 'code' && row.code.target !== null && !/^(CALL|INT)\b/.test(row.code.text)) {
      const to = rowAt(listing, row.code.target);
      if (to >= 0 && to !== from) {
        jumps.push({ from, to });
      }
    }
  });
  return jumps;
}
