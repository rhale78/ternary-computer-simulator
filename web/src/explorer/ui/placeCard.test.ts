import { describe, expect, it } from 'vitest';
import { placeCard, type Line } from './placeCard';

const card = { w: 260, h: 160 };
const view = { w: 1000, h: 700 };

describe('the place of a card', () => {
  it('is inside the view and never under the pointer', () => {
    for (let x = 0; x <= view.w; x += 25) {
      for (let y = 0; y <= view.h; y += 25) {
        const at = placeCard({ x, y }, card, view, []);
        expect(at.x).toBeGreaterThanOrEqual(0);
        expect(at.y).toBeGreaterThanOrEqual(0);
        expect(at.x + card.w).toBeLessThanOrEqual(view.w);
        expect(at.y + card.h).toBeLessThanOrEqual(view.h);
        expect(x > at.x && x < at.x + card.w && y > at.y && y < at.y + card.h).toBe(false);
      }
    }
  });

  it('leaves the wire free', () => {
    const corner: Line[] = [[100, 300, 500, 300], [500, 300, 500, 600]];
    const at = placeCard({ x: 480, y: 300 }, card, view, corner);
    expect(at.y + card.h).toBeLessThan(300);
  });

  it('leaves a wire free that turns around the pointer', () => {
    // As met in the drawings of the processor: a staircase, and a net that leaves in all four directions.
    const stairs: Line[] = [[200, 505, 420, 505], [420, 505, 420, 200], [210, 505, 210, 690], [210, 600, 700, 600]];
    const cross: Line[] = [[300, 350, 700, 350], [500, 150, 500, 550]];
    const covered = (at: { x: number; y: number }, lines: Line[]): boolean =>
      lines.some(([a, b, c, d]) => Math.max(a, c) > at.x && Math.min(a, c) < at.x + card.w && Math.max(b, d) > at.y && Math.min(b, d) < at.y + card.h);
    expect(covered(placeCard({ x: 210, y: 505 }, card, view, stairs), stairs)).toBe(false);
    expect(covered(placeCard({ x: 500, y: 350 }, card, view, cross), cross)).toBe(false);
    const comb: Line[] = [[0, 350, 1000, 350], ...Array.from({ length: 5 }, (_, i): Line => [300 + i * 100, 200, 300 + i * 100, 500])];
    const at = placeCard({ x: 500, y: 350 }, card, view, comb);
    expect(covered(at, comb)).toBe(false);
    // Still near.
    expect(Math.hypot(at.x + card.w / 2 - 500, at.y + card.h / 2 - 350)).toBeLessThan(420);
  });

  it('stays on its side while the pointer follows a wire', () => {
    const line: Line[] = [[0, 300, 1000, 300]];
    let side = 1;
    for (let x = 100; x < 700; x += 5) {
      side = placeCard({ x, y: 300 }, card, view, line, side).side;
      expect(side).toBe(1);
    }
  });
});
