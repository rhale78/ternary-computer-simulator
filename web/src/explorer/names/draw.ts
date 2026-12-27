import { GOLD, SILK, SILK_DIM } from '../draw/palette';
import type { Renderer, Sight } from '../draw/renderer';
import { NUMBER_FROM, stepOf, TAG_HEIGHT } from '../layout/values';
import type { Kit } from '../scene/library';
import { lettersOf } from '../scene/number';
import { partsOfTag, placing, waitsForWire, type Area, type NameTag } from './place';

/** Time that finding places may take in one frame, in milliseconds. */
const BUDGET = 4;
/** A part smaller than this on the screen shows no names, in pixels. */
const FROM = 240;
/** From this size on a part counts as filling the view: then every wire gets a name. */
const FULL_W = 560;
const FULL_H = 400;

interface Places {
  ready: Map<string, NameTag[]>;
  work: Map<string, Generator<undefined, NameTag[]>>;
  /** What was drawn last; it stays until the places for a new zoom are known. */
  latest: NameTag[];
}

const places = new WeakMap<Kit, Places>();
let frame = -1;
let spent = 0;

/** The names on the wires of an open part. Finding places for them is spread over several frames. */
export function drawNames(r: Renderer, s: Sight): void {
  const { kit, levels } = s.part;
  const { look } = r;
  if ((!look.filters.labels && !look.filters.values) || s.w < FROM) {
    return;
  }
  const g = kit.inside!;
  const tags = tagsFor(r, s);
  const alpha = Math.max(0, s.alpha * 2 - 1);
  if (tags.length === 0 || alpha === 0) {
    return;
  }
  const { ctx } = r;
  const { width, height } = r.size;
  const spot = look.hover ?? look.selection;
  const glow = spot?.kind === 'net' ? spot.trace.inside(s.part) : null;
  ctx.lineWidth = 1;
  for (const tag of tags) {
    const wire = g.wires[tag.wire]!;
    if (!wire || !look.filters[kit.classes[tag.wire]!] || (!look.filters.passives && kit.stubs[tag.wire])) {
      continue;
    }
    const [x, y] = [s.x + tag.x * s.k, s.y + tag.y * s.k];
    if (x < -200 || y < -200 || x > width + 200 || y > height + 200) {
      continue;
    }
    const lit = glow !== null && wire.trits.some(([first, count]) => Array.from({ length: count }, (_, i) => kit.roots[first + i]!).some((t) => glow.has(t)));
    if (waitsForWire(tag, s.k, lit)) {
      continue;
    }
    r.objects++;
    if (tag.leader && look.filters.labels) {
      const [x1, y1, x2, y2] = [s.x + tag.leader[0] * s.k, s.y + tag.leader[1] * s.k, s.x + tag.leader[2] * s.k, s.y + tag.leader[3] * s.k];
      ctx.globalAlpha = alpha * (lit ? 1 : 0.55);
      ctx.strokeStyle = lit ? GOLD : SILK_DIM;
      ctx.beginPath();
      ctx.moveTo(x1, y1);
      ctx.lineTo(x2, y2);
      ctx.stroke();
      ctx.fillStyle = ctx.strokeStyle;
      ctx.fillRect(x2 - 1.5, y2 - 1.5, 3, 3);
      ctx.globalAlpha = 1;
    }
    const base = tag.size * 0.34;
    const parts = partsOfTag(tag);
    if (look.filters.labels) {
      // The box was made for the zoom of the last step; the text keeps its size and stays at the side of the wire.
      if (tag.turn) {
        r.texts.add(tag.text, x + base, s.y + parts.name[1] * s.k, tag.size, 0, lit ? SILK : SILK_DIM, alpha, 'center', true);
      } else {
        r.texts.add(tag.text, x - (tag.w * s.k) / 2 + 1, y + base, tag.size, 0, lit ? SILK : SILK_DIM, alpha, 'left');
      }
    }
    // Wider buses have a number of their own on the wire.
    if (tag.value > 0 && look.filters.values && levels && wire.width > 1 && wire.width < NUMBER_FROM) {
      const [vx, vy] = [s.x + parts.value[0] * s.k, s.y + parts.value[1] * s.k];
      r.texts.add(r.valueText(levels, wire), tag.turn ? vx + base : vx, tag.turn ? vy : vy + base, tag.size, 2, SILK, alpha, 'center', tag.turn);
    }
  }
}

function tagsFor(r: Renderer, s: Sight): NameTag[] {
  const { kit } = s.part;
  const g = kit.inside!;
  let mine = places.get(kit);
  if (!mine) {
    mine = { ready: new Map(), work: new Map(), latest: [] };
    places.set(kit, mine);
  }
  const step = stepOf(s.k);
  const format = r.look.format ?? 'decimal';
  const key = `${step} ${format} ${r.look.filters.values}`;
  const ready = mine.ready.get(key);
  if (ready) {
    mine.latest = ready;
    return ready;
  }
  // The numbers choose first; they come with the levels.
  const numbers = kit.tags.get(`${step} ${format}`);
  const waits = r.look.filters.values && !numbers && !g.board && s.k >= 0.12 && s.w >= 260;
  if (waits) {
    r.alive ||= s.part.levels !== null;
    return mine.latest;
  }
  if (frame !== r.look.now) {
    frame = r.look.now;
    spent = 0;
  }
  let work = mine.work.get(key);
  if (!work) {
    mine.work.clear();
    const fixed = (numbers ?? []).map((tag): Area => {
      const [w, h] = tag.turn ? [TAG_HEIGHT / step, tag.room] : [tag.room, TAG_HEIGHT / step];
      return { x1: tag.x - w / 2, y1: tag.y - h / 2, x2: tag.x + w / 2, y2: tag.y + h / 2 };
    });
    work = placing({ cell: kit.cell, g, k: step, fixed, all: g.w * step >= FULL_W || g.h * step >= FULL_H, valueLetters: lettersOf(NUMBER_FROM - 1, format) });
    mine.work.set(key, work);
  }
  const start = performance.now();
  while (spent + performance.now() - start < BUDGET) {
    const next = work.next();
    if (next.done) {
      mine.work.delete(key);
      mine.ready.set(key, next.value);
      mine.latest = next.value;
      break;
    }
  }
  spent += performance.now() - start;
  r.alive = true;
  return mine.latest;
}
