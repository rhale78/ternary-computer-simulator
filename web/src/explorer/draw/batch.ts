const ALPHA_STEPS = 16;

/**
 * Collects axis-parallel rectangles by colour and opacity and paints them together. Nearly every line in a circuit is
 * horizontal or vertical, and filled rectangles are by far the fastest thing a canvas can draw.
 */
export class RectBatch {
  private readonly lists: { color: string; alpha: number; data: Float32Array; count: number }[] = [];
  private readonly slots = new Map<string, number>();
  private left = 0;
  private top = 0;
  private right = 0;
  private bottom = 0;
  private grid = 0;

  /** @param grid Device pixels per CSS pixel to snap to, or 0 while the camera moves. */
  begin(left: number, top: number, right: number, bottom: number, grid: number): void {
    this.left = left - 8;
    this.top = top - 8;
    this.right = right + 8;
    this.bottom = bottom + 8;
    this.grid = grid;
  }

  /** Reserves a colour. The returned slot is used in the calls below. */
  slot(color: string): number {
    let slot = this.slots.get(color);
    if (slot === undefined) {
      slot = this.slots.size * ALPHA_STEPS;
      this.slots.set(color, slot);
      for (let i = 1; i <= ALPHA_STEPS; i++) {
        this.lists.push({ color, alpha: i / ALPHA_STEPS, data: new Float32Array(256), count: 0 });
      }
    }
    return slot;
  }

  add(slot: number, alpha: number, x: number, y: number, w: number, h: number): void {
    let x2 = x + w;
    let y2 = y + h;
    if (x2 < this.left || x > this.right || y2 < this.top || y > this.bottom || alpha < 0.02) {
      return;
    }
    x = Math.max(x, this.left);
    y = Math.max(y, this.top);
    x2 = Math.min(x2, this.right);
    y2 = Math.min(y2, this.bottom);
    if (this.grid > 0) {
      const g = this.grid;
      const width = Math.max(1, Math.round((x2 - x) * g));
      const height = Math.max(1, Math.round((y2 - y) * g));
      x = Math.round(((x + x2) * g - width) / 2) / g;
      y = Math.round(((y + y2) * g - height) / 2) / g;
      x2 = x + width / g;
      y2 = y + height / g;
    }
    const list = this.lists[slot + Math.min(ALPHA_STEPS, Math.max(1, Math.round(alpha * ALPHA_STEPS))) - 1]!;
    if (list.count + 4 > list.data.length) {
      const bigger = new Float32Array(list.data.length * 2);
      bigger.set(list.data);
      list.data = bigger;
    }
    const d = list.data;
    let n = list.count;
    d[n++] = x;
    d[n++] = y;
    d[n++] = x2 - x;
    d[n++] = y2 - y;
    list.count = n;
  }

  /** One straight piece of wire, a little longer than its ends so that corners close. */
  line(slot: number, alpha: number, x1: number, y1: number, x2: number, y2: number, thickness: number): void {
    const half = thickness / 2;
    const left = Math.min(x1, x2) - half;
    const top = Math.min(y1, y2) - half;
    this.add(slot, alpha, left, top, Math.abs(x2 - x1) + thickness, Math.abs(y2 - y1) + thickness);
  }

  dashes(slot: number, alpha: number, x1: number, y1: number, x2: number, y2: number, thickness: number, dash: number, gap: number): void {
    const length = Math.abs(x2 - x1) + Math.abs(y2 - y1);
    const dx = Math.sign(x2 - x1);
    const dy = Math.sign(y2 - y1);
    // Skips what lies far outside, because a deep zoom can make one wire millions of pixels long.
    const from = Math.max(0, dx !== 0 ? (dx > 0 ? this.left - x1 : x1 - this.right) : dy > 0 ? this.top - y1 : y1 - this.bottom);
    const pitch = dash + gap;
    const limit = Math.min(length, from + (this.right - this.left) + (this.bottom - this.top));
    for (let at = Math.floor(from / pitch) * pitch; at < limit; at += pitch) {
      const end = Math.min(length, at + dash);
      this.line(slot, alpha, x1 + dx * at, y1 + dy * at, x1 + dx * end, y1 + dy * end, thickness);
    }
  }

  flush(ctx: CanvasRenderingContext2D): void {
    for (const list of this.lists) {
      if (list.count === 0) {
        continue;
      }
      ctx.fillStyle = list.color;
      ctx.globalAlpha = list.alpha;
      const d = list.data;
      for (let i = 0; i < list.count; i += 4) {
        ctx.fillRect(d[i]!, d[i + 1]!, d[i + 2]!, d[i + 3]!);
      }
      list.count = 0;
    }
    ctx.globalAlpha = 1;
  }
}

/** Collects texts and paints them sorted by font, because changing the font is what makes canvas text slow. */
export class TextBatch {
  private readonly items: { text: string; x: number; y: number; size: number; style: number; color: string; alpha: number; align: CanvasTextAlign; turn: boolean }[] = [];
  private count = 0;

  /** @param style 0 name, 1 strong name, 2 numbers. y is the baseline. */
  add(text: string, x: number, y: number, size: number, style: 0 | 1 | 2, color: string, alpha: number, align: CanvasTextAlign, turn = false): void {
    if (alpha < 0.03) {
      return;
    }
    let item = this.items[this.count];
    if (!item) {
      item = { text, x, y, size, style, color, alpha, align, turn };
      this.items.push(item);
    }
    item.text = text;
    item.x = x;
    item.y = y;
    item.size = Math.round(size * 2) / 2;
    item.style = style;
    item.color = color;
    item.alpha = alpha;
    item.align = align;
    item.turn = turn;
    this.count++;
  }

  flush(ctx: CanvasRenderingContext2D, fonts: [string, string, string]): void {
    let font = '';
    let align: CanvasTextAlign | '' = '';
    let color = '';
    for (let i = 0; i < this.count; i++) {
      const item = this.items[i]!;
      const wanted = fontOf(item.style, item.size, fonts);
      if (wanted !== font) {
        ctx.font = font = wanted;
      }
      if (item.align !== align) {
        ctx.textAlign = align = item.align;
      }
      if (item.color !== color) {
        ctx.fillStyle = color = item.color;
      }
      ctx.globalAlpha = item.alpha;
      if (item.turn) {
        ctx.save();
        ctx.translate(item.x, item.y);
        ctx.rotate(-Math.PI / 2);
        ctx.fillText(item.text, 0, 0);
        ctx.restore();
      } else {
        ctx.fillText(item.text, item.x, item.y);
      }
    }
    this.count = 0;
    ctx.globalAlpha = 1;
  }
}

const fontCache = new Map<number, string>();

function fontOf(style: number, size: number, fonts: [string, string, string]): string {
  const key = size * 8 + style;
  let font = fontCache.get(key);
  if (font === undefined) {
    font = `${style === 0 ? 450 : style === 1 ? 600 : 500} ${style === 2 ? '' : 'semi-condensed '}${size}px ${fonts[style]}`;
    fontCache.set(key, font);
  }
  return font;
}
