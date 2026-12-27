import { useEffect } from 'react';
import { create } from 'zustand';
import { api } from '../net/api';
import { connection } from '../net/client';
import type { CodeLine, EvaluateResult, ImageDto, SourceDto } from '../net/protocol';
import { useMachine } from '../net/stores';
import { buildAssembly, buildSource, hasSource, type Listing } from './model/listing';
import { isAssemblyFile } from './model/syntax';
import { imageAt, symbolAddress } from './model/regions';

/** The programs in memory with their symbols. */
export const usePrograms = create<{ images: ImageDto[]; loaded: boolean; edition: number }>(() => ({ images: [], loaded: false, edition: 0 }));

const CHUNK = 2000;
const papers = new Map<string, Promise<Paper>>();
/** Sources that programs name but that are not here. Asking for them at every step would move the paper each time. */
const missing = new Set<string>();
let users = 0;
let timer = 0;
let retries = 0;

/** Something to show in the code view. */
export interface Paper {
  key: string;
  /** Papers of an older edition were read before the code was changed. */
  edition: number;
  image: ImageDto | null;
  /** Null for plain assembly. */
  file: string | null;
  listing: Listing;
}

export type Language = 'both' | 'c' | 'asm';

async function refresh(): Promise<void> {
  try {
    const images = await api.get<ImageDto[]>('/images');
    missing.clear();
    const known = new Set(images.map((image) => image.id));
    for (const key of papers.keys()) {
      if (key.startsWith('@') || !known.has(key.split('|')[0])) {
        papers.delete(key);
      }
    }
    usePrograms.setState({ images, loaded: true });
    // The server reads symbol files after it has told us about the program.
    if (images.some((image) => image.pid !== null && image.functions.length === 0) && retries < 4) {
      retries++;
      later(400);
    }
  } catch {
    // The connection is gone. A new one asks again.
  }
}

function later(ms: number): void {
  clearTimeout(timer);
  timer = window.setTimeout(() => void refresh(), ms);
}

/** Someone wrote into memory. The listing has to be read again. */
export function rereadCode(): void {
  papers.clear();
  usePrograms.setState(({ edition }) => ({ edition: edition + 1 }));
}

/** Keeps the list of programs up to date while a view needs it. */
export function useImages(): ImageDto[] {
  useEffect(() => {
    if (users++ === 0) {
      void refresh();
    }
    return () => {
      users--;
    };
  }, []);
  return usePrograms((state) => state.images);
}

connection.onEvent((event) => {
  if (users > 0 && event.t === 'program' && event.kind !== 'current') {
    retries = 0;
    later(150);
  }
});
connection.onState((connected) => {
  if (users > 0 && connected) {
    papers.clear();
    later(0);
  }
});

export const disassemble = (address: number, count: number, before = 0): Promise<CodeLine[]> =>
  api.get<CodeLine[]>(`/disassembly?address=${address}&before=${before}&count=${count}`);

async function disassembleRange(first: number, last: number, enough: (line: CodeLine) => boolean = () => true): Promise<CodeLine[]> {
  const code: CodeLine[] = [];
  for (let next = first; next <= last; ) {
    const lines = await disassemble(next, CHUNK);
    for (const line of lines) {
      if (line.address > last && (enough(line) || line.address > last + CHUNK)) {
        return code;
      }
      code.push(line);
      next = line.address + line.trytes.length;
    }
  }
  return code;
}

/** Loads a source file or a whole program as assembly. Loaded papers are kept as long as the program stays in memory. */
export function openPaper(image: ImageDto, file: string | null, language: Language): Promise<Paper> {
  const key = `${image.id}|${file ?? ''}|${file ? language : 'asm'}|${image.functions.length}`;
  const { edition } = usePrograms.getState();
  return remember(key, async () => {
    if (!file) {
      const code = await disassembleRange(image.base, image.base + image.size - 1);
      return { key, edition, image, file, listing: buildAssembly(code) };
    }
    const source = await api.get<SourceDto>(`/source?image=${encodeURIComponent(image.id)}&file=${encodeURIComponent(file)}`);
    const addresses = source.lines.flatMap((line) => line.addresses);
    const code =
      addresses.length === 0
        ? []
        : await disassembleRange(Math.min(...addresses), Math.max(...addresses), (line) => line.file?.toLowerCase() !== file.toLowerCase());
    // The text of an assembly file already is the assembly.
    return { key, edition, image, file, listing: buildSource(source, code, language === 'both' && !isAssemblyFile(file)) };
  });
}

