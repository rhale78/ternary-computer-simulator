import { useEffect, useRef } from 'react';
import type { Channel } from '../../explorer/draw/conduct';
import type { Trit } from '../../net/protocol';
import { PALETTE_AT, onPicture, toRgb } from '../../screen/feed';
import { SCREEN_HEADER } from '../../net/protocol';
import { toTrits } from '../../design/number';

/** The TernDOS screen, a few pixels per character: enough to recognise what runs. */
export function TinyScreen({ on }: { on: boolean }) {
  const canvas = useRef<HTMLCanvasElement>(null);
  useEffect(() => {
    const context = canvas.current?.getContext('2d');
    if (!context) {
      return undefined;
    }
    let timer = 0;
    let painted = 0;
    const stop = onPicture((picture) => {
      clearTimeout(timer);
      timer = window.setTimeout(() => {
        painted = performance.now();
        paintTiny(context, picture);
      }, Math.max(0, painted + 250 - performance.now()));
    });
    return () => {
      clearTimeout(timer);
      stop();
    };
  }, []);
  return <canvas ref={canvas} className="tiny-screen" width={160} height={100} hidden={!on} aria-hidden />;
}

function paintTiny(context: CanvasRenderingContext2D, picture: Int16Array): void {
  const { width, height } = context.canvas;
  const image = context.createImageData(width, height);
  const put = (x: number, y: number, rgb: readonly number[]): void => {
    const at = (y * width + x) * 4;
    image.data[at] = rgb[0];
    image.data[at + 1] = rgb[1];
    image.data[at + 2] = rgb[2];
    image.data[at + 3] = 255;
  };
  if (picture[0] === 1) {
    for (let y = 0; y < height; y++) {
      for (let x = 0; x < width; x++) {
        put(x, y, toRgb(picture[SCREEN_HEADER + Math.floor((y * 162) / height) * 243 + Math.floor((x * 243) / width)]));
      }
    }
  } else if (picture[0] === 2) {
    // Four by five pixels become one, as their average, so that thin lines and small text leave a trace.
    const palette = Array.from({ length: 27 }, (_, i) => toRgb(picture[PALETTE_AT + i]));
    for (let y = 0; y < height; y++) {
      const top = Math.floor((y * 486) / height);
      for (let x = 0; x < width; x++) {
        const left = Math.floor((x * 648) / width);
        const sum = [0, 0, 0];
        for (let i = 0; i < 16; i++) {
          const column = left + (i % 4);
          const digits = picture[SCREEN_HEADER + (top + (i >> 2)) * 216 + Math.floor(column / 3)] + 9841;
          const colour = palette[Math.floor(digits / 27 ** (column % 3)) % 27];
          sum[0] += colour[0];
          sum[1] += colour[1];
          sum[2] += colour[2];
        }
        put(x, y, sum.map((part) => part / 16));
      }
    }
  } else {
    const palette = Array.from({ length: 27 }, (_, i) => toRgb(picture[PALETTE_AT + i]));
    for (let cell = 0; cell < 2000; cell++) {
      const code = picture[SCREEN_HEADER + cell * 2];
      const attribute = picture[SCREEN_HEADER + cell * 2 + 1];
      const colours = attribute - Math.round(attribute / 729) * 729;
      const back = palette[Math.round(colours / 27) + 13];
      const front = palette[colours - Math.round(colours / 27) * 27 + 13];
      const x = (cell % 80) * 2;
      const y = Math.floor(cell / 80) * 4;
      const ink = code > 32 ? (code >= 0x2580 && code < 0x25a0 ? 1 : 0.62) : 0;
      const mixed = back.map((part, i) => part + (front[i] - part) * ink);
      for (let dy = 0; dy < 4; dy++) {
        const row = dy === 0 || dy === 3 ? back : mixed;
        put(x, y + dy, row);
        put(x + 1, y + dy, dy === 1 && code > 32 && code < 0x2500 ? back.map((part, i) => part + (front[i] - part) * 0.3) : row);
      }
    }
  }
  context.putImageData(image, 0, 0);
}

/** A register as 18 storage cells along the zero line: a block above it is +, below it -, nothing is 0. The signs at the left say so. */
export function TritCells({ value }: { value: number }) {
  return (
    <svg className="register-cells" viewBox="-11 0 209 16" aria-hidden>
      <path d="M-8.5 4h5M-6 1.5v5" className="cell-sign cell-sign-plus" />
      <path d="M-8.5 12h5" className="cell-sign cell-sign-minus" />
      {toTrits(value, 18).map((trit: Trit, i) => (
        <g key={i} transform={`translate(${i * 11} 0)`}>
          <rect x="0.5" y="0.5" width="10" height="15" className="cell" />
          {trit !== 0 && <rect x="2" width="7" y={trit === 1 ? 2 : 8} height="6" className={trit === 1 ? 'cell-plus' : 'cell-minus'} />}
        </g>
      ))}
      <path d="M0 8h198" className="cell-zero" />
    </svg>
  );
}

