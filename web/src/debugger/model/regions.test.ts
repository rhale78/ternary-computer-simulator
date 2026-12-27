import { describe, expect, it } from 'vitest';
import type { ImageDto, OsBlock } from '../../net/protocol';
import { entryOf, nearestSymbol, placeOfAddress, regionOf, symbolAddress } from './regions';

const image: ImageDto = {
  id: 'p1',
  name: 'HELLO',
  path: 'H:\\HELLO.EXE',
  pid: 5,
  base: 1000,
  size: 500,
  files: [],
  functions: [
    { name: 'main', address: 1000 },
    { name: 'total', address: 1200 },
  ],
  data: [],
};
const os = {
  processes: [{ pid: 5, name: 'HELLO', base: 1000, size: 2000 }],
  memory: { total: 0, free: 0, blocks: [{ address: 992, size: 2008, owner: 5 }, { address: 3000, size: 700, owner: null }, { address: 3700, size: 50, owner: 5 }] },
} as unknown as OsBlock;

describe('names for addresses', () => {
  it('knows the hardware regions', () => {
    expect(regionOf(0)?.name).toBe('RAM');
    expect(regionOf(-1_594_323)?.name).toBe('ROM');
    expect(regionOf(1_594_323)?.name).toBe('Video memory');
    expect(regionOf(1_000_000)).toBeNull();
    expect(regionOf(2_391_484)).toBeNull();
    expect(regionOf(2_391_485)?.name).toBe('Upper RAM');
    expect(regionOf(7_174_453)?.name).toBe('Upper RAM');
    expect(regionOf(7_174_454)).toBeNull();
  });

  it('finds the symbol at or before an address', () => {
    expect(nearestSymbol([image], 1203)).toEqual({ name: 'total', offset: 3, image });
    expect(nearestSymbol([image], 5000)).toBeNull();
  });

  it('says in words what an address is used for', () => {
    expect(placeOfAddress(1203, [image], os, 0)).toBe('total+3 in HELLO');
    expect(placeOfAddress(1700, [image], os, 0)).toBe('variables, stack and free space of HELLO, process 5');
    expect(placeOfAddress(1700, [image], os, 1650)).toBe('stack of HELLO, process 5');
    expect(placeOfAddress(3100, [image], os, 0)).toBe('free memory');
    expect(placeOfAddress(3710, [image], os, 0)).toBe('memory that HELLO, process 5, asked for');
    expect(placeOfAddress(0, [image], os, 0)).toBe('address 0 is never used, so that NULL means nothing');
    expect(placeOfAddress(1_669_775, [], null, 0)).toBe('text of console 1, column 1, row 1');
    expect(placeOfAddress(1_669_775 + 4374 + 2 * 81 + 1, [], null, 0)).toBe('text of console 2, column 2, row 2');
    expect(placeOfAddress(1_505_750 + 216 + 1, [], null, 0)).toBe('fine graphics, row 1, pixels 3 to 5');
    expect(placeOfAddress(4_782_969, [], null, 0)).toBe('memory for programs');
    expect(placeOfAddress(900_000, [], null, 0)).toBe('nothing is connected here; it reads as 0');
  });
});

describe('finding places in programs', () => {
  const program = (id: string, base: number, names: string[]): ImageDto => ({ ...image, id, name: id, base, functions: names.map((name, i) => ({ name, address: base + i * 10 })) });
  const shell = program('shell', 5000, ['_start', 'main', 'find']);
  const bug = program('bug', 9000, ['_start', 'average', 'main']);

  it('opens a program at its own first function, not at the start code of the library', () => {
    expect(entryOf(bug)).toBe(9020);
    expect(entryOf(program('kernel', 100, ['_start', 'lock', 'kmain']))).toBe(120);
    expect(entryOf(program('plain', 100, ['loop', '_start']))).toBe(110);
    expect(entryOf(program('bare', 100, []))).toBe(100);
  });

  it('means the program on show when several have the same name', () => {
    expect(symbolAddress([shell, bug], 'main', bug)).toBe(9020);
    expect(symbolAddress([shell, bug], 'main', shell)).toBe(5010);
    expect(symbolAddress([shell, bug], 'main', null)).toBe(5010);
    expect(symbolAddress([shell, bug], 'average', shell)).toBe(9010);
    expect(symbolAddress([shell, bug], 'AVERAGE', shell)).toBe(9010);
    expect(symbolAddress([shell, bug], 'nothing', shell)).toBeNull();
  });
});
