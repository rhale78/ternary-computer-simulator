import { describe, expect, it } from 'vitest';
import { film } from './film';
import { beginTrack, comparedWith, continueTrack, fateOf, isFresh, type Track } from './flow';
import { addressIn, occupied, textIn, type Moment, type Stage } from './moment';

const FILMS = ['arithmetic', 'memory', 'jumps', 'calls', 'multiply', 'special', 'noforward', 'unpiped', 'interrupt', 'waiting', 'corners', 'late'] as const;
const walk = (frames: Moment[], from: number): Track =>
  frames.slice(from + 1).reduce((track, now, i) => continueTrack(track, frames[from + i]!, now, () => ''), beginTrack(frames[from]!, ''));
const letters = (track: Track): string => track.steps.map((step) => 'FDEMW'[step.stage]).join('');

describe('where instructions go', () => {
  it('foretells the next cycle of every film', () => {
    for (const name of FILMS) {
      const frames = film(name);
      for (let i = 0; i + 1 < frames.length; i++) {
        for (const stage of [1, 2, 3, 4] as Stage[]) {
          const [here, there] = [frames[i]!, frames[i + 1]!];
          const comes = fateOf(here, (stage - 1) as Stage) === 'moves' ? addressIn(here, (stage - 1) as Stage) : fateOf(here, stage) === 'stays' ? addressIn(here, stage) : null;
          const replaced = stage === 2 && fateOf(here, 1) === 'replaced';
          expect(occupied(there, stage), `${name} ${i} ${stage}`).toBe(comes !== null || replaced);
          if (comes !== null) {
            expect(addressIn(there, stage), `${name} ${i} ${stage}`).toBe(comes);
          }
        }
      }
    }
  });
});

describe('following one instruction', () => {
  const start = (name: (typeof FILMS)[number], text: string): Track => {
    const frames = film(name);
    return walk(frames, frames.findIndex((moment) => textIn(moment, 0) === text));
  };
  it('goes with it through the five stages', () => {
    expect(start('arithmetic', 'ADD A, 1')).toMatchObject({ end: 'done', stage: null, text: 'ADD A, 1' });
    expect(letters(start('arithmetic', 'ADD A, 1'))).toBe('FDEMW');
  });
  it('waits with it', () => {
    expect(letters(start('memory', 'ADD C, C'))).toBe('FDDDDEMW');
    expect(letters(start('unpiped', 'ADD A, 1'))).toBe('FDEMW');
  });
  it('sees it thrown away', () => {
    expect(start('special', 'NOP')).toMatchObject({ end: 'dropped' });
  });
  it('can begin where only Fetch has something to do', () => {
    const frames = film('arithmetic');
    expect(frames.map(isFresh).indexOf(true)).toBe(0);
    expect(isFresh(frames[3]!)).toBe(false);
  });
  it('gives up when the machine has jumped ahead', () => {
    const frames = film('arithmetic');
    const far = { ...frames[9]!, cycle: frames[0]!.cycle + 5000 };
    expect(continueTrack(beginTrack(frames[0]!, ''), frames[0]!, far, () => '')).toMatchObject({ stage: null, end: 'lost' });
  });
});

describe('what a moment is compared with', () => {
  const [a, b, c] = film('arithmetic') as [Moment, Moment, Moment];
  it('is the cycle before, also while the clock goes on by quarters', () => {
    expect(comparedWith(b, a, null, false)).toBe(a);
    expect(comparedWith({ ...b }, b, a, false)).toBe(a);
  });
  it('is nothing after the machine went back in time or ran fast', () => {
    expect(comparedWith(a, c, b, false)).toBeNull();
    expect(comparedWith(b, a, null, true)).toBeNull();
    expect(comparedWith(a, null, null, false)).toBeNull();
  });
});
