import { describe, expect, it } from 'vitest';
import shared from '../../../tests/shared/beam.json';
import { SCREEN_HEADER } from '../net/protocol';
import { PictureBuffer } from '../screen/picture';
import { colourOf } from './beam';

const PARTS = [-13, 0, 13];
type Scene = (typeof shared.scenes)[number];

/** The screen block of a scene, made by the rules that tests/shared/beam.json gives in words. */
export function blockOf(scene: Scene): Int16Array {
  let x = scene.seed;
  const next = (): number => {
    x = (Math.imul(x, 1103515245) + 12345) & 0x7fffffff;
    return ((x >> 8) % 19683) - 9841;
  };
  const block = new Int16Array(SCREEN_HEADER + [4000, 243 * 162, 216 * 486][scene.mode]);
  block.set([scene.mode, scene.cursor, scene.shape, -13]);
  for (let i = 0; i < 27; i++) {
    block[8 + i] = scene.randomPalette ? next() : PARTS[Math.floor(i / 9)] * 729 + PARTS[Math.floor(i / 3) % 3] * 27 + PARTS[i % 3];
  }
  for (let i = SCREEN_HEADER; i < block.length; i++) {
    const value = next();
    const above = value + 9841;
    block[i] = scene.mode !== 0 || (i - SCREEN_HEADER) % 2 === 1 || above % 10 === 0 ? value : 32 + (above % 95);
  }
  return block;
}

describe('the beam', () => {
  it.each(shared.scenes)('sends the picture that the page paints: $name', (scene) => {
    const buffer = new PictureBuffer();
    buffer.draw(blockOf(scene), scene.blinkOn);
    let checksum = 2166136261;
    for (const pixel of buffer.pixels) {
      checksum = Math.imul(checksum ^ (colourOf(pixel) + 9841), 16777619);
    }
    expect(checksum >>> 0).toBe(scene.checksum);
  });
});
