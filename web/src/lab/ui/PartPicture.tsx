import type { ReactNode } from 'react';
import { leadLength, lookOf, traceBody, traceDetail } from '../../explorer/draw/symbols';
import { STEP } from '../model/geometry';
import { isInstrument, type Instrument, type PartLibrary } from '../model/library';

/** Writes down the strokes of a symbol as an SVG path. */
class SvgPen {
  text = '';

  moveTo(x: number, y: number): void {
    this.text += `M${x} ${y}`;
  }

  lineTo(x: number, y: number): void {
    this.text += `L${x} ${y}`;
  }

  quadraticCurveTo(cx: number, cy: number, x: number, y: number): void {
    this.text += `Q${cx} ${cy} ${x} ${y}`;
  }

  /** The symbols use whole circles only. */
  arc(cx: number, cy: number, r: number): void {
    this.text += `M${cx + r} ${cy}A${r} ${r} 0 1 1 ${cx - r} ${cy}A${r} ${r} 0 1 1 ${cx + r} ${cy}`;
  }

  closePath(): void {
    this.text += 'Z';
  }

  rect(x: number, y: number, w: number, h: number): void {
    this.text += `M${x} ${y}h${w}v${h}h${-w}Z`;
  }
}

/** A small picture of a part, drawn by the same code as on the bench. */
export function PartPicture({ type, library }: { type: string; library: PartLibrary }) {
  if (isInstrument(type)) {
    return (
      <svg className="lab-symbol" viewBox="0 0 60 40" aria-hidden>
        {INSTRUMENT_PICTURES[type]}
      </svg>
    );
  }
  const cell = library.cell(type)!;
  const { w, h, pins } = library.upright({ type, name: '' });
  if (cell.kind === 'flop') {
    return (
      <svg className="lab-symbol" viewBox={`-6 -6 ${w + 12} ${h + 12}`} aria-hidden>
        <path className="lab-symbol-body" d={`M10 2H${w - 10}V${h - 2}H10Z`} />
        {pins.map((pin) => {
          const out = STEP[pin.side];
          const length = out.x === 0 ? 2 : 10;
          return <path key={pin.name} d={`M${pin.x + out.x * 4} ${pin.y + out.y * 4}l${-out.x * (length + 4)} ${-out.y * (length + 4)}`} />;
        })}
        <path d={`M14 ${h - 2}l6 -9l6 9`} />
        <text x="16" y="25">D</text>
        <text x={w - 24} y="25">Q</text>
      </svg>
    );
  }
  const look = lookOf(cell.kind === 'tristate' ? 'tbuf' : cell.symbol!);
  const body = new SvgPen();
  traceBody(body, look, 0, 0, w, h, 1);
  const detail = new SvgPen();
  traceDetail(detail, look, cell.kind === 'gate' && cell.ports.some((port) => !port.binary), 0, 0, w, h, 1);
  const leads = pins.map((pin) => {
    const out = STEP[pin.side];
    const length = leadLength(look, pin.side, pin.x, pin.y, w, h);
    return `M${pin.x} ${pin.y}l${-out.x * length} ${-out.y * length}`;
  });
  return (
    <svg className="lab-symbol" viewBox={`-1 -1 ${w + 2} ${h + 2}`} aria-hidden>
      <path d={leads.join('')} />
      <path className="lab-symbol-body" d={body.text} />
      <path d={detail.text} />
    </svg>
  );
}

const box = <path className="lab-symbol-body" d="M4 8H50V32H4Z" />;
const out = <path d="M50 20H60" />;

const INSTRUMENT_PICTURES: Record<Instrument, ReactNode> = {
  switch: (
    <>
      <path className="lab-symbol-body" d="M2 9H52V31H2Z" />
      <path d="M52 20H60M6 20h8M23 20a4 4 0 1 0 8 0a4 4 0 1 0 -8 0M40 20h8M44 16v8" />
      <path d="M18.500 9V31M35.500 9V31" className="lab-symbol-thin" />
    </>
  ),
  toggle: (
    <>
      <path className="lab-symbol-body" d="M10 9H46V31H10Z" />
      <path d="M46 20H56M15 20h8M33 20h8M37 16v8" />
      <path d="M28 9V31" className="lab-symbol-thin" />
    </>
  ),
  button: (
    <>
      <path className="lab-symbol-body" d="M10 4H44V36H10Z" />
      <path d="M44 20H54M17 20a10 10 0 1 0 20 0a10 10 0 1 0 -20 0" />
    </>
  ),
  number: (
    <>
      <path className="lab-symbol-body" d="M4 4H50V36H4Z" />
      <path d="M50 11H60M50 20H60M50 29H60" />
      <text x="13" y="26" className="lab-symbol-large">13</text>
    </>
  ),
  level: (
    <>
      <path className="lab-symbol-body" d="M12 11H40V29H12Z" />
      <path d="M40 20H52M21 20h10M26 15v10" />
    </>
  ),
  clock: (
    <>
      {box}
      {out}
      <path d="M9 27h9v-7h9v-7h9v7h9" />
    </>
  ),
  lamp: <path className="lab-symbol-body" d="M4 20H16A14 14 0 1 0 44 20A14 14 0 1 0 16 20M25 20h10M30 15v10" />,
  trits: (
    <>
      <path className="lab-symbol-body" d="M10 6H56V34H10Z" />
      <path d="M0 13H10M0 20H10M0 27H10M16 20h9M29 20a4 4 0 1 0 8 0a4 4 0 1 0 -8 0M42 20h9M46.500 15.500v9" />
    </>
  ),
  decimal: (
    <>
      <path className="lab-symbol-body" d="M10 6H56V34H10Z" />
      <path d="M0 13H10M0 20H10M0 27H10" />
      <text x="20" y="27" className="lab-symbol-large">42</text>
    </>
  ),
  probe: (
    <>
      <path className="lab-symbol-body" d="M10 6H58V34H10Z" />
      <path d="M0 20H10M14 28h8v-8h8v-8h9v16h8v-8h7" />
    </>
  ),
  frompin: (
    <>
      <path className="lab-symbol-body" d="M4 9H50V31H4Z" />
      <path d="M50 20H60M9 16h8v8h-8z" />
      <text x="22" y="26" className="lab-symbol-large">A0</text>
    </>
  ),
  topin: (
    <>
      <path className="lab-symbol-body" d="M10 9H56V31H10Z" />
      <path d="M0 20H10M43 16h8v8h-8z" />
      <text x="14" y="26" className="lab-symbol-large">B0</text>
    </>
  ),
  text: (
    <text x="8" y="27" className="lab-symbol-large">
      Note
    </text>
  ),
};
