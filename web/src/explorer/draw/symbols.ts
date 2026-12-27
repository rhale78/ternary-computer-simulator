/**
 * The drawn symbols. Binary gates use the usual shapes. A ternary gate is the same shape with a thick back, so
 * three-level logic can be told apart at a glance. The back is filled: a single second line there means XOR. Arithmetic gates are round and carry their operation.
 *
 * All shapes live in a box of w by h units with the pins on its border; this file draws the body between the leads.
 */

type Pen = Pick<CanvasRenderingContext2D, 'moveTo' | 'lineTo' | 'quadraticCurveTo' | 'arc' | 'closePath' | 'rect'>;

/** Distance from the box border to the body on the input and output side, in units. */
export const LEAD = 9;
const BUBBLE = 3;
/** Thickness of the back of a ternary gate, and the strokes that fill it. */
const BACK = 4.5;
const BACK_LINES = 4;

export type Shape = 'triangle' | 'and' | 'or' | 'xor' | 'round' | 'mux' | 'box' | 'arrow';

export interface SymbolLook {
  shape: Shape;
  bubble: boolean;
  /** Written inside the body. */
  mark: '' | '+' | '-' | '0' | 'x' | '=' | 'v' | '=0' | '=+' | '>>' | 'u';
}

const LOOKS: Record<string, SymbolLook> = {
  inverter: { shape: 'triangle', bubble: true, mark: '' },
  nti: { shape: 'triangle', bubble: true, mark: '-' },
  pti: { shape: 'triangle', bubble: true, mark: '+' },
  buffer: { shape: 'triangle', bubble: false, mark: '' },
  gate0: { shape: 'triangle', bubble: false, mark: '0' },
  min: { shape: 'and', bubble: false, mark: '' },
  nmin: { shape: 'and', bubble: true, mark: '' },
  max: { shape: 'or', bubble: false, mark: '' },
  nmax: { shape: 'or', bubble: true, mark: '' },
  and: { shape: 'and', bubble: false, mark: '' },
  nand: { shape: 'and', bubble: true, mark: '' },
  or: { shape: 'or', bubble: false, mark: '' },
  nor: { shape: 'or', bubble: true, mark: '' },
  xor: { shape: 'xor', bubble: false, mark: '' },
  xnor: { shape: 'xor', bubble: true, mark: '' },
  sum: { shape: 'round', bubble: false, mark: '+' },
  cons: { shape: 'round', bubble: false, mark: 'u' },
  any: { shape: 'round', bubble: false, mark: 'v' },
  mul: { shape: 'round', bubble: false, mark: 'x' },
  lead: { shape: 'arrow', bubble: false, mark: '>>' },
  mux3: { shape: 'mux', bubble: false, mark: '' },
  mux2: { shape: 'mux', bubble: false, mark: '' },
  isz: { shape: 'box', bubble: false, mark: '=0' },
  isp: { shape: 'box', bubble: false, mark: '=+' },
  same: { shape: 'box', bubble: false, mark: '=' },
  tbuf: { shape: 'triangle', bubble: false, mark: '' },
};

export const lookOf = (symbol: string): SymbolLook => LOOKS[symbol] ?? { shape: 'box', bubble: false, mark: '' };

