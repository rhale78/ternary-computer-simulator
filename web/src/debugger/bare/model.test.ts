import { describe, expect, it } from 'vitest';
import { EMPTY, isOpenable, placeOf, rangeOfLine, requestOf } from './model';

describe('the bare machine dialog', () => {
  it('sends only what was filled in', () => {
    expect(requestOf({ ...EMPTY, name: 'A.ASM', text: 'HLT' })).toEqual({ name: 'A.ASM', text: 'HLT' });
    expect(requestOf({ ...EMPTY, name: 'A.ASM', text: 'HLT', address: ' 5000 ', start: ' main ' })).toEqual({ name: 'A.ASM', text: 'HLT', address: '5000', start: 'main' });
  });

  it('says where the program starts from, unless that is the memory', () => {
    expect(requestOf({ ...EMPTY, name: 'A.ASM', text: 'HLT', from: 'disk' })).toEqual({ name: 'A.ASM', text: 'HLT', from: 'disk' });
    expect(requestOf({ ...EMPTY, name: 'A.ASM', text: 'HLT', from: 'memory' })).toEqual({ name: 'A.ASM', text: 'HLT' });
  });

  it('sends a translated program as the file it is', () => {
    expect(requestOf({ ...EMPTY, name: 'A.EXE', text: 'old', program: { path: 'H:\\A.EXE' } })).toEqual({ name: 'A.EXE', path: 'H:\\A.EXE' });
    expect(requestOf({ ...EMPTY, name: 'A.EXE', program: { base64: 'AAAA' } })).toEqual({ name: 'A.EXE', base64: 'AAAA' });
  });

  it('finds the line of a mistake', () => {
    expect(rangeOfLine('one\ntwo\nthree', 2)).toEqual([4, 7]);
    expect(rangeOfLine('one\ntwo\nthree', 3)).toEqual([8, 13]);
    expect(rangeOfLine('one', 9)).toEqual([3, 3]);
  });

  it('says where the program stands', () => {
    const bare = { name: 'A.ASM', path: 'BARE\\A.ASM', base: 1000, size: 17, start: 1000, stack: 1000, wasOn: true, from: 'memory' as const };
    expect(placeOf(bare)).toBe('17 trytes from address 1,000');
    expect(placeOf({ ...bare, size: 1, base: -5, start: 3 })).toBe('1 tryte from address -5, start at 3');
    expect(placeOf({ ...bare, from: 'disk' })).toBe('17 trytes from address 1,000, loaded from a disk by the BIOS');
    expect(placeOf({ ...bare, from: 'rom' })).toBe('17 trytes from address 1,000, copied there from the ROM');
  });

  it('offers files that can be loaded', () => {
    expect(['A.ASM', 'b.exe', 'c.Txt', 'D.C', 'E', 'F.SYM'].filter(isOpenable)).toEqual(['A.ASM', 'b.exe', 'c.Txt']);
  });
});
