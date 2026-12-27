/** The clock slider has ten steps per decade from 1 Hz to 100 MHz. The position after the last one means "as fast as possible". */
const STEPS = [1, 1.2, 1.5, 2, 2.5, 3, 4, 5, 6, 8];
const DECADES = 8;

export const CLOCK_POSITIONS = DECADES * STEPS.length + 1;

/** Clock in Hz, or 0 for as fast as possible, which is also how the protocol writes it. */
export function clockAt(position: number): number {
  if (position >= CLOCK_POSITIONS) {
    return 0;
  }
  const decade = Math.floor(position / STEPS.length);
  return Math.round(STEPS[position % STEPS.length] * 10 ** decade * 10) / 10;
}

export function positionOf(hz: number): number {
  if (hz === 0) {
    return CLOCK_POSITIONS;
  }
  let best = 0;
  for (let position = 1; position < CLOCK_POSITIONS; position++) {
    if (Math.abs(Math.log(clockAt(position) / hz)) < Math.abs(Math.log(clockAt(best) / hz))) {
      best = position;
    }
  }
  return best;
}

/** At most three significant digits: 12.4 kHz. */
export function formatHz(hz: number): string {
  const rounded = Number(hz.toPrecision(3));
  if (rounded >= 1e9) {
    return `${rounded / 1e9} GHz`;
  }
  if (rounded >= 1e6) {
    return `${rounded / 1e6} MHz`;
  }
  if (rounded >= 1e3) {
    return `${rounded / 1e3} kHz`;
  }
  return `${rounded} Hz`;
}
