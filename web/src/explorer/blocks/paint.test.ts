import { describe, expect, it } from 'vitest';
import { smallName } from './paint';

describe('the name of a block that is small on the screen', () => {
  it('takes two lines where one would be too small to read', () => {
    expect(smallName('row decoder', 52, 110)!.lines).toEqual(['row', 'decoder']);
    expect(smallName('palette', 90, 40)!.lines).toEqual(['palette']);
    expect(smallName('clock registers', 120, 30)!.lines).toEqual(['clock registers']);
  });

  it('never leaves the block, and stays away when there is no room', () => {
    for (const [words, w, h] of [['character generator', 80, 40], ['bus driver', 60, 18], ['write driver', 40, 30]] as const) {
      const name = smallName(words, w, h);
      if (name) {
        expect(Math.max(...name.lines.map((line) => line.length)) * name.size * 0.54).toBeLessThanOrEqual(w);
        expect(name.lines.length * name.size).toBeLessThanOrEqual(h);
        expect(name.size).toBeGreaterThanOrEqual(7);
      }
    }
    expect(smallName('character generator', 20, 12)).toBeNull();
  });
});
