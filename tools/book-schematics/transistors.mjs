// Transistor drawings, from the files of `tern export transistors` (the placement of the web page's circuit explorer).
import fs from 'node:fs';
import path from 'node:path';
import { COLORS, document, text, line, poly, rect, dot, esc } from './svg.mjs';

const LEVEL_COLOR = { '-1': COLORS.minus, '0': COLORS.zero, '1': COLORS.plus };

/** Draws one cell. `state` (index into drawing.states) colours the wires by level and fills the conducting channels. */
function drawCell(d, k, ox, oy, state = null, labels = true) {
  const out = [];
  const st = state === null ? null : d.states[state];
  const level = (node) => (st ? st.levels[node] : null);
  const colorOf = (node) => (st && level(node) !== null && LEVEL_COLOR[level(node)] ? LEVEL_COLOR[level(node)] : COLORS.ink);
  const X = (x) => ox + x * k;
  const Y = (y) => oy + y * k;
  const w = Math.max(1, k * 0.11);
  for (const wire of d.wires) {
    const pts = [];
    for (let i = 0; i < wire.points.length; i += 2) {
      pts.push([X(wire.points[i]), Y(wire.points[i + 1])]);
    }
    out.push(poly(pts, { color: colorOf(wire.node), width: w }));
  }
  for (const dt of d.dots) {
    out.push(dot(X(dt.x), Y(dt.y), Math.max(1.5, k * 0.2), colorOf(dt.node)));
  }
  d.devices.forEach((dev) => {
    const on = st ? st.on.includes(dev.id) : false;
    const cx = X(dev.x);
    const cy = Y(dev.y);
    const seg = (u1, v1, u2, v2, opts) => {
      if (dev.mirrored) {
        u1 = -u1;
        u2 = -u2;
      }
      out.push(dev.rotated ? line(cx + v1 * k, cy + u1 * k, cx + v2 * k, cy + u2 * k, opts) : line(cx + u1 * k, cy + v1 * k, cx + u2 * k, cy + v2 * k, opts));
    };
    const gateColor = colorOf(dev.gate);
    seg(-3, 0, dev.type === 'p' ? -2.45 : -1.55, 0, { color: gateColor, width: w });
    seg(-1.55, -1.15, -1.55, 1.15, { color: COLORS.ink, width: dev.threshold === 'high' ? Math.max(2, k * 0.4) : Math.max(1, k * 0.15) });
    const a = Math.min(dev.drain, dev.source) === dev.drain ? dev.drain : dev.source;
    seg(0, -2, 0, -1.2, { color: COLORS.ink, width: w });
    seg(0, -1.2, -0.85, -1.2, { color: COLORS.ink, width: w });
    seg(0, 2, 0, 1.2, { color: COLORS.ink, width: w });
    seg(0, 1.2, -0.85, 1.2, { color: COLORS.ink, width: w });
    if (on) {
      seg(-0.72, -1.5, -0.72, 1.5, { color: '#2f9e44', width: Math.max(2, k * 0.42) });
    } else {
      seg(-0.85, -1.5, -0.85, -0.9, { color: COLORS.dim, width: Math.max(1, k * 0.12) });
      seg(-0.85, -0.3, -0.85, 0.3, { color: COLORS.dim, width: Math.max(1, k * 0.12) });
      seg(-0.85, 0.9, -0.85, 1.5, { color: COLORS.dim, width: Math.max(1, k * 0.12) });
    }
    if (dev.type === 'p') {
      const u = dev.mirrored ? 2.05 : -2.05;
      const bx = cx + (dev.rotated ? 0 : u * k);
      const by = cy + (dev.rotated ? u * k : 0);
      out.push(`<circle cx="${bx.toFixed(1)}" cy="${by.toFixed(1)}" r="${(0.42 * k).toFixed(1)}" fill="#fff" stroke="${COLORS.ink}" stroke-width="${w}"/>`);
    }
    if (labels) {
      out.push(text(cx + (dev.rotated ? 0 : 2.2 * k), cy + (dev.rotated ? -2.4 * k : -1.1 * k), dev.name, { anchor: dev.rotated ? 'middle' : 'start', size: Math.max(8, k * 0.75), fill: COLORS.dim }));
    }
  });
  if (labels) {
    for (const l of d.labels) {
      const anchor = l.side === 'left' ? 'end' : l.side === 'right' ? 'start' : 'middle';
      const dy = l.side === 'above' ? -0.5 * k : l.side === 'below' ? 1.3 * k : 0.35 * k;
      out.push(text(X(l.x), Y(l.y) + dy, l.text, { anchor, size: Math.max(9, k * 0.85), fill: colorOf(l.node) === COLORS.ink ? COLORS.ink : colorOf(l.node) }));
    }
  }
  for (const p of d.pins) {
    out.push(`<circle cx="${X(p.x)}" cy="${Y(p.y)}" r="${Math.max(2, k * 0.3)}" fill="#fff" stroke="${colorOf(p.node)}" stroke-width="${w}"/>`);
    if (labels) {
      out.push(text(X(p.x) + (p.side === 'left' ? -0.6 * k : 0.6 * k), Y(p.y) + 0.3 * k, p.name, { anchor: p.side === 'left' ? 'end' : 'start', size: Math.max(9, k * 0.9), weight: 'bold' }));
    }
  }
  return out.join('\n');
}

