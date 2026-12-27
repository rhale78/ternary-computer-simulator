import { useEffect, useMemo } from 'react';
import { create } from 'zustand';
import { parseNumber, toast } from '../../design';
import { api, ApiError } from '../../net/api';
import type { ImageDto } from '../../net/protocol';
import { useMachine } from '../../net/stores';
import { findPlace, useImages } from '../programs';
import { nearestSymbol, symbolText } from '../model/regions';
import { keyOf, offsetOf, readEntries, type EntryType, type MapEntry } from './model';

export type MachineTab = 'memory' | 'strings' | 'map' | 'stack' | 'watch' | 'stops';
/** What the fields for a new entry begin with. */
export interface NewEntry {
  at: string;
  type: EntryType;
  length: number | null;
}
/** An entry and where it is now. Null: this name or program is not in memory. */
export interface Place {
  entry: MapEntry;
  address: number | null;
}

interface MapState {
  tab: MachineTab;
  /** The program that the user chose, or null for the one that runs. */
  chosen: string | null;
  /** The program whose entries these are. */
  program: string | null;
  entries: MapEntry[];
  places: Place[];
  fresh: NewEntry | null;
}
export const useMap = create<MapState>(() => ({ tab: 'memory', chosen: null, program: null, entries: [], places: [], fresh: null }));

const problem = (error: unknown, what: string): void => toast({ level: 'error', text: `${what} ${error instanceof ApiError ? error.message : 'The simulator does not answer.'}` });

/** The program with the highest number was started last. */
export function programOf(images: readonly ImageDto[], chosen: string | null, bare: string | undefined): ImageDto | null {
  const wanted = chosen ?? bare;
  const named = wanted === undefined ? undefined : images.findLast((image) => image.name === wanted);
  return named ?? images.reduce<ImageDto | null>((best, image) => (image.pid !== null && image.pid > (best?.pid ?? -1) ? image : best), null);
}

/** Keeps the entries of the present program and their addresses up to date while a view shows them. */
export function useMemoryMap(): { image: ImageDto | null; images: ImageDto[] } {
  const images = useImages();
  const chosen = useMap((state) => state.chosen);
  const bare = useMachine((state) => state.status?.bare?.name);
  const image = useMemo(() => programOf(images, chosen, bare), [images, chosen, bare]);
  const program = image?.name ?? null;
  const entries = useMap((state) => state.entries);

  useEffect(() => {
    if (program === null || useMap.getState().program === program) {
      return;
    }
    useMap.setState({ program, entries: [], places: [] });
    api.get<unknown>(`/settings/${keyOf(program)}`).then(
      (saved) => useMap.getState().program === program && useMap.setState({ entries: readEntries(saved) }),
      // Who watches from another computer has no settings here.
      () => undefined,
    );
  }, [program]);

  useEffect(() => {
    let current = true;
    void Promise.all(entries.map(async (entry): Promise<Place> => ({ entry, address: await addressOf(entry.at, image) }))).then(
      (places) => current && useMap.setState({ places }),
    );
    return () => {
      current = false;
    };
  }, [entries, image]);
  return { image, images };
}

export async function addressOf(at: string, image: ImageDto | null): Promise<number | null> {
  const offset = offsetOf(at);
  if (offset !== null) {
    return image === null ? null : image.base + offset;
  }
  return findPlace(at, parseNumber, image).catch(() => null);
}

/** Writes a place so that it still means the same when the program is loaded somewhere else. */
export function describePlace(address: number, images: readonly ImageDto[], image: ImageDto | null): string {
  if (!image || address < image.base || address >= image.base + image.size) {
    return String(address);
  }
  const symbol = nearestSymbol(images, address);
  return symbol && symbol.offset === 0 && symbol.image.id === image.id ? symbolText(symbol.name, 0) : `+${address - image.base}`;
}

export function saveEntries(entries: MapEntry[]): void {
  const { program } = useMap.getState();
  if (program !== null) {
    useMap.setState({ entries });
    api.put<void>(`/settings/${keyOf(program)}`, { entries }).catch((error: unknown) => problem(error, 'The memory map was not saved.'));
  }
}

/** Opens the map with the fields filled in. */
export const nameThis = (fresh: NewEntry): void => useMap.setState({ fresh, tab: 'map' });
