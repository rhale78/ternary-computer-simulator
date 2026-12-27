import type { Capture, CapturedSignal } from '../net/protocol';
import { fitText, gridFor, levelHeight, QUARTERS, spans, stateOf, textAt, xOf, type Span, type View } from './model';

export const ROW = 44;
export const HEAD = 62;
const PAD = 9;
const CLOCK = ['+', '0', '\u2212', '0'];
const NUMBERS = 14;
const PHASES = 29;
const NAMES = 50;

export interface Theme {
  plus: string;
  zero: string;
  minus: string;
  floating: string;
  conflict: string;
  text: string;
  dim: string;
  line: string;
  strong: string;
  accent: string;
  well: string;
  ground: string;
  font: string;
}

export function themeOf(element: Element): Theme {
  const style = getComputedStyle(element);
  const get = (name: string): string => style.getPropertyValue(name).trim();
  return {
    plus: get('--t-plus'),
    zero: get('--t-zero'),
    minus: get('--t-minus'),
    floating: get('--t-floating'),
    conflict: get('--t-conflict'),
    text: get('--text'),
    dim: get('--text-dim'),
    line: get('--line'),
    strong: get('--line-strong'),
    accent: get('--accent-text'),
    well: get('--well'),
    ground: get('--ground'),
    font: get('--font-code'),
  };
}

export interface Picture {
  capture: Capture;
  /** One per row; a signal that is not in the capture yet leaves its row empty. */
  waves: (CapturedSignal | undefined)[];
  view: View;
  width: number;
  cursor: number;
  markers: readonly (number | null)[];
}

/** Makes the canvas as fine as the screen and gives a context that counts in CSS pixels. */
function prepare(canvas: HTMLCanvasElement, width: number, height: number): CanvasRenderingContext2D | null {
  const ratio = window.devicePixelRatio || 1;
  const [w, h] = [Math.round(width * ratio), Math.round(height * ratio)];
  if (canvas.width !== w || canvas.height !== h) {
    canvas.width = w;
    canvas.height = h;
    canvas.style.width = `${width}px`;
    canvas.style.height = `${height}px`;
  }
  const context = canvas.getContext('2d');
  context?.setTransform(ratio, 0, 0, ratio, 0, 0);
  context?.clearRect(0, 0, width, height);
  return context;
}

const sharp = (x: number): number => Math.round(x) + 0.5;

function vertical(context: CanvasRenderingContext2D, x: number, top: number, bottom: number): void {
  context.moveTo(sharp(x), top);
  context.lineTo(sharp(x), bottom);
}

/** Calls back for every cycle in sight whose distance from the event is a multiple of step, so that lines and numbers count from the event. */
function eachCycle({ capture, view, width }: Picture, step: number, run: (cycle: number, x: number) => void): void {
  const first = Math.floor(view.start / QUARTERS) - step;
  const last = Math.min(capture.cycles, Math.ceil((view.start + width / view.scale) / QUARTERS));
  for (let n = Math.ceil((first - capture.event) / step); capture.event + n * step <= last; n++) {
    const cycle = capture.event + n * step;
    if (cycle >= 0) {
      run(cycle, xOf(view, cycle * QUARTERS));
    }
  }
}

function drawLines(context: CanvasRenderingContext2D, picture: Picture, theme: Theme, top: number, height: number): void {
  const grid = gridFor(picture.view.scale, 44);
  context.lineWidth = 1;
  context.strokeStyle = theme.line;
  if (grid.quarters) {
    context.globalAlpha = 0.45;
    context.setLineDash([2, 4]);
    context.beginPath();
    eachCycle(picture, 1, (cycle) => {
      for (let quarter = 1; quarter < QUARTERS && cycle < picture.capture.cycles; quarter++) {
        vertical(context, xOf(picture.view, cycle * QUARTERS + quarter), top, height);
      }
    });
    context.stroke();
    context.setLineDash([]);
    context.globalAlpha = 1;
  }
  context.beginPath();
  eachCycle(picture, grid.line, (_, x) => vertical(context, x, top, height));
  context.stroke();
}

function drawPlaces(context: CanvasRenderingContext2D, { capture, view, cursor, markers }: Picture, theme: Theme, top: number, height: number): void {
  const x = xOf(view, cursor);
  context.fillStyle = theme.text;
  context.globalAlpha = 0.14;
  context.fillRect(x, top, Math.max(view.scale, 1), height);
  context.globalAlpha = 1;
  context.lineWidth = 1;
  context.strokeStyle = theme.accent;
  context.setLineDash([3, 3]);
  context.beginPath();
  vertical(context, xOf(view, capture.event * QUARTERS), top, height);
  context.stroke();
  context.setLineDash([]);
  context.beginPath();
  for (const marker of markers) {
    if (marker !== null) {
      vertical(context, xOf(view, marker), top, height);
    }
  }
  context.stroke();
  context.strokeStyle = theme.text;
  context.beginPath();
  vertical(context, x, top, height);
  context.stroke();
}

