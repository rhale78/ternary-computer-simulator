import { lookOf, traceBody, traceDetail } from '../draw/symbols';

/** Symbols that the legend explains, with the size of their box as on the canvas. */
export const DRAWN: { symbol: string; ternary: boolean; text: string }[] = [
  { symbol: 'inverter', ternary: true, text: 'Turns + into - and back; 0 stays. The bubble says "opposite"' },
  { symbol: 'nti', ternary: true, text: 'Opposite, and 0 counts as +, so it gives -' },
  { symbol: 'pti', ternary: true, text: 'Opposite, and 0 counts as -, so it gives +' },
  { symbol: 'min', ternary: true, text: 'The smaller of its inputs (AND). The thick back marks a gate with three levels' },
  { symbol: 'max', ternary: true, text: 'The larger of its inputs (OR)' },
  { symbol: 'and', ternary: false, text: 'A thin back: an ordinary gate that only knows - and +' },
  { symbol: 'xor', ternary: false, text: 'Tells whether its inputs differ' },
  { symbol: 'sum', ternary: true, text: 'Adds and drops the carry' },
  { symbol: 'cons', ternary: true, text: 'The value when both inputs agree, otherwise 0: the carry of an adder' },
  { symbol: 'any', ternary: true, text: 'The value that is not 0; + and - cancel each other. Joins two carries' },
  { symbol: 'gate0', ternary: true, text: 'Passes its input on while the pin at its edge is +, otherwise 0' },
  { symbol: 'mul', ternary: true, text: 'Multiplies' },
  { symbol: 'mux3', ternary: true, text: 'Selector: passes on the input that the pin at its edge chooses' },
  { symbol: 'isz', ternary: true, text: 'Tells whether the input is 0; with + whether it is +' },
  { symbol: 'same', ternary: true, text: 'Tells whether its inputs are equal' },
  { symbol: 'lead', ternary: true, text: 'The first input that is not 0 decides, as when two numbers are compared' },
];

/** Outline of a gate as SVG path data, drawn by the code that draws the canvas. */
export function outlineOf(symbol: string, ternary: boolean): { body: string; detail: string; w: number; h: number } {
  const look = lookOf(symbol);
  const [w, h] = look.shape === 'triangle' ? [50, 34] : look.shape === 'mux' ? [48, 60] : [62, 45];
  const trace = (draw: (pen: Parameters<typeof traceBody>[0]) => void): string => {
    const parts: string[] = [];
    draw({
      moveTo: (x, y) => void parts.push(`M${x} ${y}`),
      lineTo: (x, y) => void parts.push(`L${x} ${y}`),
      quadraticCurveTo: (cx, cy, x, y) => void parts.push(`Q${cx} ${cy} ${x} ${y}`),
      // Only full circles occur; SVG needs two halves for one.
      arc: (x, y, r) => void parts.push(`M${x + r} ${y}A${r} ${r} 0 1 1 ${x - r} ${y}A${r} ${r} 0 1 1 ${x + r} ${y}`),
      closePath: () => void parts.push('Z'),
      rect: (x, y, width, height) => void parts.push(`M${x} ${y}h${width}v${height}h${-width}Z`),
    });
    return parts.join('');
  };
  return { body: trace((pen) => traceBody(pen, look, 0, 0, w, h, 1)), detail: trace((pen) => traceDetail(pen, look, ternary, 0, 0, w, h, 1)), w, h };
}
