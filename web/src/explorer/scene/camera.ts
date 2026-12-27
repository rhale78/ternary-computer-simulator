/** What the camera sees: x and y are the world point at the centre of the canvas, scale is CSS pixels per world unit. */
export interface View {
  x: number;
  y: number;
  scale: number;
}

export interface Rect {
  x: number;
  y: number;
  w: number;
  h: number;
}

interface Flight {
  from: View;
  to: View;
  start: number;
  duration: number;
  at: (t: number) => View;
}

/** Deepest zoom: a transistor eight levels down is about 1e8 times smaller than the board. Doubles still place it exactly. */
const MAX_SCALE = 1e11;

/** Air beside a corner that is shown on purpose, in pixels. */
const MARGIN = 12;

export class Camera {
  view: View = { x: 0, y: 0, scale: 1 };
  width = 1;
  height = 1;
  minScale = 0.05;
  /** Pixels at the right that something else covers. What is shown on purpose goes into the rest. */
  inset = 0;
  /** The same for bars along the top and the bottom. */
  top = 0;
  bottom = 0;
  /** World area the centre has to stay in. */
  world: Rect = { x: 0, y: 0, w: 1, h: 1 };
  private flight: Flight | null = null;
  /** Zoom that is still to be done, so that wheel steps turn into one smooth motion. */
  private pending = 0;
  private anchor: [number, number] = [0, 0];

  get moving(): boolean {
    return this.flight !== null || this.pending !== 0;
  }

  /** Where the camera will be when its flight is over. */
  get goal(): View {
    return this.flight?.to ?? this.view;
  }

  /** Advances animations. Returns true while something moves. */
  tick(now: number): boolean {
    if (this.flight) {
      const t = Math.min(1, (now - this.flight.start) / this.flight.duration);
      this.view = t >= 1 ? this.flight.to : this.flight.at(ease(t));
      if (t >= 1) {
        this.flight = null;
      }
      return true;
    }
    if (this.pending !== 0) {
      const step = Math.abs(this.pending) < 0.002 ? this.pending : this.pending * 0.32;
      this.pending -= step;
      this.zoomNow(Math.exp(step), this.anchor[0], this.anchor[1]);
      return true;
    }
    return false;
  }

  /** Zooms toward a point of the canvas, spread over the next frames. */
  zoom(amount: number, px: number, py: number, smooth: boolean): void {
    this.flight = null;
    this.anchor = [px, py];
    if (smooth) {
      this.pending = Math.max(-3, Math.min(3, this.pending + amount));
    } else {
      this.zoomNow(Math.exp(amount), px, py);
    }
  }

  pan(dx: number, dy: number): void {
    this.flight = null;
    this.pending = 0;
    this.view = this.held({ x: this.view.x - dx / this.view.scale, y: this.view.y - dy / this.view.scale, scale: this.view.scale });
  }

  /** The view in which a rectangle fills the given share of the canvas. */
  fit(rect: Rect, share = 0.88): View {
    const scale = Math.min(MAX_SCALE, Math.max(this.minScale, Math.min(((this.width - this.inset) * share) / rect.w, ((this.height - this.top - this.bottom) * share) / rect.h)));
    return { x: rect.x + rect.w / 2 + this.inset / 2 / scale, y: rect.y + rect.h / 2 + (this.bottom - this.top) / 2 / scale, scale };
  }

  /** Like fit, but where the whole would be smaller than `least` it begins at the upper left corner, at that size. */
  begin(rect: Rect, share: number, least: number): View {
    const whole = this.fit(rect, share);
    if (whole.scale >= least) {
      return whole;
    }
    const along = (from: number, size: number, room: number, before: number, all: number): number =>
      size * least <= room ? from + size / 2 + (all / 2 - before - room / 2) / least : from - (MARGIN + before - all / 2) / least;
    return {
      x: along(rect.x, rect.w, this.width - this.inset, 0, this.width),
      y: along(rect.y, rect.h, this.height - this.top - this.bottom, this.top, this.height),
      scale: least,
    };
  }

  jump(to: View): void {
    this.flight = null;
    this.pending = 0;
    this.view = to;
  }

  fly(to: View, now: number, reduced: boolean): void {
    this.pending = 0;
    const from = this.view;
    const same = Math.abs(from.x - to.x) * to.scale < 0.5 && Math.abs(from.y - to.y) * to.scale < 0.5 && Math.abs(Math.log(from.scale / to.scale)) < 0.001;
    if (reduced || same) {
      this.jump(to);
      return;
    }
    const { at, length } = path(from, to, Math.max(this.width, this.height));
    this.flight = { from, to, start: now, duration: Math.min(1100, 240 + 150 * length), at };
  }

  toWorld(px: number, py: number): [number, number] {
    return [this.view.x + (px - this.width / 2) / this.view.scale, this.view.y + (py - this.height / 2) / this.view.scale];
  }

  private zoomNow(factor: number, px: number, py: number): void {
    const scale = Math.min(MAX_SCALE, Math.max(this.minScale, this.view.scale * factor));
    const [wx, wy] = this.toWorld(px, py);
    this.view = this.held({ x: wx - (px - this.width / 2) / scale, y: wy - (py - this.height / 2) / scale, scale });
  }

  private held(view: View): View {
    const { x, y, w, h } = this.world;
    return { x: Math.min(x + w, Math.max(x, view.x)), y: Math.min(y + h, Math.max(y, view.y)), scale: view.scale };
  }
}

const ease = (t: number): number => (t < 0.5 ? 4 * t * t * t : 1 - (-2 * t + 2) ** 3 / 2);

/**
 * The smooth and efficient zoom of van Wijk and Nuij: the camera backs off just as far as a long way needs, then
 * comes down on the goal, with a constant feeling of speed.
 */
export function path(from: View, to: View, size: number): { at: (t: number) => View; length: number } {
  const rho = 1.3;
  const w0 = size / from.scale;
  const w1 = size / to.scale;
  const dx = to.x - from.x;
  const dy = to.y - from.y;
  const u1 = Math.hypot(dx, dy);
  if (u1 < 1e-6 * Math.min(w0, w1) || u1 === 0) {
    const s = Math.log(w1 / w0);
    return {
      length: Math.abs(s) / rho,
      at: (t) => {
        const scale = size / (w0 * Math.exp(s * t));
        // Keeps the goal point steady on the screen while the scale changes.
        const k = w1 === w0 ? t : (w0 * Math.exp(s * t) - w0) / (w1 - w0);
        return { x: from.x + dx * k, y: from.y + dy * k, scale };
      },
    };
  }
  const rho2 = rho * rho;
  const b = (w: number, sign: number): number => (w1 * w1 - w0 * w0 + sign * rho2 * rho2 * u1 * u1) / (2 * w * rho2 * u1);
  const r = (v: number): number => -Math.asinh(v);
  const r0 = r(b(w0, 1));
  const r1 = r(b(w1, -1));
  const s1 = (r1 - r0) / rho;
  return {
    length: Math.abs(s1),
    at: (t) => {
      const s = t * s1;
      const u = (w0 / rho2) * (Math.cosh(r0) * Math.tanh(rho * s + r0) - Math.sinh(r0));
      const w = (w0 * Math.cosh(r0)) / Math.cosh(rho * s + r0);
      return { x: from.x + (dx * u) / u1, y: from.y + (dy * u) / u1, scale: size / w };
    },
  };
}