/** Processor and memory with the bus between them. The bus lights up while something travels on it. */
export function BusDrawing({ busy }: { busy: boolean }) {
  return (
    <svg className={busy ? 'bus bus-busy' : 'bus'} viewBox="0 0 264 100" preserveAspectRatio="xMaxYMid meet" aria-hidden>
      <g className="traces">
        <path d="M264 8H214l-14 14v22M264 14H217l-11 11v19M264 20H220l-8 8v16M264 92h-60l-8 8M264 97h-58l-3 3" />
      </g>
      <g className="lanes">
        <path d="M176 50h12l6-6h16M176 56h12l6-6h16M176 62h34M176 68h12l6 6h16M176 74h12l6 6h16" />
      </g>
      <g className="chip">
        <path d="M150 44h26v38h-26z" />
        <path d="M210 40h40v44h-40z" />
      </g>
      <g className="legs">
        <path d="M147 48h3M147 54h3M147 60h3M147 66h3M147 72h3M147 78h3M250 46h4M250 54h4M250 62h4M250 70h4M250 78h4" />
      </g>
    </svg>
  );
}

const PLAN: { match: RegExp; at: [x: number, y: number, width: number, height: number] }[] = [
  { match: /fetch|pc\b|predict/i, at: [0, 0, 30, 26] },
  { match: /decod|control|hazard|trap/i, at: [33, 0, 32, 26] },
  { match: /regist|special|return_point/i, at: [68, 0, 40, 18] },
  { match: /shift|mul|div/i, at: [68, 21, 40, 22] },
  { match: /alu|adder|execute|logic/i, at: [33, 29, 32, 34] },
  { match: /icache/i, at: [0, 29, 30, 34] },
  { match: /mem|load|store|bus|dcache/i, at: [68, 46, 40, 17] },
];

/** The processor's floor plan with the working unit lit. */
export function FloorPlan({ unit }: { unit: string }) {
  const working = PLAN.findIndex((block) => block.match.test(unit.split('/').slice(1).join('/')));
  return (
    <svg className="floor-plan" viewBox="-4 -4 116 71" aria-hidden>
      <rect x="-3" y="-3" width="114" height="69" className="die-edge" />
      {PLAN.map((block, i) => {
        const [x, y, width, height] = block.at;
        return (
          <g key={i} className={i === working ? 'block block-on' : 'block'}>
            <rect x={x} y={y} width={width} height={height} />
            {Array.from({ length: Math.floor(height / 4) }, (_, row) => (
              <path key={row} d={`M${x + 2} ${y + 3 + row * 4}h${width - 4 - ((row * 7 + i * 5) % 9)}`} />
            ))}
          </g>
        );
      })}
    </svg>
  );
}

/** Where a finger is lit, from the top, and how high: + above, 0 in the middle, - below. The place says the level without the colour. */
const LANES = [
  { y: 17, className: 'finger-minus' },
  { y: 9, className: 'finger-zero' },
  { y: 1, className: 'finger-plus' },
] as const;
const LANE = 7;

/**
 * Every transistor of the gate as one finger across the silicon. A dark one does not conduct. A conducting one is lit at the
 * height and in the colour of the level it passes; one between two levels is lit at both.
 */
export function Fingers({ channels }: { channels: readonly Channel[] }) {
  const pitch = Math.min(12, 200 / Math.max(1, channels.length));
  const width = pitch * 0.62;
  // Rims of many narrow fingers would be all there is to see.
  const rim = pitch > 6 ? 0.8 : 0;
  return (
    <svg className="fingers" viewBox="-11 0 214 25" preserveAspectRatio="xMinYMid meet" aria-hidden>
      <path d="M-8.5 4.5h5M-6 2v5" className="cell-sign cell-sign-plus" />
      <ellipse cx="-6" cy="12.5" rx="2" ry="2.6" className="cell-sign cell-sign-zero" />
      <path d="M-8.5 20.5h5" className="cell-sign cell-sign-minus" />
      <rect x="0" y="8.5" width={channels.length * pitch + 1} height="8" className="diffusion" />
      {channels.map(({ passes, drain, source }, i) => (
        <g key={i} transform={`translate(${1 + i * pitch} 0)`}>
          <rect y="0.5" width={width} height="24" strokeWidth={rim} className={passes === null ? 'finger' : passes === 'floating' ? 'finger finger-loose' : 'finger finger-on'} />
          {passes !== null && passes !== 'floating' && [...new Set([drain, source])].map((level) => <rect key={level} y={LANES[level]!.y} width={width} height={LANE} className={LANES[level]!.className} />)}
        </g>
      ))}
    </svg>
  );
}