/** Adds the closed body of a gate to the current path. */
export function traceBody(pen: Pen, look: SymbolLook, x: number, y: number, w: number, h: number, k: number): void {
  const left = x + LEAD * k;
  const right = x + w * k - LEAD * k - (look.bubble ? 2 * BUBBLE * k : 0);
  const top = y + 3 * k;
  const bottom = y + h * k - 3 * k;
  const middle = y + (h * k) / 2;
  switch (look.shape) {
    case 'triangle':
      pen.moveTo(left, top);
      pen.lineTo(right, middle);
      pen.lineTo(left, bottom);
      pen.closePath();
      break;
    case 'and': {
      const round = Math.min((bottom - top) / 2, (right - left) * 0.6);
      pen.moveTo(left, top);
      pen.lineTo(right - round, top);
      pen.quadraticCurveTo(right, top, right, middle);
      pen.quadraticCurveTo(right, bottom, right - round, bottom);
      pen.lineTo(left, bottom);
      pen.closePath();
      break;
    }
    case 'or':
    case 'xor': {
      const start = look.shape === 'xor' ? left + 4 * k : left;
      const across = right - start;
      pen.moveTo(start, top);
      pen.quadraticCurveTo(start + across * 0.62, top, right, middle);
      pen.quadraticCurveTo(start + across * 0.62, bottom, start, bottom);
      pen.quadraticCurveTo(start + 13 * k, middle, start, top);
      pen.closePath();
      break;
    }
    case 'round': {
      const radius = roundRadius(w, h) * k;
      const cx = x + (w * k) / 2;
      pen.moveTo(cx + radius, middle);
      pen.arc(cx, middle, radius, 0, Math.PI * 2);
      break;
    }
    case 'mux': {
      const slant = muxSlant(h) * k;
      pen.moveTo(left, top);
      pen.lineTo(right, top + slant);
      pen.lineTo(right, bottom - slant);
      pen.lineTo(left, bottom);
      pen.closePath();
      break;
    }
    case 'arrow':
      pen.moveTo(left, top);
      pen.lineTo(right - 12 * k, top);
      pen.lineTo(right, middle);
      pen.lineTo(right - 12 * k, bottom);
      pen.lineTo(left, bottom);
      pen.closePath();
      break;
    default:
      pen.rect(left, top, right - left, bottom - top);
  }
  if (look.bubble) {
    const cx = right + BUBBLE * k;
    pen.moveTo(cx + BUBBLE * k, middle);
    pen.arc(cx, middle, BUBBLE * k, 0, Math.PI * 2);
  }
}

/** Adds the strokes that are not filled: the thick back of ternary gates and the mark. */
export function traceDetail(pen: Pen, look: SymbolLook, ternary: boolean, x: number, y: number, w: number, h: number, k: number): void {
  const left = x + LEAD * k;
  const right = x + w * k - LEAD * k - (look.bubble ? 2 * BUBBLE * k : 0);
  const top = y + 3 * k;
  const bottom = y + h * k - 3 * k;
  const middle = y + (h * k) / 2;
  if (look.shape === 'xor') {
    pen.moveTo(left, top);
    pen.quadraticCurveTo(left + 13 * k, middle, left, bottom);
  }
  for (let line = 1; ternary && line <= BACK_LINES; line++) {
    const back = (BACK * k * line) / BACK_LINES;
    if (look.shape === 'and') {
      pen.moveTo(left + back, top);
      pen.lineTo(left + back, bottom);
    } else if (look.shape === 'or') {
      const from = left + back * 1.33;
      const lift = curveTop(left, right, top, middle, from, right - left);
      pen.moveTo(from, lift);
      pen.quadraticCurveTo(left + 13 * k + back, middle, from, 2 * middle - lift);
    } else if (look.shape === 'triangle') {
      const slope = (middle - top) / (right - left);
      pen.moveTo(left + back, top + slope * back);
      pen.lineTo(left + back, bottom - slope * back);
    }
  }
  traceMark(pen, look, x, y, w, h, k);
}

/** Height of the upper curve of an OR body at some x. */
function curveTop(left: number, right: number, top: number, middle: number, x: number, across: number): number {
  // Solves the quadratic for its parameter; the control point lies on the top line.
  const a = right - left - 2 * across * 0.62;
  const b = 2 * across * 0.62;
  const c = left - x;
  const t = Math.abs(a) < 1e-9 ? -c / b : (-b + Math.sqrt(b * b - 4 * a * c)) / (2 * a);
  return top + (middle - top) * t * t;
}

