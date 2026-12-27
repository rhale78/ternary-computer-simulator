import { SILK } from './palette';

const SPACING = 17;
const STEPS = 8;

/** Electrons. Each is a small bright dot with a dark rim, painted from a ready-made picture. */
export class DotBatch {
  private readonly sprite: OffscreenCanvas;
  private data = new Float32Array(4096);
  private count = 0;
  private width = 0;
  private height = 0;

  constructor() {
    this.sprite = new OffscreenCanvas(32, 32);
    const ctx = this.sprite.getContext('2d')!;
    ctx.fillStyle = '#06211b';
    ctx.beginPath();
    ctx.arc(16, 16, 15, 0, Math.PI * 2);
    ctx.fill();
    ctx.fillStyle = SILK;
    ctx.beginPath();
    ctx.arc(16, 16, 10.5, 0, Math.PI * 2);
    ctx.fill();
  }

  begin(width: number, height: number): void {
    this.width = width;
    this.height = height;
    this.count = 0;
  }

  /**
   * Spreads dots evenly over a line and moves them along it.
   * @param direction 1 from the first point to the last, -1 the other way.
   * @param travel Distance covered so far, in pixels.
   * @param arrows Without motion, arrow heads show the direction instead.
   */
  run(points: ArrayLike<number>, length: number, ox: number, oy: number, k: number, direction: number, travel: number, alpha: number, radius: number, arrows: boolean): void {
    let phase = (((direction * travel) % SPACING) + SPACING) % SPACING;
    for (let i = 2; i < length; i += 2) {
      const x1 = ox + points[i - 2]! * k;
      const y1 = oy + points[i - 1]! * k;
      const x2 = ox + points[i]! * k;
      const y2 = oy + points[i + 1]! * k;
      const long = Math.abs(x2 - x1) + Math.abs(y2 - y1);
      const dx = Math.sign(x2 - x1);
      const dy = Math.sign(y2 - y1);
      // Only the visible stretch; a deep zoom makes wires endless.
      const skip = Math.max(0, dx !== 0 ? (dx > 0 ? -x1 : x1 - this.width) : dy > 0 ? -y1 : y1 - this.height);
      const last = Math.min(long, skip + this.width + this.height);
      let at = phase + (skip > phase ? Math.ceil((skip - phase) / SPACING) * SPACING : 0);
      for (; at < last; at += SPACING) {
        this.add(x1 + dx * at, y1 + dy * at, arrows ? (dx * direction === 0 ? (dy * direction > 0 ? 2 : 4) : dx * direction > 0 ? 1 : 3) : 0, radius, alpha);
      }
      phase = (((phase - long) % SPACING) + SPACING) % SPACING;
    }
  }

  /** @param shape 0 for a dot, 1 to 4 for an arrow head pointing right, down, left or up. */
  add(x: number, y: number, shape: number, radius: number, alpha: number): void {
    if (x < -5 || y < -5 || x > this.width + 5 || y > this.height + 5) {
      return;
    }
    if (this.count + 5 > this.data.length) {
      const bigger = new Float32Array(this.data.length * 2);
      bigger.set(this.data);
      this.data = bigger;
    }
    const d = this.data;
    d[this.count++] = x;
    d[this.count++] = y;
    d[this.count++] = shape;
    d[this.count++] = radius;
    d[this.count++] = Math.max(1, Math.round(alpha * STEPS));
  }

  flush(ctx: CanvasRenderingContext2D): void {
    const d = this.data;
    for (let step = 1; step <= STEPS && this.count > 0; step++) {
      ctx.globalAlpha = step / STEPS;
      for (let i = 0; i < this.count; i += 5) {
        if (d[i + 4] !== step) {
          continue;
        }
        const r = d[i + 3]! * 1.45;
        if (d[i + 2] === 0) {
          ctx.drawImage(this.sprite, d[i]! - r, d[i + 1]! - r, 2 * r, 2 * r);
        } else {
          arrow(ctx, d[i]!, d[i + 1]!, d[i + 2]!, r * 1.6);
        }
      }
    }
    this.count = 0;
    ctx.globalAlpha = 1;
  }
}

function arrow(ctx: CanvasRenderingContext2D, x: number, y: number, shape: number, r: number): void {
  const dx = shape === 1 ? 1 : shape === 3 ? -1 : 0;
  const dy = shape === 2 ? 1 : shape === 4 ? -1 : 0;
  ctx.fillStyle = SILK;
  ctx.beginPath();
  ctx.moveTo(x + dx * r, y + dy * r);
  ctx.lineTo(x - dx * r * 0.6 - dy * r * 0.8, y - dy * r * 0.6 - dx * r * 0.8);
  ctx.lineTo(x - dx * r * 0.6 + dy * r * 0.8, y - dy * r * 0.6 + dx * r * 0.8);
  ctx.fill();
}

/** Copies the stretch of a line between two places to `out` and returns its length. 1.5 is the middle between the second and third point. */
export function cutOut(points: ArrayLike<number>, from: number, to: number, out: Float64Array): number {
  let length = 0;
  const put = (place: number): void => {
    const i = Math.min(Math.floor(place), points.length / 2 - 2);
    const t = place - i;
    out[length++] = points[2 * i]! + (points[2 * i + 2]! - points[2 * i]!) * t;
    out[length++] = points[2 * i + 1]! + (points[2 * i + 3]! - points[2 * i + 1]!) * t;
  };
  put(from);
  if (from < to) {
    for (let i = Math.floor(from) + 1; i < to; i++) {
      put(i);
    }
  } else {
    for (let i = Math.ceil(from) - 1; i > to; i--) {
      put(i);
    }
  }
  put(to);
  return length;
}
