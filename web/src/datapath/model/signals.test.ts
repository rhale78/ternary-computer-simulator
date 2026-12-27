import { describe, expect, it } from 'vitest';
import { cell, design, sample, sampleValues } from './film';
import { findPlaces, MODULES, readLevels, SIGNALS, valueOf } from './signals';

describe('the nets behind the drawing', () => {
  it('finds every signal in the design, at its real width', async () => {
    const places = await findPlaces(design.top, design.cpu, cell);
    expect(places.size).toBe(SIGNALS.length);
    expect(new Set(SIGNALS).size).toBe(SIGNALS.length);
    expect(places.get('core/fetch.PC')!.trits).toHaveLength(18);
    expect(places.get('core/fetchDecode.INSTR')!.trits).toHaveLength(27);
    expect(places.get('core/decode.ALU_OP')!.trits).toHaveLength(4);
    expect(places.get('core/control.REDIRECT')).toMatchObject({ module: 'core' });
  });

  it('says which signal is missing when the circuit has changed', async () => {
    const broken = async (name: string) => {
      const found = await cell(name);
      return { ...found, instances: found.instances?.filter((part) => part.name !== 'hazards') };
    };
    await expect(findPlaces(design.top, design.cpu, broken)).rejects.toThrow('core/hazards');
  });

  it('reads the same values out of the raw levels that the server sent', async () => {
    const places = await findPlaces(design.top, design.cpu, cell);
    expect(MODULES.every((module) => sample[module] !== undefined)).toBe(true);
    expect(readLevels(places, (module) => [...sample[module]!].map(Number))).toEqual(sampleValues);
    expect(readLevels(places, () => undefined)).toBeNull();
  });

  it('turns signs into numbers, and gives none for a wire that floats', () => {
    expect(valueOf('+-0')).toBe(6);
    expect(valueOf('0~')).toBeNull();
  });
});
