import type { GeoNode } from '../layout/types';
import type { Kit } from '../scene/library';
import { SILK, SILK_DIM } from './palette';
import type { Renderer, Sight } from './renderer';

/** Smallest letters that are still drawn, in pixels. */
const TINY = 7;

/** The areas of the schematic, behind everything else. */
export function sheetGround(r: Renderer, s: Sight): void {
  const { ctx } = r;
  ctx.strokeStyle = SILK_DIM;
  ctx.lineWidth = 1;
  ctx.setLineDash([6, 5]);
  ctx.globalAlpha = s.alpha * 0.55;
  for (const a of s.part.kit.inside!.sheet!.areas) {
    ctx.strokeRect(s.x + a.x * s.k, s.y + a.y * s.k, a.w * s.k, a.h * s.k);
  }
  ctx.setLineDash([]);
  ctx.globalAlpha = s.alpha;
}

/** Names of the areas, and the symbols of the supplies. */
export function sheetPrint(r: Renderer, s: Sight): void {
  const sheet = s.part.kit.inside!.sheet;
  if (!sheet) {
    return;
  }
  const { ctx } = r;
  const title = Math.max(11, Math.min(20, 26 * s.k));
  for (const a of sheet.areas) {
    r.texts.add(a.title, s.x + a.at[0] * s.k, s.y + a.at[1] * s.k + title, title, 1, SILK, s.alpha, 'left');
  }
  if (!r.look.filters.power) {
    return;
  }
  ctx.strokeStyle = SILK;
  ctx.globalAlpha = s.alpha * 0.9;
  ctx.lineWidth = Math.min(2, Math.max(0.8, 1.4 * s.k));
  const size = Math.min(12, 9 * s.k);
  ctx.beginPath();
  for (const { node, text, x: ux, y: uy, side } of sheet.supplies) {
    if (!r.look.filters.passives && s.part.kit.children[node]!.cell.kind === 'passive') {
      continue;
    }
    const [x, y, k] = [s.x + ux * s.k, s.y + uy * s.k, s.k];
    if (x < -40 || y < -40 || x > ctx.canvas.width || y > ctx.canvas.height) {
      continue;
    }
    const upright = side === 'N' || side === 'S';
    const out = side === 'W' || side === 'N' ? -1 : 1;
    const bar = (at: number, half: number): void => {
      const [bx, by] = upright ? [x, y + out * at * k] : [x + out * at * k, y];
      ctx.moveTo(upright ? bx - half * k : bx, upright ? by : by - half * k);
      ctx.lineTo(upright ? bx + half * k : bx, upright ? by : by + half * k);
    };
    // Three shrinking bars for 0 V, one bar for the others with their voltage.
    bar(0, 6);
    if (text === '0 V') {
      bar(2.5, 4);
      bar(5, 1.8);
    } else if (size >= TINY) {
      const [tx, ty] = upright ? [x, y + (out > 0 ? size + 3 : -4)] : [x + out * 3 * k, y + size * 0.36];
      r.texts.add(text, tx, ty, size, 2, SILK, s.alpha, upright ? 'center' : out > 0 ? 'left' : 'right');
    }
  }
  ctx.stroke();
  ctx.globalAlpha = 1;
}

/** Draws the symbol of a part with two pins. Says no for all others, which are boxes. */
export function sheetPart(r: Renderer, s: Sight, node: GeoNode, child: Kit, x: number, y: number, w: number, h: number): boolean {
  const { cell } = child;
  if (cell.kind !== 'passive' || node.pins.length !== 2) {
    return false;
  }
  const { ctx } = r;
  const [cy, k] = [y + h / 2, w / node.w];
  const at = (v: number): number => x + v * k;
  const line = (x1: number, y1: number, x2: number, y2: number): void => {
    ctx.moveTo(at(x1), cy + y1 * k);
    ctx.lineTo(at(x2), cy + y2 * k);
  };
  ctx.globalAlpha = s.alpha;
  ctx.strokeStyle = SILK;
  ctx.lineWidth = Math.min(2, Math.max(0.8, 1.3 * s.k));
  ctx.beginPath();
  switch (cell.part) {
    case 'resistor':
      line(0, 0, 9, 0);
      line(37, 0, 46, 0);
      ctx.rect(at(9), cy - 5 * k, 28 * k, 10 * k);
      break;
    case 'capacitor':
    case 'electrolytic':
      line(0, 0, 20, 0);
      line(26, 0, 46, 0);
      line(20, -9, 20, 9);
      line(26, -9, 26, 9);
      if (cell.part === 'electrolytic') {
        line(12, -8, 12, -3);
        line(9.5, -5.5, 14.5, -5.5);
      }
      break;
    case 'crystal':
      line(0, 0, 15, 0);
      line(31, 0, 46, 0);
      line(15, -8, 15, 8);
      line(31, -8, 31, 8);
      ctx.rect(at(19), cy - 9 * k, 8 * k, 18 * k);
      break;
    case 'led':
      line(0, 0, 46, 0);
      line(15, -8, 15, 8);
      line(15, -8, 30, 0);
      line(15, 8, 30, 0);
      line(30, -8, 30, 8);
      line(32, -7, 37, -12);
      line(27, -9, 32, -14);
      break;
    default:
      return false;
  }
  ctx.stroke();
  const size = Math.min(12, 8.5 * s.k);
  if (size >= TINY && r.look.filters.labels) {
    const name = s.part.kit.cell.instances![node.instance]!.name.toUpperCase();
    r.texts.add(name, x + w / 2, y - 3, size, 1, SILK, s.alpha, 'center');
    r.texts.add(cell.partValue ?? '', x + w / 2, y + h + size, size * 0.9, 0, SILK_DIM, s.alpha, 'center');
  }
  return true;
}