/** Time in cycles, counted from the event, the clock when there is room, and the instructions where they leave the pipeline. */
export function drawHead(canvas: HTMLCanvasElement, picture: Picture, theme: Theme): void {
  const context = prepare(canvas, picture.width, HEAD);
  if (!context) {
    return;
  }
  const { capture, view, width, markers } = picture;
  const grid = gridFor(view.scale, 44);
  drawLines(context, picture, theme, HEAD - 6, HEAD);
  context.font = `12px ${theme.font}`;
  context.textBaseline = 'alphabetic';
  context.fillStyle = theme.dim;
  context.textAlign = 'left';
  eachCycle(picture, grid.label, (cycle, x) => {
    const text = cycle === capture.event ? '0' : `${cycle > capture.event ? '+' : '\u2212'}${Math.abs(cycle - capture.event).toLocaleString('en')}`;
    // The end of the capture has a line but no cycle of its own.
    if (cycle < capture.cycles && x > -2 && x + context.measureText(text).width < width - 2) {
      context.fillText(text, x + 3, NUMBERS);
    }
  });
  if (view.scale >= 11) {
    context.textAlign = 'center';
    eachCycle(picture, 1, (cycle) => {
      CLOCK.forEach((level, quarter) => {
        if (cycle < capture.cycles) {
          context.fillStyle = [theme.plus, theme.zero, theme.minus, theme.zero][quarter];
          context.fillText(level, xOf(view, cycle * QUARTERS + quarter + 0.5), PHASES);
        }
      });
    });
    context.textAlign = 'left';
  }
  drawPlaces(context, picture, theme, NUMBERS + 3, HEAD);
  drawInstructions(context, picture, theme);
  context.font = `600 12px ${theme.font}`;
  markers.forEach((marker, i) => {
    if (marker !== null) {
      const x = xOf(view, marker);
      context.fillStyle = theme.accent;
      context.fillRect(x, 2, 14, 15);
      context.fillStyle = theme.ground;
      context.fillText('AB'[i], x + 3.5, 14);
    }
  });
}

function drawInstructions(context: CanvasRenderingContext2D, { capture, view, width }: Picture, theme: Theme): void {
  const { retired, instructions, cycles } = capture;
  const measure = (text: string): number => context.measureText(text).width;
  const first = Math.max(0, Math.floor(view.start / QUARTERS) - 60);
  let next = first;
  while (next < cycles && retired[next] < 0) {
    next++;
  }
  context.strokeStyle = theme.strong;
  context.lineWidth = 1;
  while (next < cycles) {
    const cycle = next;
    const x = xOf(view, cycle * QUARTERS);
    if (x > width) {
      break;
    }
    next++;
    while (next < cycles && retired[next] < 0) {
      next++;
    }
    context.beginPath();
    vertical(context, x, NAMES - 11, NAMES + 3);
    context.stroke();
    const text = fitText(instructions[retired[cycle]].text, xOf(view, next * QUARTERS) - x - 8, measure);
    if (text && x > -measure(text)) {
      const place = Math.max(x + 4, 2);
      // A light ground keeps the lines behind it from crossing the letters.
      context.fillStyle = theme.ground;
      context.fillRect(place - 1, NAMES - 11, measure(text) + 2, 14);
      context.fillStyle = theme.text;
      context.fillText(text, place, NAMES);
    }
  }
}

export function drawWaves(canvas: HTMLCanvasElement, picture: Picture, theme: Theme): void {
  const { waves, width, view, capture } = picture;
  const height = Math.max(1, waves.length * ROW);
  const context = prepare(canvas, width, height);
  if (!context) {
    return;
  }
  drawLines(context, picture, theme, 0, height);
  context.font = `12px ${theme.font}`;
  waves.forEach((wave, row) => {
    const top = row * ROW;
    context.strokeStyle = theme.line;
    context.lineWidth = 1;
    context.beginPath();
    context.moveTo(0, top + ROW - 0.5);
    context.lineTo(width, top + ROW - 0.5);
    context.stroke();
    if (wave) {
      const found = spans(wave, capture.cycles * QUARTERS, view, width);
      (wave.width === 1 ? drawTrit : drawBand)(context, found, top + PAD, top + ROW - PAD, width, theme);
    }
  });
  drawPlaces(context, picture, theme, 0, height);
}

function drawBusy(context: CanvasRenderingContext2D, found: readonly Span[], top: number, bottom: number, theme: Theme): void {
  context.fillStyle = theme.strong;
  context.globalAlpha = 0.7;
  for (const span of found) {
    if (span.busy) {
      context.fillRect(span.x0, top, Math.max(1, span.x1 - span.x0), bottom - top);
    }
  }
  context.globalAlpha = 1;
}

