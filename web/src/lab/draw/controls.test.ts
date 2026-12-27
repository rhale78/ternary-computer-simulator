import { describe, expect, it } from 'vitest';
import type { Part } from '../model/circuit';
import { advanced } from './controls';

const part = (type: string): Part => ({ id: 1, type, x: 0, y: 0, turn: 0, mirror: false, name: '' }) as Part;

describe('A part worked from the keyboard', () => {
  it('goes through its positions in both directions and begins again at the end', () => {
    for (const type of ['switch', 'level']) {
      expect([-1, 0, 1].map((value) => advanced(part(type), value, false)), type).toEqual([0, 1, -1]);
      expect([-1, 0, 1].map((value) => advanced(part(type), value, true)), type).toEqual([1, -1, 0]);
    }
    expect([-1, 1].map((value) => advanced(part('toggle'), value, false))).toEqual([1, -1]);
    expect(advanced(part('number'), 13, false)).toBe(13);
    expect(advanced(part('SUM'), 0, false)).toBeNull();
  });
});
