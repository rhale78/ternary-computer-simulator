// Finds a way through each room of os/samples/TUMBLE.C and writes them to os/samples/TUMBLE.H, for TUMBLE /D. So nobody is sent into a room without a way
// out, and the test only has to watch the demo.
//   node tools/tumble/solve.mjs            all rooms, about two minutes
//   node tools/tumble/solve.mjs 2          only that one, and nothing is written
// It plays by the same rules as move() in TUMBLE.C, in whole numbers, six frames for each decision, and tries everything at once (breadth first).
import { readFileSync, writeFileSync } from 'node:fs';

const [COLS, ROWS, TILE, WIDE, TALL, FEW, FRAMES] = [27, 18, 9, 6, 8, 3, 6];
const at = (path) => new URL(`../../os/samples/${path}`, import.meta.url);
const source = readFileSync(at('TUMBLE.C'), 'utf8');
const lines = [...source.slice(source.indexOf('rooms[][ROWS]'), source.indexOf('#define ROOMS')).matchAll(/"([^"]*)"/g)].map((m) => m[1]);
const rooms = Array.from({ length: lines.length / ROWS }, (_, i) => lines.slice(i * ROWS, (i + 1) * ROWS));
rooms.forEach((room, i) => room.forEach((row, k) => { if (row.length !== COLS) throw new Error(`Room ${i + 1}, row ${k + 1} has ${row.length} tiles`); }));

const third = (n) => Math.trunc(n / FEW);
const MOVES = [[0, 0, '.'], [-1, 0, 'L'], [1, 0, 'R'], [0, -1, 'U'], [0, 1, 'D'], [-1, -1, 'LU'], [1, -1, 'RU'], [-1, 1, 'LD'], [1, 1, 'RD']];

function solve(room) {
  const tile = (px, py) => room[Math.trunc(py / TILE)][Math.trunc(px / TILE)];
  const lamps = [];
  let start;
  room.forEach((row, r) => [...row].forEach((c, k) => {
    if (c === '*') lamps.push(r * COLS + k);
    if (c === 'P') start = { x: (k * TILE + 1) * FEW, y: (r * TILE + 1) * FEW, v: 0, g: 1, lit: 0, from: null, by: '' };
  }));
  const blocked = (x, y) => {
    const [l, t] = [third(x), third(y)];
    return [[l, t], [l + WIDE - 1, t], [l, t + TALL - 1], [l + WIDE - 1, t + TALL - 1]].some(([a, b]) => tile(a, b) === '#');
  };
  const all = (1 << lamps.length) - 1;
  // One decision. Null when it ends in the thorns.
  const after = (s, across, down) => {
    let { x, y, v, g, lit } = s;
    const go = (dx, dy, n) => {
      for (; n > 0; n--) {
        if (blocked(x + dx, y + dy)) return false;
        x += dx;
        y += dy;
      }
      return true;
    };
    for (let frame = 0; frame < FRAMES; frame++) {
      if (tile(third(x) + WIDE / 2, third(y) + TALL / 2) === '~') {
        v = 0;
        go(across, 0, across ? 3 : 0);
        go(0, down, down ? 3 : 0);
      } else {
        if (down && down !== g && blocked(x, y + g)) g = down;
        go(across, 0, across ? 4 : 0);
        v = Math.max(-9, Math.min(9, v + g));
        if (!go(0, Math.sign(v), Math.abs(v))) v = 0;
      }
      const [col, row] = [Math.trunc((third(x) + WIDE / 2) / TILE), Math.trunc((third(y) + TALL / 2) / TILE)];
      const here = room[row][col];
      if (here === 'x') return null;
      const lamp = lamps.indexOf(row * COLS + col);
      if (lamp >= 0) lit |= 1 << lamp;
      if (here === 'D' && lit === all) return { x, y, v, g, lit, done: true };
    }
    return { x, y, v, g, lit };
  };
  const seen = new Set();
  let edge = [start];
  for (let depth = 0; edge.length && depth < 400; depth++) {
    const next = [];
    for (const s of edge) {
      for (const [across, down, name] of MOVES) {
        const n = after(s, across, down);
        if (!n) continue;
        const key = ((((n.x * 486 + n.y) * 19 + n.v + 9) * 2 + (n.g > 0)) * 8 + n.lit);
        if (seen.has(key)) continue;
        seen.add(key);
        n.from = s;
        n.by = name;
        if (n.done) {
          const names = [];
          for (let p = n; p.from; p = p.from) names.unshift(p.by);
          return names;
        }
        next.push(n);
      }
    }
    edge = next;
  }
  return null;
}

const only = Number(process.argv[2] ?? 0);
const ways = rooms.map((room, i) => {
  if (only && only !== i + 1) {
    return null;
  }
  const names = solve(room);
  if (!names) {
    console.log(`Room ${i + 1}: no way`);
    return null;
  }
  let text = '';
  for (let k = 0, n; k < names.length; k += n) {
    for (n = 1; names[k + n] === names[k]; n++);
    text += names[k] + n;
  }
  console.log(`Room ${i + 1}: ${(names.length * FRAMES / 60).toFixed(0)} seconds, ${text}`);
  return text;
});
if (ways.every(Boolean)) {
  const split = (text) => text.match(/.{1,68}(?=[^0-9]|$)/g).map((part) => `    "${part}"`).join('\n');
  writeFileSync(at('TUMBLE.H'), `/* TUMBLE.H - a way through each room of TUMBLE.C, found by
   tools/tumble/solve.mjs */
static const char *const ways[] = {\n${ways.map(split).join(',\n')}\n};\n`);
}
