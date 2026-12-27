/** Byte of a pixel to the step it came from; toRgb of the page gives each of the 27 steps a byte of its own. */
const STEPS = new Int8Array(256);
for (let step = -13; step <= 13; step++) {
  STEPS[Math.round(((step + 13) * 255) / 26)] = step;
}

/** What a pixel of the page is on the wires: 729 red + 27 green + blue, each -13 to 13. */
export const colourOf = (pixel: number): number => 729 * STEPS[pixel & 255] + 27 * STEPS[(pixel >> 8) & 255] + STEPS[(pixel >> 16) & 255];
