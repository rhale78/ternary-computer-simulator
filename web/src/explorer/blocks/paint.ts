import { LEVEL_PLUS } from '../../net/protocol';
import { TINY } from '../layout/labels';
import type { GeoNode } from '../layout/types';
import { partWords } from '../names/words';
import { face as shade, LEVELS, SILK, SILK_DIM } from '../draw/palette';
import type { Renderer, Sight } from '../draw/renderer';
import type { Face } from './types';

/** Room for the name and one line of text above a field of cells. The row decoder beside it has the same, so that its lines meet the field. */
const HEAD = 40;
const EDGE = 8;
/** Distance of the blocks that the nine lines of the registers go through. */
const GAP = 40;
/** Size of names and of everything else, and the distance of two rows, in units. */
const NAME = 15;
const SMALL = 13.5;
export const STEP = 18.5;
/** The cell field is drawn as so many squares each way. */
const FIELDS = 27;
/** Width of a letter as a share of its size. */
const LETTER = 0.54;
const CODE = 0.6;
/** Text does not become smaller than this while it fits, in pixels. */
const LEAST = 9.5;
const PLUS = LEVELS[LEVEL_PLUS]!;
/** Ground between the die and its package. */
const BODY = '#0a1f1a';

/** Paints a block of a block diagram: its name, and what it holds or connects at this moment. */
export function paintBlock(r: Renderer, s: Sight, node: GeoNode, index: number, x: number, y: number, w: number, h: number): void {
  const { ctx, look } = r;
  const { k, alpha } = s;
  const instance = s.part.kit.cell.instances![index]!;
  const face = s.part.faces?.[instance.name];
  ctx.globalAlpha = alpha;
  ctx.fillStyle = shade(s.depth);
  ctx.fillRect(x, y, w, h);
  ctx.globalAlpha = 1;
  if (face) {
    PAINT[face.kind](r, s, node, face as never, x, y, w, h);
  }
  if (!look.filters.labels) {
    return;
  }
  if (NAME * 1.2 * k < TINY) {
    // Too small for what stands in the block, but not for its name.
    const above = face?.kind === 'cells' || face?.kind === 'colours';
    const name = smallName(partWords(instance.name), w, h);
    name?.lines.forEach((line, i) => {
      const middle = above ? y + 2 + (name.lines.length * name.size) / 2 : y + h / 2;
      const base = middle + (i - (name.lines.length - 1) / 2) * name.size * 1.1 + name.size * 0.35;
      r.texts.add(line, x + w / 2, base, name.size, 1, SILK, alpha, 'center');
    });
    return;
  }
  const at = face?.kind === 'columns' ? y + 29 * k : y + 17 * k;
  text(r, partWords(instance.name), x + EDGE * k, at, NAME * k, w - 2 * EDGE * k, 'name', alpha);
  if (!face || face.kind === 'driver' || face.kind === 'lines') {
    text(r, instance.title, x + EDGE * k, at + 16 * k, SMALL * k, w - (face ? 40 : 2 * EDGE) * k, 'dim', alpha);
  }
}

/** The name in the middle of a small block, in one or two lines; null when it could not be read. */
export function smallName(words: string, w: number, h: number): { lines: string[]; size: number } | null {
  const cuts = [...words.matchAll(/ /g)].map(({ index }) => [words.slice(0, index), words.slice(index + 1)]);
  const [best] = [[words], ...cuts]
    .map((lines) => ({ lines, size: Math.min(10, (w - 6) / (Math.max(...lines.map((line) => line.length)) * LETTER), (h - 4) / (lines.length * 1.1)) }))
    .sort((a, b) => b.size - a.size || a.lines.length - b.lines.length);
  return best!.size >= TINY - 0.5 ? best! : null;
}