function traceMark(pen: Pen, look: SymbolLook, x: number, y: number, w: number, h: number, k: number): void {
  const cy = y + (h * k) / 2;
  let cx = x + (w * k) / 2;
  let r = 5 * k;
  if (look.shape === 'triangle') {
    cx = x + (LEAD + (w - 2 * LEAD) * 0.4) * k;
    r = 3.2 * k;
  }
  switch (look.mark) {
    case '+':
      plus(pen, cx, cy, look.shape === 'round' ? 7 * k : r);
      break;
    case '-':
      dash(pen, cx, cy, r);
      break;
    case '0':
      pen.moveTo(cx + r * 0.7, cy);
      pen.arc(cx, cy, r * 0.7, 0, Math.PI * 2);
      break;
    case 'x': {
      const d = 5 * k;
      pen.moveTo(cx - d, cy - d);
      pen.lineTo(cx + d, cy + d);
      pen.moveTo(cx - d, cy + d);
      pen.lineTo(cx + d, cy - d);
      break;
    }
    case 'u':
      // Three equal strokes: "all agree".
      for (let i = -1; i <= 1; i++) {
        dash(pen, cx, cy + i * 4 * k, 6 * k);
      }
      break;
    case 'v':
      pen.moveTo(cx - 6 * k, cy - 5 * k);
      pen.lineTo(cx, cy + 5 * k);
      pen.lineTo(cx + 6 * k, cy - 5 * k);
      break;
    case '=':
      dash(pen, cx, cy - 2.2 * k, 5.5 * k);
      dash(pen, cx, cy + 2.2 * k, 5.5 * k);
      break;
    case '=0':
    case '=+':
      dash(pen, cx - 6 * k, cy - 1.8 * k, 3.4 * k);
      dash(pen, cx - 6 * k, cy + 1.8 * k, 3.4 * k);
      if (look.mark === '=0') {
        pen.moveTo(cx + 6 * k + 3.2 * k, cy);
        pen.arc(cx + 6 * k, cy, 3.2 * k, 0, Math.PI * 2);
      } else {
        plus(pen, cx + 6 * k, cy, 3.8 * k);
      }
      break;
    case '>>':
      for (const dx of [-7, 0]) {
        pen.moveTo(cx + dx * k, cy - 5 * k);
        pen.lineTo(cx + (dx + 5) * k, cy);
        pen.lineTo(cx + dx * k, cy + 5 * k);
      }
      break;
    default:
      break;
  }
}

function plus(pen: Pen, x: number, y: number, r: number): void {
  dash(pen, x, y, r);
  pen.moveTo(x, y - r);
  pen.lineTo(x, y + r);
}

function dash(pen: Pen, x: number, y: number, r: number): void {
  pen.moveTo(x - r, y);
  pen.lineTo(x + r, y);
}

const roundRadius = (w: number, h: number): number => Math.min(w / 2 - LEAD, h / 2 - 3);
const muxSlant = (h: number): number => h * 0.17;

/** How far, in units, the lead of a pin runs from the border until it meets the body. */
export function leadLength(look: SymbolLook, side: 'W' | 'E' | 'N' | 'S', px: number, py: number, w: number, h: number): number {
  const top = 3;
  const right = w - LEAD - (look.bubble ? 2 * BUBBLE : 0);
  if (look.shape === 'round') {
    const radius = roundRadius(w, h);
    const dy = py - h / 2;
    return w / 2 - Math.sqrt(Math.max(0, radius * radius - dy * dy));
  }
  if (side === 'E') {
    return LEAD;
  }
  if (side === 'W') {
    if (look.shape === 'or' || look.shape === 'xor') {
      const t = (py - top) / (h - 2 * top);
      return LEAD + 13 * 2 * t * (1 - t);
    }
    return LEAD;
  }
  // Selects from above or below meet a slanted edge.
  const along = (px - LEAD) / (right - LEAD);
  if (look.shape === 'mux') {
    return top + muxSlant(h) * along;
  }
  if (look.shape === 'triangle') {
    return top + (h / 2 - top) * along;
  }
  return top;
}
