import type { Passage } from './pipeline';

/** Classes kind-0 to kind-4 in debugger.css. */
const COLOURS = 5;
const MOST = 2000;
const colours = new Map<number, number>();

/**
 * An instruction keeps its colour while it is on show, and differs from the ones around it. Those that are in the
 * pipeline now always differ: after a jump the younger one gives way. The map is shared, so that and the drawing of the processor paint the same instruction alike.
 */
export function coloursFor(rows: readonly Passage[], present: readonly (number | null)[] = []): ReadonlyMap<number, number> {
  if (colours.size > MOST) {
    colours.clear();
  }
  rows.forEach(({ address }, i) => {
    if (!colours.has(address)) {
      const near = rows.slice(Math.max(0, i - COLOURS + 1), i + COLOURS - 1).map((row) => colours.get(row.address));
      const free = [0, 1, 2, 3, 4].map((step) => (i + step) % COLOURS).find((colour) => !near.includes(colour));
      colours.set(address, free ?? i % COLOURS);
    }
  });
  const taken = new Map<number, number>();
  for (const address of present.toReversed()) {
    if (address !== null) {
      const colour = colours.get(address) ?? 0;
      if ((taken.get(colour) ?? address) !== address) {
        const others = present.map((other) => (other === null ? null : colours.get(other)));
        colours.set(address, [0, 1, 2, 3, 4].find((free) => !others.includes(free) && !taken.has(free)) ?? colour);
      }
      taken.set(colours.get(address)!, address);
    }
  }
  return colours;
}
