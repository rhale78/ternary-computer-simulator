import { describe, expect, it } from 'vitest';
import { lookOf } from '../draw/symbols';
import { ALL } from '../layout/fixtures';
import { DRAWN, outlineOf } from './drawn';

describe('the symbols in the legend', () => {
  it('explain every shape and every mark that a gate can have', () => {
    const explained = new Set(DRAWN.map(({ symbol }) => lookOf(symbol).shape));
    for (const symbol of ['inverter', 'min', 'max', 'xor', 'sum', 'mux3', 'isz', 'lead']) {
      expect(explained, symbol).toContain(lookOf(symbol).shape);
    }
    const marks = new Set(DRAWN.map(({ symbol }) => lookOf(symbol).mark));
    for (const symbol of ['nti', 'pti', 'sum', 'cons', 'any', 'mul', 'isz', 'lead', 'same', 'gate0']) {
      expect(marks, symbol).toContain(lookOf(symbol).mark);
    }
    for (const cell of ALL) {
      if (cell.kind === 'gate') {
        expect(explained, cell.name).toContain(lookOf(cell.symbol!).shape);
      }
    }
  });

  it('are drawn by the same strokes as on the canvas', () => {
    for (const { symbol, ternary } of DRAWN) {
      const { body, detail } = outlineOf(symbol, ternary);
      expect(body).toMatch(/^M/);
      expect(body + detail).not.toMatch(/NaN|undefined/);
    }
    // The thick back marks a ternary gate.
    expect(outlineOf('min', true).detail).not.toBe('');
    expect(outlineOf('and', false).detail).toBe('');
    // The binary XOR has a thin second line behind its back, so a ternary OR needs a solid one.
    const strokes = (symbol: string, ternary: boolean): number => outlineOf(symbol, ternary).detail.split('M').length - 1;
    expect(strokes('xor', false)).toBe(1);
    expect(strokes('max', true)).toBeGreaterThan(3);
    expect(strokes('min', true)).toBeGreaterThan(3);
  });
});