const PAINT: { [K in Face['kind']]: (r: Renderer, s: Sight, node: GeoNode, face: Extract<Face, { kind: K }>, x: number, y: number, w: number, h: number) => void } = {
  rows(r, s, _node, face, x, y, w, h) {
    const { k, alpha } = s;
    face.rows.forEach(([label, value], i) => {
      const base = y + (37 + i * STEP) * k;
      if (i === face.mark) {
        fill(r, SILK, alpha * 0.12, x + 3 * k, base - 12.5 * k, w - 6 * k, STEP * k);
      }
      const room = value.length * CODE * SMALL * k;
      text(r, label, x + EDGE * k, base, SMALL * k, w - room - 3 * EDGE * k, 'dim', alpha);
      if (r.look.filters.values) {
        text(r, value, x + w - EDGE * k, base, SMALL * k, w - 2 * EDGE * k, 'code', alpha, 'right');
      }
    });
    if (face.share !== undefined) {
      const [left, top, width] = [x + EDGE * k, y + h - 12 * k, w - 2 * EDGE * k];
      fill(r, SILK_DIM, alpha * 0.3, left, top, width, 4 * k);
      fill(r, SILK, alpha, left, top, width * Math.min(1, Math.max(0, face.share)), 4 * k);
    }
  },

  cells(r, s, _node, face, x, y, w, h) {
    const { ctx } = r;
    const { k, alpha } = s;
    const [left, top, width, height] = field(x, y, w, h, k);
    fill(r, '#000000', alpha * 0.22, left, top, width, height);
    if (width / FIELDS > 5) {
      ctx.globalAlpha = alpha * 0.22;
      ctx.strokeStyle = SILK_DIM;
      ctx.lineWidth = 1;
      ctx.beginPath();
      for (let i = 0; i <= FIELDS; i++) {
        ctx.moveTo(left + (i * width) / FIELDS, top);
        ctx.lineTo(left + (i * width) / FIELDS, top + height);
        ctx.moveTo(left, top + (i * height) / FIELDS);
        ctx.lineTo(left + width, top + (i * height) / FIELDS);
      }
      ctx.stroke();
      ctx.globalAlpha = 1;
    }
    const [besides, below] = face.reach ?? [40, 40];
    if (face.row !== null && face.column !== null) {
      const [line, column] = [top + face.row * height, left + face.column * width];
      // The field that the chosen tryte lies in.
      const [fx, fy] = [Math.min(FIELDS - 1, Math.floor(face.column * FIELDS)), Math.min(FIELDS - 1, Math.floor(face.row * FIELDS))];
      fill(r, SILK, alpha * 0.3, left + (fx * width) / FIELDS, top + (fy * height) / FIELDS, width / FIELDS, height / FIELDS);
      const thick = Math.max(1.4, 1.6 * k);
      // The open line carries +. It comes from the decoder on the left; the tryte goes to the selector below or comes from there.
      fill(r, PLUS, alpha, x - besides * k, line - thick / 2, left + width - x + besides * k, thick);
      fill(r, SILK, alpha * (face.way ? 0.95 : 0.4), column - thick / 2, top, thick, y + h + below * k - top);
      const dot = Math.max(5, 6 * k);
      fill(r, SILK, alpha, column - dot / 2, line - dot / 2, dot, dot);
    }
    if (face.also) {
      const [line, column] = [top + face.also[0] * height, left + face.also[1] * width];
      fill(r, SILK_DIM, alpha * 0.8, x + w - EDGE * k, line - 0.5, EDGE * k, 1);
      fill(r, SILK_DIM, alpha * 0.8, column, line - 0.5, left + width - column, 1);
      const ring = Math.max(6, 8 * k);
      r.frame(column - ring / 2, line - ring / 2, ring, ring, alpha, Math.max(1.2, 1.4 * k));
    }
    // A narrow block has the text below its name.
    const wide = w > 300 * k;
    text(r, face.text, wide ? x + w - EDGE * k : x + EDGE * k, y + (wide ? 17 : 33) * k, SMALL * k, wide ? w * 0.8 : w - 2 * EDGE * k, 'code', alpha, wide ? 'right' : 'left');
  },

  decoder(r, s, node, face, x, y, w, h) {
    const { k, alpha } = s;
    const [, top, , height] = field(x, y, w, h, k);
    const trunk = x + w * 0.62;
    const thin = Math.max(1, 0.8 * k);
    fill(r, SILK_DIM, alpha * 0.5, trunk - thin / 2, top, thin, height);
    for (let i = 0; i < FIELDS; i++) {
      fill(r, SILK_DIM, alpha * 0.35, trunk, top + ((i + 0.5) * height) / FIELDS, x + w - trunk, thin / 2);
    }
    if (face.at !== null) {
      const [line, thick] = [top + face.at * height, Math.max(1.4, 1.6 * k)];
      const from = y + (node.pins.find((pin) => pin.side === 'W')?.y ?? 0) * k;
      fill(r, PLUS, alpha, trunk, line - thick / 2, x + w - trunk, thick);
      fill(r, PLUS, alpha, trunk - thick / 2, Math.min(from, line), thick, Math.abs(line - from));
      fill(r, PLUS, alpha, x, from - thick / 2, trunk - x, thick);
    }
    text(r, face.text, x + EDGE * k, y + 33 * k, SMALL * k, w - 2 * EDGE * k, 'code', alpha);
  },

  columns(r, s, node, face, x, y, w, h) {
    const { k, alpha } = s;
    const [left, , width] = field(x, y, w, h, k);
    const rail = y + 11 * k;
    const thin = Math.max(1, 0.8 * k);
    fill(r, SILK_DIM, alpha * 0.5, left, rail, width, thin);
    for (let i = 0; i < FIELDS; i++) {
      fill(r, SILK_DIM, alpha * 0.35, left + ((i + 0.5) * width) / FIELDS, y, thin / 2, rail - y);
    }
    if (face.at !== null) {
      const [column, thick] = [left + face.at * width, Math.max(1.4, 1.6 * k)];
      const strong = alpha * (face.way ? 0.95 : 0.4);
      fill(r, SILK, strong, column - thick / 2, y, thick, rail - y + thick);
      const pin = face.way === null ? undefined : node.pins.find((p) => p.port === (face.way === 'read' ? 'READ' : 'WRITE'));
      if (pin) {
        const to = x + pin.x * k;
        fill(r, SILK, strong, Math.min(column, to), rail, Math.abs(to - column), thick);
        fill(r, SILK, strong, to - thick / 2, rail, thick, y + h - rail);
      }
    }
    text(r, face.text, x + EDGE * k, y + 44 * k, SMALL * k, w - 2 * EDGE * k, 'code', alpha);
  },

  driver(r, s, _node, face, x, y, w, h) {
    // A switch in the wire: closed while the block drives.
    const { ctx } = r;
    const { k, alpha } = s;
    const [cx, cy, half] = [x + w - 20 * k, y + h / 2, 8 * k];
    ctx.globalAlpha = alpha * (face.on ? 1 : 0.6);
    ctx.strokeStyle = face.on ? SILK : SILK_DIM;
    ctx.fillStyle = ctx.strokeStyle;
    ctx.lineWidth = Math.max(1.2, 1.5 * k);
    ctx.beginPath();
    ctx.moveTo(cx - half, cy);
    ctx.lineTo(cx + half * (face.on ? 1 : 0.8), face.on ? cy : cy - half);
    ctx.stroke();
    for (const at of [cx - half, cx + half]) {
      ctx.beginPath();
      ctx.arc(at, cy, 2.2 * k, 0, Math.PI * 2);
      ctx.fill();
    }
    ctx.globalAlpha = 1;
  },

  lines(r, s, node, face, x, y, w, h) {
    const { k, alpha } = s;
    const [left, top, width, height] = field(x, y, w, h, k);
    const step = height / face.rows.length;
    const thick = Math.max(1.4, 1.6 * k);
    const thin = Math.max(1, 0.8 * k);
    const middle = (i: number): number => top + (i + 0.5) * step;
    const reach = GAP * k;
    if (face.part === 'opens') {
      face.rows.forEach((port, i) => {
        fill(r, port ? PLUS : SILK_DIM, port ? alpha : alpha * 0.35, x + w * 0.5, middle(i) - thin / 2, w * 0.5 + reach, port ? thick : thin);
        if (port) {
          text(r, port, x + EDGE * k, middle(i) + 4.5 * k, SMALL * k, w * 0.5 - EDGE * k, 'code', alpha);
        }
      });
    } else if (face.part === 'holds') {
      face.rows.forEach(([name, value], i) => {
        const [cy, high] = [top + i * step + 3 * k, step - 6 * k];
        fill(r, '#000000', alpha * 0.22, left, cy, width, high);
        if (face.lit[i]) {
          r.frame(left, cy, width, high, alpha, thick);
        }
        text(r, name.toUpperCase(), left + EDGE * k, middle(i) + 5 * k, NAME * k, 40 * k, 'name', alpha);
        if (r.look.filters.values) {
          text(r, value, left + width - EDGE * k, middle(i) + 5 * k, NAME * k, width - 60 * k, 'code', alpha, 'right');
        }
      });
    } else {
      const rails = face.pins.map((port) => x + node.pins.find((pin) => pin.port === port)!.x * k);
      face.rows.forEach((_, i) => fill(r, SILK_DIM, alpha * 0.5, x - reach, middle(i) - thin / 2, rails.at(-1)! - x + reach, thin));
      rails.forEach((rail, i) => {
        fill(r, SILK_DIM, alpha * 0.5, rail - thin / 2, top, thin, y + h - top);
        const row = face.at[i];
        if (row !== null && row !== undefined) {
          fill(r, SILK, alpha, x - reach, middle(row) - thick / 2, rail - x + reach, thick);
          fill(r, SILK, alpha, rail - thick / 2, middle(row), thick, y + h - middle(row));
          const dot = Math.max(5, 7 * k);
          fill(r, SILK, alpha, rail - dot / 2, middle(row) - dot / 2, dot, dot);
        }
      });
    }
  },

  colours(r, s, _node, face, x, y, w, h) {
    const { k, alpha } = s;
    const across = 9;
    const [left, top] = [x + EDGE * k, y + 24 * k];
    const width = (w - 2 * EDGE * k) / across;
    const height = Math.min(width, (h - 46 * k) / 3);
    face.list.forEach((colour, i) => {
      const [cx, cy] = [left + (i % across) * width, top + Math.floor(i / across) * height];
      fill(r, cssOf(colour), alpha, cx + 1, cy + 1, width - 2, height - 2);
      if (i === face.at) {
        r.frame(cx, cy, width, height, alpha, Math.max(1.2, 1.4 * k));
      }
    });
    text(r, face.text, x + EDGE * k, y + h - 9 * k, SMALL * k, w - 2 * EDGE * k, 'code', alpha);
  },
};

