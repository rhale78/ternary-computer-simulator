import recorded from '../fixture/films.fixture.json';
import type { CellDto } from '../../net/protocol';
import type { Moment } from './moment';
import type { Levels } from './signals';

/** Real cycles of small programs, recorded by fixture/record.mjs. For tests only. */
type FilmName = keyof typeof recorded.films;

export function film(name: FilmName): Moment[] {
  let levels = {} as Levels;
  return recorded.films[name].frames.map((frame) => {
    levels = { ...levels, ...(frame.levels as Partial<Levels>) };
    return { cycle: frame.cycle, levels, pipeline: frame.pipeline as Moment['pipeline'] };
  });
}

export const design = recorded.design;
export const cell = async (name: string): Promise<CellDto> => (recorded.cells as unknown as Record<string, CellDto>)[name]!;
export const sample = recorded.sample as Record<string, string>;
export const sampleValues = recorded.sampleValues as Levels;
