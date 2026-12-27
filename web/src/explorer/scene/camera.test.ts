import { describe, expect, it } from 'vitest';
import { Camera, path } from './camera';

function camera(): Camera {
  const c = new Camera();
  c.width = 1000;
  c.height = 600;
  c.world = { x: 0, y: 0, w: 2000, h: 1200 };
  c.jump({ x: 1000, y: 600, scale: 1 });
  return c;
}

describe('camera', () => {
  it('keeps the point under the pointer still while zooming', () => {
    const c = camera();
    const before = c.toWorld(200, 150);
    c.zoom(1.5, 200, 150, false);
    const after = c.toWorld(200, 150);
    expect(after[0]).toBeCloseTo(before[0], 9);
    expect(after[1]).toBeCloseTo(before[1], 9);
    expect(c.view.scale).toBeCloseTo(Math.exp(1.5), 9);
  });

  it('spreads wheel steps over several frames and arrives at the same place', () => {
    const c = camera();
    c.zoom(1, 700, 100, true);
    let frames = 0;
    while (c.tick(0)) {
      frames++;
    }
    expect(frames).toBeGreaterThan(5);
    expect(c.view.scale).toBeCloseTo(Math.E, 6);
  });

  it('flies from start to goal, over a height that shows both ends', () => {
    const from = { x: 100, y: 100, scale: 50 };
    const to = { x: 1800, y: 900, scale: 80 };
    const { at } = path(from, to, 1000);
    expect(at(0).x).toBeCloseTo(from.x, 6);
    expect(at(0).scale).toBeCloseTo(from.scale, 6);
    expect(at(1).x).toBeCloseTo(to.x, 4);
    expect(at(1).y).toBeCloseTo(to.y, 4);
    expect(at(1).scale).toBeCloseTo(to.scale, 4);
    expect(at(0.5).scale).toBeLessThan(5);
  });

  it('places things exactly at a hundred million pixels per unit', () => {
    const c = camera();
    c.jump({ x: 1234.5678901, y: 321.0987654, scale: 1e8 });
    const [x] = c.toWorld(501, 300);
    expect((x - c.view.x) * 1e8).toBeCloseTo(1, 1);
  });

  it('dives straight down without swaying', () => {
    const { at } = path({ x: 10, y: 10, scale: 1 }, { x: 10, y: 10, scale: 1e6 }, 1000);
    expect(at(0.5)).toEqual({ x: 10, y: 10, scale: expect.closeTo(1000, 3) as number });
  });

  it('fits things beside a panel that covers the right side', () => {
    const c = camera();
    c.inset = 300;
    c.jump(c.fit({ x: 500, y: 500, w: 100, h: 20 }, 1));
    expect(c.toWorld(0, 0)[0]).toBeCloseTo(500, 6);
    expect(c.toWorld(700, 0)[0]).toBeCloseTo(600, 6);
  });

  it('keeps clear of a bar along the top', () => {
    const c = camera();
    c.top = 100;
    c.jump(c.fit({ x: 500, y: 500, w: 10, h: 50 }, 1));
    expect(c.toWorld(0, 100)[1]).toBeCloseTo(500, 6);
    expect(c.toWorld(0, 600)[1]).toBeCloseTo(550, 6);
  });
});

describe('a drawing with small print', () => {
  const sheet = { x: 100, y: 50, w: 2000, h: 1000 };
  const camera = (width: number, height: number): Camera => Object.assign(new Camera(), { width, height, top: 30 });

  it('is shown whole where that can be read', () => {
    const wide = camera(1200, 800);
    expect(wide.begin(sheet, 0.96, 0.5)).toEqual(wide.fit(sheet, 0.96));
  });

  it('begins at its upper left corner in a smaller window, at a size that can be read', () => {
    const { x, y, scale } = camera(600, 800).begin(sheet, 0.96, 0.5);
    expect(scale).toBe(0.5);
    // The left edge of the window lies a little beside the sheet, and the sheet stands in the middle from top to bottom.
    expect(x - 300 / scale).toBeCloseTo(100 - 12 / 0.5);
    expect(y).toBeCloseTo(550 - 15 / scale);
    const low = camera(600, 300).begin(sheet, 0.96, 0.5);
    expect(low.y - 150 / 0.5).toBeCloseTo(50 - (30 + 12) / 0.5);
  });
});