/** Nine trits: three each for red, green and blue, from -13 to 13. */
function cssOf(colour: number): string {
  const part = (power: number): number => {
    const rest = Math.round(colour / power);
    return Math.round(((rest - 27 * Math.round(rest / 27) + 13) / 26) * 255);
  };
  return `rgb(${part(729)} ${part(27)} ${part(1)})`;
}

function field(x: number, y: number, w: number, h: number, k: number): [number, number, number, number] {
  return [x + EDGE * k, y + HEAD * k, w - 2 * EDGE * k, h - (HEAD + EDGE) * k];
}

function fill(r: Renderer, colour: string, alpha: number, x: number, y: number, w: number, h: number): void {
  r.ctx.globalAlpha = alpha;
  r.ctx.fillStyle = colour;
  r.ctx.fillRect(x, y, w, h);
  r.ctx.globalAlpha = 1;
}

function text(r: Renderer, words: string, x: number, base: number, size: number, room: number, kind: 'name' | 'dim' | 'code', alpha: number, align: 'left' | 'right' = 'left'): void {
  const letters = words.length * (kind === 'code' ? CODE : LETTER);
  // Small drawings keep readable names as long as there is room for them.
  const fits = Math.min(kind === 'name' ? 17 : 15, Math.max(size, Math.min(LEAST, size * 1.2)), room / letters);
  if (fits >= TINY - 0.5) {
    r.texts.add(words, x, base, fits, kind === 'code' ? 2 : kind === 'name' ? 1 : 0, kind === 'dim' ? SILK_DIM : SILK, alpha, align);
  }
}

