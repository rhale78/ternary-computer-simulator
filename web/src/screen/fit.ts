export interface Fit {
  /** Device pixels per pixel of the machine. */
  scale: number;
  width: number;
  height: number;
  left: number;
  top: number;
}

/** Below this share of the possible size a picture with whole pixels looks lost, and filling the space is better. */
const WORTH_IT = 0.8;

/** Places the picture in a space given in device pixels. */
export function fitPicture(spaceWidth: number, spaceHeight: number, width: number, height: number, mode: 'auto' | 'whole' | 'fill'): Fit {
  const most = Math.min(spaceWidth / width, spaceHeight / height);
  const whole = Math.floor(most);
  const scale = whole >= 1 && (mode === 'whole' || (mode === 'auto' && whole / most >= WORTH_IT)) ? whole : most;
  const shownWidth = Math.round(width * scale);
  const shownHeight = Math.round(height * scale);
  return {
    scale,
    width: shownWidth,
    height: shownHeight,
    left: Math.max(0, Math.floor((spaceWidth - shownWidth) / 2)),
    top: Math.max(0, Math.floor((spaceHeight - shownHeight) / 2)),
  };
}

/** The space of an element in device pixels: exactly as the browser reports it, unless that contradicts the pixel ratio. */
export function deviceSize(
  css: { width: number; height: number },
  exact: { inlineSize: number; blockSize: number } | undefined,
  ratio: number,
): { width: number; height: number } {
  const width = css.width * ratio;
  const height = css.height * ratio;
  return exact && Math.abs(exact.inlineSize - width) < 2 && Math.abs(exact.blockSize - height) < 2
    ? { width: exact.inlineSize, height: exact.blockSize }
    : { width: Math.round(width), height: Math.round(height) };
}
