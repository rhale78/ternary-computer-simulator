import { describe, expect, it } from 'vitest';
import { SCREEN_HEADER } from '../net/protocol';
import { PictureBuffer } from '../screen/picture';
import { axisWords, blinkIsOn, duration, frameSums, FRAME_MS, LINE_US, lineDots, partOf, placeAt, rowOf, stepPath, voltsOf } from './model';

const BLACK = -9841;

describe('time on the cable', () => {
  it('follows from the clock of the board', () => {
    expect(LINE_US).toBeCloseTo(31.752, 6);
    expect(FRAME_MS).toBeCloseTo(16.6698, 6);
  });

  it('is told in the unit that fits', () => {
    expect([0.000031752, 0.0166698, 0.15876, 83.349].map(duration)).toEqual(['31.8 µs', '16.7 ms', '159 ms', '83.3 s']);
  });

  it('blinks with the frames that the cycles make, as VideoBeam does', () => {
    expect([0, 16 * 83_349 - 1, 16 * 83_349, 32 * 83_349].map(blinkIsOn)).toEqual([true, true, false, true]);
  });

  it('says what the beam does at a place of the line', () => {
    expect(placeAt(10, 0, 720)).toEqual({ dot: 0, sync: 0, us: 0, cycles: 0 });
    expect(placeAt(10, 0.4, 720)).toMatchObject({ dot: 360, sync: 0 });
    for (let cycle = 0; cycle < 3174; cycle++) {
      expect(placeAt(10, cycle / 3969, 720).dot, `cycle ${cycle}`).toBe(Math.floor((cycle * 5 * 720) / (4 * 3969)));
    }
    expect(placeAt(10, 0.7999, 720)).toMatchObject({ dot: 719, sync: 0 });
    expect(placeAt(10, 0.8, 720)).toMatchObject({ dot: null, sync: -1 });
    expect(placeAt(485, 0.9, 720)).toMatchObject({ dot: null, sync: -1 });
    expect(placeAt(486, 0.1, 720)).toMatchObject({ dot: null, sync: 1 });
    expect(placeAt(10, 0.5, 720).us).toBeCloseTo(15.876, 6);
    expect(placeAt(10, 0.5, 720).cycles).toBeCloseTo(79.38, 6);
  });
});

describe('colours as voltages', () => {
  it('takes the three parts out of nine trits and makes 27 steps of them', () => {
    const colour = 729 * -13 + 27 * 5 + 13;
    expect([0, 1, 2].map((wire) => partOf(colour, wire))).toEqual([-13, 5, 13]);
    expect([-13, 0, 13].map(voltsOf)).toEqual([0, 0.35, 0.7]);
  });

  it('draws steps, one line per run of equal dots, and goes to black in the pause', () => {
    expect(stepPath(Int16Array.of(BLACK, BLACK, 9841, 9841), 0)).toBe('M0 26H400V0H800V26H1000');
    // The last dot is black already.
    expect(stepPath(Int16Array.of(9841, BLACK), 1)).toBe('M0 0H400V26H1000');
    expect(stepPath(null, 2)).toBe('M0 26H1000');
  });
});

describe('the lines of a picture', () => {
  const picture = new Int16Array(SCREEN_HEADER + 243 * 162).fill(BLACK);
  picture.fill(0, 0, SCREEN_HEADER);
  picture[0] = 1;
  picture[SCREEN_HEADER + 243 * 161] = 729 * 13;
  const buffer = new PictureBuffer();
  buffer.draw(picture, true);

  it('stretch the rows of the mode over the 486 lines that are seen', () => {
    expect([0, 1, 2, 485].map((line) => rowOf(line, 400))).toEqual([0, 0, 1, 399]);
    expect([0, 2, 3, 485].map((line) => rowOf(line, 162))).toEqual([0, 0, 1, 161]);
    expect(rowOf(485, 486)).toBe(485);
  });

  it('are the dots of the painter, and nothing in the pause of the frame', () => {
    expect([...lineDots(buffer, 483)!.subarray(0, 2)]).toEqual([729 * 13, BLACK]);
    expect(lineDots(buffer, 482)![0]).toBe(BLACK);
    expect(lineDots(buffer, 486)).toBeNull();
  });

  it('are summed up for the picture of a whole frame', () => {
    const sums = frameSums(buffer);
    expect(sums).toHaveLength(486);
    expect(sums[0]).toEqual({ low: [-13, -13, -13], high: [-13, -13, -13], mean: [-13, -13, -13] });
    expect(sums[485].high).toEqual([13, 0, 0]);
    expect(sums[485].mean[0]).toBeCloseTo(-13 + 26 / 243, 6);
  });
});

it('says for which speed the times under the traces are', () => {
  expect(axisWords('line', 0.8)).toEqual(['Picture, 25.4 µs at 5 MHz', 'Pause, 6.4 µs']);
  expect(axisWords('line', 0)[0]).toBe('');
  expect(axisWords('frame', 0.9)).toEqual(['Picture, 486 lines. SYNC falls to − after each of them', 'Pause, 39 lines']);
});
