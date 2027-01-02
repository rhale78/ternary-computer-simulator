import type { ImageDto, OsBlock } from '../../net/protocol';
import { LIBRARY } from './system';

export interface Region {
  name: string;
  first: number;
  last: number;
  help: string;
}

const VRAM = 1_594_323;
const GRAPHICS = VRAM + 19_683;
/** The fine picture begins with the first tryte of video memory, the text pages of the three consoles end with the last ones. */
const FINE = VRAM - 88_573;
export const CONSOLE_TEXT = VRAM + 75_452;
const CONSOLE_PAGE = 4374;
const KERNEL_LOW = -797_161;
const KERNEL_LOAD = -729_360;
const PROGRAMS = 729;
export const UPPER_LOW = 2_391_485;

/** Everything the address bus can reach, lowest address first. */
export const REGIONS: readonly Region[] = [
  { name: 'ROM', first: -1_604_164, last: -1_584_482, help: 'Holds the BIOS. It keeps its content without power and cannot be written.' },
  { name: 'RAM', first: KERNEL_LOW, last: 797_161, help: 'Negative addresses belong to the kernel, positive ones to programs.' },
  { name: 'Video memory', first: 1_505_750, last: 1_682_896, help: 'What stands here appears on the screen.' },
  { name: 'Upper RAM', first: UPPER_LOW, last: 7_174_453, help: 'Memory for programs that do not fit into the RAM. Only the large caches keep it, so with the small ones programs are slower there.' },
];

export const regionOf = (address: number): Region | null => REGIONS.find((region) => address >= region.first && address <= region.last) ?? null;

export const imageAt = (images: readonly ImageDto[], address: number): ImageDto | null =>
  images.findLast((image) => address >= image.base && address < image.base + image.size) ?? null;

export function nearestSymbol(images: readonly ImageDto[], address: number): { name: string; offset: number; image: ImageDto } | null {
  const image = imageAt(images, address);
  let best: ImageDto['functions'][number] | null = null;
  for (const symbol of image?.functions ?? []) {
    if (symbol.address <= address && (!best || symbol.address >= best.address)) {
      best = symbol;
    }
  }
  return image && best ? { name: best.name, offset: address - best.address, image } : null;
}

/** Where reading a program begins: at its own first function. `_start` belongs to the library and only calls main. */
export function entryOf(image: ImageDto): number {
  for (const name of ['main', 'kmain', '_start']) {
    const symbol = image.functions.find((item) => item.name === name);
    if (symbol) {
      return symbol.address;
    }
  }
  return image.base;
}

/** The address of a function. Many programs have the same names; the one in `near` is meant first. */
export function symbolAddress(images: readonly ImageDto[], name: string, near: ImageDto | null): number | null {
  const order = near ? [near, ...images.filter((image) => image.id !== near.id)] : images;
  for (const exact of [true, false]) {
    for (const image of order) {
      const symbol = image.functions.find((item) => (exact ? item.name === name : item.name.toLowerCase() === name.toLowerCase()));
      if (symbol) {
        return symbol.address;
      }
    }
  }
  return null;
}

export const symbolText = (name: string, offset: number): string => (offset === 0 ? name : `${name}+${offset}`);

/** What an address is used for, in words. */
export function placeOfAddress(address: number, images: readonly ImageDto[], os: OsBlock | null, stackPointer: number): string {
  const region = regionOf(address);
  if (!region) {
    return 'nothing is connected here; it reads as 0';
  }
  if (address === 0) {
    return 'address 0 is never used, so that NULL means nothing';
  }
  const symbol = nearestSymbol(images, address);
  if (symbol) {
    return `${symbolText(symbol.name, symbol.offset)} in ${symbol.image.name}`;
  }
  if (region.name === 'Video memory') {
    const cell = Math.floor((address - CONSOLE_TEXT) / 2);
    const page = Math.floor((address - CONSOLE_TEXT) / CONSOLE_PAGE);
    const inPage = cell - (page * CONSOLE_PAGE) / 2;
    return page >= 0 && page < 3 && inPage < 2000
      ? `text of console ${page + 1}, column ${(inPage % 80) + 1}, row ${Math.floor(inPage / 80) + 1}`
      : address >= GRAPHICS && address < GRAPHICS + 243 * 162
        ? `graphics pixel, column ${(address - GRAPHICS) % 243}, row ${Math.floor((address - GRAPHICS) / 243)}`
        : address < FINE + 216 * 486
          ? `fine graphics, row ${Math.floor((address - FINE) / 216)}, pixels ${((address - FINE) % 216) * 3} to ${((address - FINE) % 216) * 3 + 2}`
          : 'video memory that is not on a screen';
  }
  if (region.name === 'ROM') {
    return 'unused ROM';
  }
  if (address < KERNEL_LOAD) {
    return address < -780_000 ? 'BIOS variables and boot stack' : 'unused RAM below the kernel';
  }
  if (address < 0) {
    return 'kernel heap: stacks of processes and disk cache';
  }
  if (address < PROGRAMS) {
    return 'kept free, so that a wrong pointer near NULL hits nothing';
  }
  const block = os?.memory.blocks.find((candidate) => address >= candidate.address && address < candidate.address + candidate.size);
  if (!block) {
    return 'memory for programs';
  }
  if (block.owner === null) {
    return 'free memory';
  }
  if (block.owner === LIBRARY) {
    return 'a shared library: code that several programs use';
  }
  const owner = os?.processes.find((process) => process.pid === block.owner);
  const who = `${owner?.name ?? 'a program'}, process ${block.owner}`;
  if (owner && address >= owner.base && address < owner.base + owner.size) {
    const stack = stackPointer > owner.base && stackPointer < owner.base + owner.size && address >= stackPointer;
    return stack ? `stack of ${who}` : `variables, stack and free space of ${who}`;
  }
  return `memory that ${who}, asked for`;
}
