import { describe, expect, it } from 'vitest';
import { begun, dragged, fitted, held, resized, showing, thumb, turned, zoomed } from './pan';

const sheet = { width: 1000, height: 500 };

describe('the thumb of a scroll bar', () => {
  it('is not there while everything can be seen', () => {
    expect(thumb({ from: 0, to: 100 }, { from: 0, to: 100 }, 300)).toBeNull();
    expect(thumb({ from: 10, to: 90 }, { from: 0, to: 100 }, 300)).toBeNull();
  });

  it('is as long as the share that is seen, and stands where that is', () => {
    expect(thumb({ from: 0, to: 400 }, { from: 0, to: 100 }, 200)).toEqual({ at: 0, size: 50 });
    expect(thumb({ from: 0, to: 400 }, { from: 300, to: 400 }, 200)).toEqual({ at: 150, size: 50 });
    expect(thumb({ from: 0, to: 400 }, { from: 150, to: 250 }, 200)).toEqual({ at: 75, size: 50 });
  });

  it('stays large enough to be gripped, and still reaches both ends', () => {
    const at = (from: number) => thumb({ from: 0, to: 1e6 }, { from, to: from + 10 }, 200)!;
    expect(at(0)).toEqual({ at: 0, size: 28 });
    expect(at(1e6 - 10).at + at(1e6 - 10).size).toBeCloseTo(200);
  });

  it('goes on when somebody looks beyond the edge of the drawing', () => {
    expect(thumb({ from: 0, to: 400 }, { from: -100, to: 100 }, 250)).toEqual({ at: 0, size: 100 });
  });

  it('can be pulled to every place', () => {
    const all = { from: 0, to: 400 };
    const seen = { from: 100, to: 200 };
    const { at } = thumb(all, seen, 200)!;
    expect(dragged(all, seen, 200, 0)).toBeCloseTo(100);
    const there = dragged(all, seen, 200, 30);
    expect(thumb(all, { from: there, to: there + 100 }, 200)!.at).toBeCloseTo(at + 30);
    expect(dragged(all, seen, 200, -999)).toBe(0);
    expect(dragged(all, seen, 200, 999)).toBe(300);
  });
});

describe('a window onto a sheet', () => {
  it('shows the whole sheet in the middle of its pane', () => {
    expect(fitted({ width: 500, height: 500 }, sheet)).toEqual({ x: 0, y: -250, width: 1000, height: 1000 });
    expect(fitted({ width: 1000, height: 250 }, sheet)).toEqual({ x: -500, y: 0, width: 2000, height: 500 });
  });

  it('begins with the whole sheet, or with its upper left where the whole would be too small to read', () => {
    expect(begun({ width: 800, height: 400 }, sheet, 0.6)).toEqual(fitted({ width: 800, height: 400 }, sheet));
    expect(begun({ width: 300, height: 150 }, sheet, 0.6)).toEqual({ x: 0, y: 0, width: 500, height: 250 });
    expect(begun({ width: 300, height: 600 }, sheet, 0.6)).toEqual({ x: 0, y: -250, width: 500, height: 1000 });
  });

  it('stays on the sheet, and centres what is smaller than the window', () => {
    expect(held({ x: -50, y: 400, width: 200, height: 200 }, sheet)).toEqual({ x: 0, y: 300, width: 200, height: 200 });
    expect(held({ x: 700, y: 9, width: 400, height: 700 }, sheet)).toEqual({ x: 600, y: -100, width: 400, height: 700 });
  });

  it('zooms toward a place, not farther out than the whole and not closer than allowed', () => {
    const pane = { width: 500, height: 250 };
    const whole = fitted(pane, sheet);
    const near = zoomed(whole, 2, { x: 250, y: 125 }, pane, sheet, 6);
    expect(near).toEqual({ x: 125, y: 62.5, width: 500, height: 250 });
    expect(zoomed(near, 0.01, { x: 0, y: 0 }, pane, sheet, 6)).toEqual(whole);
    expect(zoomed(near, 999, { x: 500, y: 250 }, pane, sheet, 6).width).toBeCloseTo(1000 / 6);
  });

  it('keeps its scale and its middle when the pane changes, and stays whole when it was whole', () => {
    const before = { width: 500, height: 250 };
    const after = { width: 250, height: 250 };
    expect(resized(fitted(before, sheet), before, after, sheet)).toEqual(fitted(after, sheet));
    expect(resized({ x: 250, y: 125, width: 500, height: 250 }, before, after, sheet)).toEqual({ x: 375, y: 125, width: 250, height: 250 });
  });

  it('moves only when a place is outside of it', () => {
    const near = { x: 100, y: 100, width: 200, height: 100 };
    expect(showing(near, [150, 150], sheet)).toBe(near);
    expect(showing(near, [700, 300], sheet)).toEqual({ x: 600, y: 250, width: 200, height: 100 });
  });
});

describe('the mouse wheel', () => {
  const wheel = { deltaX: 0, deltaY: 100, deltaMode: 0, ctrlKey: false, metaKey: false, shiftKey: false };

  it('zooms, unless scrolling was chosen in the settings', () => {
    expect(turned(wheel, 'zoom', 500)).toEqual({ zoom: -0.22 });
    expect(turned(wheel, 'scroll', 500)).toEqual({ x: 0, y: 100 });
    expect(turned({ ...wheel, deltaX: 30 }, 'scroll', 500)).toEqual({ x: 30, y: 100 });
  });

  it('moves sideways with Shift, which some browsers turn into a sideways wheel themselves', () => {
    for (const mode of ['zoom', 'scroll'] as const) {
      expect(turned({ ...wheel, shiftKey: true }, mode, 500)).toEqual({ x: 100, y: 0 });
      expect(turned({ ...wheel, deltaX: 100, deltaY: 0, shiftKey: true }, mode, 500)).toEqual({ x: 100, y: 0 });
    }
  });

  it('always zooms with Ctrl, which is also what two fingers on a touchpad send', () => {
    expect(turned({ ...wheel, deltaY: -4, ctrlKey: true }, 'scroll', 500)).toEqual({ zoom: 0.04, pinch: true });
    // One notch of a wheel is a hundred times a pinch and must not jump.
    expect(turned({ ...wheel, ctrlKey: true }, 'scroll', 500)).toEqual({ zoom: -0.25, pinch: true });
  });

  it('counts lines and pages in pixels', () => {
    expect(turned({ ...wheel, deltaY: 3, deltaMode: 1 }, 'scroll', 500)).toEqual({ x: 0, y: 99 });
    expect(turned({ ...wheel, deltaY: 1, deltaMode: 2 }, 'scroll', 500)).toEqual({ x: 0, y: 500 });
  });
});
