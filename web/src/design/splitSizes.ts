/** Moves the border after pane `index` by a share of the whole; only its two neighbours change. */
export function moveBorder(sizes: readonly number[], index: number, by: number, min: number): number[] {
  const next = [...sizes];
  const both = sizes[index] + sizes[index + 1];
  next[index] = Math.max(min, Math.min(both - min, sizes[index] + by));
  next[index + 1] = both - next[index];
  return next;
}