const LEVELNAME = { '-1': '-', '0': '0', '1': '+' };

export function transistorPictures(dir) {
  const pictures = [];
  for (const file of fs.readdirSync(dir).filter((f) => f.endsWith('.json')).sort()) {
    const d = JSON.parse(fs.readFileSync(path.join(dir, file), 'utf8'));
    const k = 14;
    const pad = 70;
    const W = d.width * k + pad * 2;
    // 2026-12-27: 82 instead of 70, the caption has two lines. As one line it ran out of the narrow drawings (560 wide).
    const H = d.height * k + 82;
    const legend = [
      text(14, 20, `${d.cell}: ${d.devices.length} transistors (${d.devices.filter((x) => x.type === 'p').length} P, ${d.devices.filter((x) => x.type === 'n').length} N, ${d.devices.filter((x) => x.threshold === 'high').length} with high threshold)`, { weight: 'bold', size: 13 }),
      text(14, H - 24, 'Circle on the gate: P device. Thick gate plate: high threshold (7.5 V); thin: low (2.5 V).', { size: 9, fill: COLORS.dim }),
      text(14, H - 12, 'Names are those of docs/hardware/transistors.md.', { size: 9, fill: COLORS.dim }),
    ];
    pictures.push([`transistors/${d.cell}.svg`, document(Math.max(W, 560), H, `${d.cell} at transistor level`, `Transistor circuit of the library cell ${d.cell}, as placed by the circuit explorer: ${d.devices.length} devices.`, legend.join('\n') + '\n' + drawCell(d, k, pad, 40)), `${d.cell}: transistor level, from tern export transistors`]);

    // The same cell for every input it is shown with: conducting channels green, wires coloured by level.
    const inputs = d.nodes.filter((n) => n.kind === 'input').length;
    if (d.states.length > 0 && d.states.length <= 9) {
      const binary = ['INV', 'AND2', 'NAND2', 'NOR2', 'OR2', 'XOR2', 'XNOR2'].includes(d.cell);
      const shown = d.states.map((s, i) => [s, i]).filter(([s]) => !binary || s.inputs.every((v) => v !== 0));
      const ks = d.devices.length > 12 ? 7 : 9;
      const cw = d.width * ks + 30;
      const ch = d.height * ks + 54;
      const cols = Math.min(3, shown.length);
      const rows = Math.ceil(shown.length / cols);
      const names = d.nodes.filter((n) => n.kind === 'input').map((n) => n.name);
      const parts = [text(14, 20, `${d.cell}: which devices conduct (green) for each input`, { weight: 'bold', size: 13 })];
      shown.forEach(([s, i], n) => {
        const cx = 14 + (n % cols) * cw;
        const cy = 36 + Math.floor(n / cols) * ch;
        parts.push(rect(cx, cy, cw - 8, ch - 8, { fill: '#fff', stroke: '#c9cfda' }));
        const caption = names.map((nm, j) => `${nm}=${LEVELNAME[s.inputs[j]]}`).join('  ') + `  ->  Y=${LEVELNAME[s.levels[d.nodes.find((x) => x.kind === 'output').id]]}`;
        parts.push(text(cx + 8, cy + 16, caption, { weight: 'bold', size: 11 }));
        parts.push(drawCell(d, ks, cx + 14, cy + 22, i, false));
      });
      pictures.push([`transistors/${d.cell}-states.svg`, document(14 + cols * cw, 36 + rows * ch + 6, `${d.cell}: conduction for each input`, `For each input combination of ${d.cell}, the devices that conduct are green and the wires are coloured by their level: blue is minus, grey zero, orange plus.`, parts.join('\n')), `${d.cell}: conduction states from the switch solver (${shown.length} input combinations)`]);
    }
  }
  return pictures;
}