/** Says below the blocks what this drawing is, so that nobody takes it for gates. */
export function paintNote(r: Renderer, s: Sight): void {
  const { blocks, inside } = s.part.kit;
  const alpha = Math.max(0, s.alpha * 2 - 1);
  if (!blocks || alpha === 0 || !r.look.filters.labels) {
    return;
  }
  const { k } = s;
  const die = inside!.die ?? { x: 0, y: 0, w: inside!.w, h: inside!.h - 40 / k };
  const lines = blocks.notes;
  const left = s.x + (die.x + blocks.noteAt * (die.w / blocks.width)) * k;
  // Always readable: these lines say what kind of drawing this is.
  const size = Math.min(12, ...lines.map((line) => (die.w * k - left + s.x + die.x * k) / (line.length * LETTER)));
  if (inside!.die) {
    // The wires to the pins pass behind the text.
    fill(r, BODY, alpha, s.x + die.x * k, s.y + (die.y + die.h) * k + 3, Math.max(...lines.map((line) => line.length)) * size * 0.5, lines.length * size * 1.35 + 3);
  }
  lines.forEach((line, i) => r.texts.add(line, left, s.y + (die.y + die.h) * k + (i + 1) * size * 1.35, size, 0, SILK_DIM, alpha, 'left'));
}
