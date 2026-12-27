import { describe, expect, it } from 'vitest';
import { deviceSize, fitPicture } from './fit';

describe('fitPicture', () => {
  it('uses whole pixels when they fill the space well', () => {
    expect(fitPicture(1500, 860, 726, 406, 'auto')).toEqual({ scale: 2, width: 1452, height: 812, left: 24, top: 24 });
    expect(fitPicture(730, 860, 726, 406, 'auto').scale).toBe(1);
  });

  it('fills the space when whole pixels would leave the picture tiny', () => {
    const fit = fitPicture(1336, 860, 726, 406, 'auto');
    expect(fit.scale).toBeCloseTo(1.84, 2);
    expect(fit.width).toBe(1336);
    expect(fitPicture(1336, 860, 726, 406, 'whole').scale).toBe(1);
    expect(fitPicture(1500, 860, 726, 406, 'fill').width).toBe(1500);
    // The Use layout on a small laptop: 1.42 times as large as whole pixels.
    expect(fitPicture(1034, 673, 726, 406, 'auto').scale).toBeCloseTo(1.42, 2);
  });

  it('shrinks when not even one pixel per pixel fits', () => {
    const fit = fitPicture(400, 860, 726, 406, 'whole');
    expect(fit.width).toBe(400);
    expect(fit.left).toBe(0);
  });

  it('shows fine graphics with whole pixels where the space allows it', () => {
    expect(fitPicture(1500, 1000, 654, 492, 'auto')).toEqual({ scale: 2, width: 1308, height: 984, left: 96, top: 8 });
    const fit = fitPicture(900, 860, 654, 492, 'auto');
    expect(fit.width / fit.height).toBeCloseTo(654 / 492, 2);
  });

  it('always lands on whole device pixels', () => {
    for (let width = 300; width < 1900; width += 37) {
      const fit = fitPicture(width, 777, 726, 406, 'auto');
      for (const value of [fit.width, fit.height, fit.left, fit.top]) {
        expect(Number.isInteger(value)).toBe(true);
      }
    }
  });
});

describe('deviceSize', () => {
  it('takes the exact size from the browser when it fits the pixel ratio', () => {
    // 725.33 CSS pixels at 150 percent: the browser knows on which device pixel the pane ends.
    expect(deviceSize({ width: 725.33, height: 400 }, { inlineSize: 1089, blockSize: 600 }, 1.5)).toEqual({ width: 1089, height: 600 });
  });

  it('computes it when the browser reports none, or CSS pixels by mistake', () => {
    expect(deviceSize({ width: 726, height: 400 }, undefined, 1.5)).toEqual({ width: 1089, height: 600 });
    // Chrome does this while its device toolbar emulates another screen.
    expect(deviceSize({ width: 726, height: 400 }, { inlineSize: 726, blockSize: 400 }, 1.5)).toEqual({ width: 1089, height: 600 });
  });
});