/** Memory that belongs to no known program. */
export function openLoose(address: number): Promise<Paper> {
  const key = `@${address}`;
  const { edition } = usePrograms.getState();
  return remember(key, async () => ({ key, edition, image: null, file: null, listing: buildAssembly(await disassemble(address, 200)) }));
}

function remember(key: string, load: () => Promise<Paper>): Promise<Paper> {
  let paper = papers.get(key);
  if (!paper) {
    paper = load();
    papers.set(key, paper);
    paper.catch(() => papers.delete(key));
  }
  return paper;
}

/**
 * TernDOS shows its assembly as it stands in memory, but whoever has just written a program for the bare machine wants to see it
 * the way it was written, with the comments.
 */
const shownAs = (language: Language, image: ImageDto | null): Language => (language === 'both' && image?.path.startsWith('BARE\\') ? 'c' : language);

/** Whether this paper is the best one for an address that is on it. */
export function isBest(paper: Paper, wanted: Language, address: number): boolean {
  const language = shownAs(wanted, paper.image);
  if (paper.file !== null) {
    return language !== 'asm' && paper.key.includes(`|${language}|`);
  }
  const source = hasSource(paper.listing, address, language);
  return source === null || missing.has(`${paper.image?.id}|${source}`);
}

/** The paper that shows an address: its source file when there is one and it is wanted, otherwise assembly. */
export async function paperFor(address: number, wanted: Language, file?: string | null): Promise<Paper> {
  const image = imageAt(usePrograms.getState().images, address);
  const language = shownAs(wanted, image);
  if (!image) {
    return openLoose(address);
  }
  if (language !== 'asm') {
    const known = file === undefined ? (await disassemble(address, 1))[0].file : file;
    if (known && !missing.has(`${image.id}|${known}`) && !(language === 'both' && isAssemblyFile(known))) {
      try {
        return await openPaper(image, known, language);
      } catch {
        // Some programs come without their sources. Their assembly is always there.
        missing.add(`${image.id}|${known}`);
      }
    }
  }
  return openPaper(image, null, 'asm');
}

/** Turns "main", "main+4", "42" or "0t1T0" into an address. `near` is the program the user looks at. */
export function findAddress(text: string, number: (text: string) => number | null, near: ImageDto | null = null): number | null {
  const plain = number(text);
  if (plain !== null) {
    return plain;
  }
  const match = /^([A-Za-z_.][\w.]*)(?:\s*\+\s*(\d+))?$/.exec(text.trim());
  const { images } = usePrograms.getState();
  const address = match && symbolAddress(images, match[1], near ?? imageAt(images, useMachine.getState().cpu?.pc ?? 0));
  return address === null ? null : address + Number(match?.[2] ?? 0);
}

/** Like findAddress. Global variables, registers and sums such as [FP+4] are worked out by the server. */
export async function findPlace(text: string, number: (text: string) => number | null, near: ImageDto | null = null): Promise<number | null> {
  const address = findAddress(text, number, near);
  if (address !== null) {
    return address;
  }
  const { value, error } = await api.get<EvaluateResult>(`/evaluate?expression=${encodeURIComponent(text.trim())}`);
  return error === null ? value : null;
}

/** Where the kernel puts a process to sleep because a lock is taken. */
export async function queuePoint(): Promise<number | null> {
  const lock = usePrograms.getState().images.find((image) => image.id === 'kernel')?.functions.find((item) => item.name === 'lock');
  return lock ? ((await disassemble(lock.address, 60)).find((line) => /^CALL\s+sleep_on$/.test(line.text))?.address ?? null) : null;
}