/** Three heights in the colours of the levels. The height is the second cue beside the colour. */
function drawTrit(context: CanvasRenderingContext2D, found: readonly Span[], top: number, bottom: number, width: number, theme: Theme): void {
  drawBusy(context, found, top, bottom, theme);
  const middle = (top + bottom) / 2;
  const heightOf = (span: Span): number => levelHeight(span.value, top, bottom);
  context.strokeStyle = theme.dim;
  context.lineWidth = 1;
  context.beginPath();
  for (let i = 1; i < found.length; i++) {
    const [before, now] = [found[i - 1], found[i]];
    if (!before.busy && !now.busy) {
      context.moveTo(sharp(now.x0), heightOf(before));
      context.lineTo(sharp(now.x0), heightOf(now));
    }
  }
  context.stroke();
  const colours: Record<string, string> = { '+': theme.plus, '0': theme.zero, '-': theme.minus, '~': theme.floating };
  for (const [level, colour] of Object.entries(colours)) {
    const mine = found.filter((span) => !span.busy && span.value === level);
    const y = levelHeight(level, top, bottom);
    context.fillStyle = colour;
    context.strokeStyle = colour;
    context.globalAlpha = 0.16;
    for (const span of mine) {
      const x0 = Math.max(span.x0, 0);
      context.fillRect(x0, Math.min(y, middle), Math.min(span.x1, width) - x0, Math.abs(y - middle));
    }
    context.globalAlpha = 1;
    context.lineWidth = level === '~' ? 1.5 : 2.5;
    context.setLineDash(level === '~' ? [2, 4] : []);
    context.beginPath();
    for (const span of mine) {
      context.moveTo(Math.max(span.x0, 0), y);
      context.lineTo(Math.min(span.x1, width), y);
    }
    context.stroke();
    context.setLineDash([]);
  }
  for (const span of found) {
    if (!span.busy && span.value === '!') {
      drawConflict(context, span, top, bottom, width, theme);
    }
  }
}

function drawConflict(context: CanvasRenderingContext2D, span: Span, top: number, bottom: number, width: number, theme: Theme): void {
  const x0 = Math.max(span.x0, -8);
  const x1 = Math.min(span.x1, width + 8);
  context.save();
  context.beginPath();
  context.rect(x0, top, x1 - x0, bottom - top);
  context.clip();
  context.strokeStyle = theme.conflict;
  context.lineWidth = 1.5;
  context.beginPath();
  context.rect(x0, top, x1 - x0, bottom - top);
  const height = bottom - top;
  for (let x = Math.floor((x0 - height) / 6) * 6; x < x1; x += 6) {
    context.moveTo(x, bottom);
    context.lineTo(x + height, top);
  }
  context.stroke();
  context.restore();
}

/** The classic band: open while the value stands, crossed where it changes. */
function drawBand(context: CanvasRenderingContext2D, found: readonly Span[], top: number, bottom: number, width: number, theme: Theme): void {
  drawBusy(context, found, top, bottom, theme);
  const middle = (top + bottom) / 2;
  const [solid, partly, loose] = [new Path2D(), new Path2D(), new Path2D()];
  const labels: [string, number][] = [];
  for (const span of found) {
    if (span.busy) {
      continue;
    }
    // Far outside the picture nothing is drawn, so ends that are out of sight need not be exact.
    const x0 = Math.max(span.x0, -20);
    const x1 = Math.min(span.x1, width + 20);
    const state = stateOf(span.value);
    if (state === 'floating') {
      loose.moveTo(x0, middle);
      loose.lineTo(x1, middle);
    } else if (state === 'conflict') {
      drawConflict(context, span, top, bottom, width, theme);
    } else {
      const slant = Math.min(4, (x1 - x0) / 2);
      const path = state === 'partly' ? partly : solid;
      path.moveTo(x0, middle);
      path.lineTo(x0 + slant, top);
      path.lineTo(x1 - slant, top);
      path.lineTo(x1, middle);
      path.lineTo(x1 - slant, bottom);
      path.lineTo(x0 + slant, bottom);
      path.closePath();
    }
    const from = Math.max(x0, 0);
    const to = Math.min(x1, width);
    const text = to - from > 14 ? fitText(textAt(span.value), to - from - 12, (t) => context.measureText(t).width, false) : null;
    if (text) {
      labels.push([text, (from + to) / 2]);
    }
  }
  context.lineWidth = 1.25;
  context.fillStyle = theme.well;
  context.globalAlpha = 0.6;
  context.fill(solid);
  context.fill(partly);
  context.globalAlpha = 1;
  context.strokeStyle = theme.dim;
  context.stroke(solid);
  context.strokeStyle = theme.floating;
  context.setLineDash([2, 4]);
  context.stroke(partly);
  context.stroke(loose);
  context.setLineDash([]);
  context.textAlign = 'center';
  context.textBaseline = 'middle';
  for (const [text, x] of labels) {
    const w = context.measureText(text).width;
    if (/^[a-z]/.test(text)) {
      // Words stand on a line or on a pattern and need a ground of their own.
      context.fillStyle = theme.ground;
      context.fillRect(x - w / 2 - 3, middle - 8, w + 6, 16);
    }
    context.fillStyle = theme.text;
    context.fillText(text, x, middle + 0.5);
  }
  context.textAlign = 'left';
  context.textBaseline = 'alphabetic';
}
