import type { Trit } from '../net/protocol';
import type { PictureBuffer } from '../screen/picture';
import { colourOf } from './beam';

/** The beam of docs/spec/02-machine.md. VideoBeam in the machine has the same numbers. */
export const LINES = 525;
export const PICTURE_LINES = 486;
/** The part of a line that carries the picture. */
export const PICTURE_SHARE = 0.8;
export const CYCLES_PER_FRAME = 83_349;
const STEPS_PER_LINE = 3969;
const CYCLES_PER_LINE = CYCLES_PER_FRAME / LINES;
const BLINK_FRAMES = 16;
/** The crystal of the board gives 5 cycles in a microsecond. */
const CYCLES_PER_US = 5;
export const LINE_US = CYCLES_PER_LINE / CYCLES_PER_US;
export const FRAME_MS = CYCLES_PER_FRAME / CYCLES_PER_US / 1000;

/** The words under the traces. The times are those of the crystal, whatever speed is set, so they say so. */
export function axisWords(span: 'line' | 'frame', pause: number): [string, string] {
  if (span === 'frame') {
    return ['Picture, 486 lines. SYNC falls to − after each of them', 'Pause, 39 lines'];
  }
  return pause === 0
    ? ['', 'Pause at the end of the picture: this line shows nothing']
    : [`Picture, 25.4 µs at ${CYCLES_PER_US} MHz`, 'Pause, 6.4 µs'];
}

/** A time with three digits that count. */
export function duration(seconds: number): string {
  const [unit, factor] = seconds < 0.001 ? ['µs', 1e6] : seconds < 1 ? ['ms', 1000] : ['s', 1];
  return `${Number((seconds * factor).toPrecision(3)).toLocaleString('en')} ${unit}`;
}

/** Drawings of a trace are 1000 wide and 26 high: 27 heights from full (0) to off (26). */
export const TRACE_WIDTH = 1000;
export const TRACE_HEIGHT = 26;
const PICTURE_WIDTH = TRACE_WIDTH * PICTURE_SHARE;

/** Cursor and blinking characters are seen for 16 frames and then dark for 16. The frames are those that the cycles make, so a machine that stands still does not blink. */
export const blinkIsOn = (cycle: number): boolean => Math.floor(cycle / CYCLES_PER_FRAME / BLINK_FRAMES) % 2 === 0;

export interface Place {
  /** Dot of the picture, counted from the left, or null in a pause. */
  dot: number | null;
  sync: Trit;
  /** Since the line began. */
  us: number;
  cycles: number;
}

/** What the beam does when this part of a line is over. */
export function placeAt(line: number, along: number, dots: number): Place {
  // 3,969 steps to a line. Counted in whole numbers, a place on the edge of two dots cannot fall back to the one before.
  const step = Math.round(along * STEPS_PER_LINE);
  const sync = line >= PICTURE_LINES ? 1 : along >= PICTURE_SHARE ? -1 : 0;
  return {
    dot: sync === 0 ? Math.min(dots - 1, Math.floor((step * 5 * dots) / (4 * STEPS_PER_LINE))) : null,
    sync,
    us: along * LINE_US,
    cycles: along * CYCLES_PER_LINE,
  };
}

/** Red, green or blue (0, 1, 2) of a colour of nine trits, -13 to 13. */
export function partOf(colour: number, wire: number): number {
  const rest = Math.round(colour / 27);
  if (wire === 2) {
    return colour - rest * 27;
  }
  const red = Math.round(rest / 27);
  return wire === 0 ? red : rest - red * 27;
}

/** What the monitor makes of three trits for its electron gun: 27 steps from 0 to 0.7 V. */
export const voltsOf = (part: number): number => ((part + 13) / 26) * 0.7;

/** Row of the picture that a line of the beam shows. A picture with fewer rows is stretched. */
export const rowOf = (line: number, rows: number): number => Math.floor((line * rows) / PICTURE_LINES);

/** The colours that a line sends, dot by dot, or null for the lines of the vertical pause. */
export function lineDots(buffer: PictureBuffer, line: number): Int16Array | null {
  if (line >= PICTURE_LINES) {
    return null;
  }
  const from = rowOf(line, buffer.height) * buffer.width;
  return Int16Array.from(buffer.pixels.subarray(from, from + buffer.width), colourOf);
}

/** The voltage of one colour wire over a line. */
export function stepPath(dots: Int16Array | null, wire: number): string {
  let height = TRACE_HEIGHT;
  let path = '';
  dots?.forEach((colour, i) => {
    const next = 13 - partOf(colour, wire);
    if (i === 0) {
      path = `M0 ${next}`;
    } else if (next !== height) {
      path += `H${Number(((i * PICTURE_WIDTH) / dots.length).toFixed(2))}V${next}`;
    }
    height = next;
  });
  if (height !== TRACE_HEIGHT) {
    path += `H${PICTURE_WIDTH}V${TRACE_HEIGHT}`;
  }
  return `${path || `M0 ${TRACE_HEIGHT}`}H${TRACE_WIDTH}`;
}

export interface LineSum {
  low: number[];
  high: number[];
  mean: number[];
}

/** Lowest, highest and mean step of each wire, for the 486 lines of the picture. */
export function frameSums(buffer: PictureBuffer): LineSum[] {
  let row = -1;
  let sum: LineSum = { low: [], high: [], mean: [] };
  return Array.from({ length: PICTURE_LINES }, (_, line) => {
    if (rowOf(line, buffer.height) !== row) {
      row = rowOf(line, buffer.height);
      const dots = lineDots(buffer, line) as Int16Array;
      const [low, high, mean] = [[13, 13, 13], [-13, -13, -13], [0, 0, 0]];
      for (const colour of dots) {
        for (let wire = 0; wire < 3; wire++) {
          const part = partOf(colour, wire);
          low[wire] = Math.min(low[wire], part);
          high[wire] = Math.max(high[wire], part);
          mean[wire] += part;
        }
      }
      sum = { low, high, mean: mean.map((total) => total / dots.length) };
    }
    return sum;
  });
}

const frameX = (line: number): number => Number(((line * TRACE_WIDTH) / LINES).toFixed(2));

/** The room between the lowest and the highest voltage of every line, as a closed shape over a whole frame. */
export function framePath(sums: LineSum[], wire: number): string {
  const top = sums.map((sum, line) => `L${frameX(line)} ${13 - sum.high[wire]}H${frameX(line + 1)}`).join('');
  const back = sums.map((sum, line) => `L${frameX(line + 1)} ${13 - sum.low[wire]}H${frameX(line)}`).reverse().join('');
  return `M0 ${TRACE_HEIGHT}${top}${back}Z`;
}

export const meanPath = (sums: LineSum[], wire: number): string =>
  sums.map((sum, line) => `${line === 0 ? 'M' : 'L'}${frameX(line + 0.5)} ${(13 - sum.mean[wire]).toFixed(2)}`).join('');
