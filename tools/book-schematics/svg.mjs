// Small helpers for writing SVG text.

export const COLORS = {
  ink: '#1d2430',
  dim: '#7a8494',
  box: '#f4f6fa',
  gate: '#eaf1fb',
  flop: '#fbf0dc',
  macro: '#efe6f7',
  port: '#e4f3e8',
  minus: '#1f5fbf',
  zero: '#6b6f78',
  plus: '#d8601a',
  bus: '#2b3a55',
};

export function esc(text) {
  return String(text).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
}

export const FONT = "font-family=\"ui-monospace, Consolas, 'DejaVu Sans Mono', monospace\"";
/** Width of one letter at font size 11. */
export const LETTER = 6.7;

export function textWidth(text, size = 11) {
  return text.length * LETTER * (size / 11);
}

/** A complete SVG document. `title` and `desc` are read by screen readers. */
export function document(width, height, title, desc, body) {
  const w = Math.ceil(width);
  const h = Math.ceil(height);
  // Names lie above all wires and have a white edge, so a wire that crosses one does not make it unreadable.
  const parts = body.split('\n');
  const isText = (part) => part.startsWith('<text');
  const sorted = body.includes('<g') ? body : [...parts.filter((p) => !isText(p)), ...parts.filter(isText)].join('\n');
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" role="img" aria-labelledby="t d">
<title id="t">${esc(title)}</title>
<desc id="d">${esc(desc)}</desc>
<rect width="${w}" height="${h}" fill="#ffffff"/>
<g ${FONT} font-size="11" fill="${COLORS.ink}" stroke-linecap="round" stroke-linejoin="round">
${sorted}
</g>
</svg>
`;
}

export function text(x, y, s, opts = {}) {
  const { anchor = 'start', size = 11, weight = 'normal', fill = COLORS.ink, italic = false } = opts;
  return `<text x="${f(x)}" y="${f(y)}" text-anchor="${anchor}" font-size="${size}" font-weight="${weight}"${italic ? ' font-style="italic"' : ''} fill="${fill}" stroke="#ffffff" stroke-width="${fill === COLORS.ink ? 0 : 3}" paint-order="stroke">${esc(s)}</text>`;
}

export function line(x1, y1, x2, y2, opts = {}) {
  const { color = COLORS.ink, width = 1, dash = null } = opts;
  return `<line x1="${f(x1)}" y1="${f(y1)}" x2="${f(x2)}" y2="${f(y2)}" stroke="${color}" stroke-width="${width}"${dash ? ` stroke-dasharray="${dash}"` : ''}/>`;
}

export function poly(points, opts = {}) {
  const { color = COLORS.ink, width = 1, dash = null } = opts;
  return `<polyline points="${points.map(([x, y]) => `${f(x)},${f(y)}`).join(' ')}" fill="none" stroke="${color}" stroke-width="${width}"${dash ? ` stroke-dasharray="${dash}"` : ''}/>`;
}

export function rect(x, y, w, h, opts = {}) {
  const { fill = COLORS.box, stroke = COLORS.ink, width = 1, radius = 3 } = opts;
  return `<rect x="${f(x)}" y="${f(y)}" width="${f(w)}" height="${f(h)}" rx="${radius}" fill="${fill}" stroke="${stroke}" stroke-width="${width}"/>`;
}

export function dot(x, y, r = 2.4, fill = COLORS.ink) {
  return `<circle cx="${f(x)}" cy="${f(y)}" r="${r}" fill="${fill}" stroke="none"/>`;
}

function f(n) {
  return Number.isInteger(n) ? String(n) : n.toFixed(1);
}
