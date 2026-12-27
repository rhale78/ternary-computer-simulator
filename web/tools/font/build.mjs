// Builds the character ROM "Tern 9x16" from the drawings in this folder, once for the page (src/screen/font.ts) and once for the
// machine, whose beam sends the same dots to the monitor (src/TernarySim.Machine/Devices/CharacterRom.Font.cs).
// node tools/font/build.mjs [preview.html]
import { readFileSync, writeFileSync } from 'node:fs';

const WIDTH = 9;
const HEIGHT = 16;
const here = (name) => new URL(name, import.meta.url);
const LEVEL = { '.': 0, '+': 1, '#': 2 };
const blank = () => new Uint8Array(WIDTH * HEIGHT);
const glyphs = new Map();

// --- Drawings -------------------------------------------------------------------------------------------------------

function read(file) {
  return readFileSync(here(file), 'utf8')
    .replaceAll('\r', '')
    .split(/\n(?== )/)
    .slice(1)
    .map((entry) => {
      const [head, ...lines] = entry.trimEnd().split('\n');
      const [, names, top] = /^= (\S+) (\d+)$/.exec(head) ?? [];
      const rows = lines.filter((line) => line !== '');
      if (!names || rows.some((row) => !/^[.+#]{7}$|^[.+#]{9}$/.test(row)) || Number(top) + rows.length > HEIGHT) {
        throw new Error(`${file}: bad drawing "${head}"\n${rows.join('\n')}`);
      }
      const pixels = blank();
      rows.forEach((row, y) => [...row].forEach((mark, x) => (pixels[(Number(top) + y) * WIDTH + x + (WIDTH - row.length) / 2] = LEVEL[mark])));
      return { names, top: Number(top), pixels };
    });
}

for (const file of ['latin.txt', 'greek-cyrillic.txt', 'symbols.txt']) {
  for (const { names, top, pixels } of read(file)) {
    const codes = names.startsWith('U+') ? [Number.parseInt(names.slice(2), 16)] : [...names].map((character) => character.codePointAt(0));
    for (const code of codes) {
      if (glyphs.has(code)) {
        throw new Error(`${file}: ${String.fromCodePoint(code)} is drawn twice`);
      }
      glyphs.set(code, { pixels, top });
    }
  }
}
glyphs.set(0x20, { pixels: blank(), top: 5 });
glyphs.set(0xa0, { pixels: blank(), top: 5 });

// --- Letters with accents: a letter plus its marks, taken apart by Unicode itself -----------------------------------

const marks = Object.fromEntries(read('marks.txt').map((mark) => [mark.names, mark]));
const MARKS = {
  0x300: 'grave', 0x301: 'acute', 0x302: 'circumflex', 0x303: 'tilde', 0x304: 'macron', 0x306: 'breve', 0x307: 'dot',
  0x308: 'diaeresis', 0x30a: 'ring', 0x30b: 'doubleacute', 0x30c: 'caron', 0x327: 'cedilla', 0x328: 'ogonek',
};
const DOTLESS = { i: 'ı', j: 'ȷ', і: 'ı' };

function moved(mark, rows) {
  const pixels = blank();
  mark.pixels.forEach((level, at) => (level && at + rows * WIDTH >= 0 ? (pixels[at + rows * WIDTH] = level) : 0));
  return pixels;
}

for (const [from, to] of [[0xc0, 0x17f], [0x218, 0x21b], [0x386, 0x3ce], [0x400, 0x45f]]) {
  for (let code = from; code <= to; code++) {
    const parts = [...String.fromCodePoint(code).normalize('NFD')];
    const names = parts.slice(1).map((mark) => MARKS[mark.codePointAt(0)] ?? (mark === '\u0326' ? 'commabelow' : undefined));
    const base = glyphs.get((names.some((name) => name && !/cedilla|ogonek|below/.test(name)) ? (DOTLESS[parts[0]] ?? parts[0]) : parts[0]).codePointAt(0));
    if (glyphs.has(code) || parts.length === 1 || !base || names.includes(undefined)) {
      continue;
    }
    const pixels = Uint8Array.from(base.pixels);
    for (let name of names) {
      if (name === 'cedilla' && /[GgKkLlNnRr]/.test(parts[0])) {
        name = parts[0] === 'g' ? 'acute' : 'commabelow';
      }
      if (name === 'caron' && /[dtlL]/.test(parts[0])) {
        name = parts[0] === 'd' ? 'sided' : 'side';
      }
      const mark = marks[name];
      const high = mark.top < 5 && base.top < 5 && !name.startsWith('side');
      moved(mark, high ? -Math.min(2, mark.top) : 0).forEach((level, at) => (pixels[at] = Math.max(pixels[at], level)));
    }
    glyphs.set(code, { pixels, top: base.top });
  }
}

// --- Lines, U+2500 to U+257F: up, right, down, left as 0 none, 1 light, 2 heavy, 3 double ---------------------------

const ARMS =
  '0101 0202 1010 2020 0101 0202 1010 2020 0101 0202 1010 2020 0110 0210 0120 0220 ' +
  '0011 0012 0021 0022 1100 1200 2100 2200 1001 1002 2001 2002 1110 1210 2110 1120 ' +
  '2120 2210 1220 2220 1011 1012 2011 1021 2021 2012 1022 2022 0111 0112 0211 0212 ' +
  '0121 0122 0221 0222 1101 1102 1201 1202 2101 2102 2201 2202 1111 1112 1211 1212 ' +
  '2111 1121 2121 2112 2211 1122 1221 2212 1222 2122 2221 2222 0101 0202 1010 2020 ' +
  '0303 3030 0310 0130 0330 0013 0031 0033 1300 3100 3300 1003 3001 3003 1310 3130 ' +
  '3330 1013 3031 3033 0313 0131 0333 1303 3101 3303 1313 3131 3333 arc arc arc ' +
  'arc rise fall cross 0001 1000 0100 0010 0002 2000 0200 0020 0201 1020 0102 2010';
const DASHES = { 0x2504: 3, 0x2505: 3, 0x2506: 3, 0x2507: 3, 0x2508: 4, 0x2509: 4, 0x250a: 4, 0x250b: 4, 0x254c: 2, 0x254d: 2, 0x254e: 2, 0x254f: 2 };
const X = 4;
const Y = 7;

function drawLines(up, right, down, left) {
  const pixels = blank();
  const fill = (x0, x1, y0, y1, level = 2) => {
    for (let y = y0; y <= y1; y++) {
      for (let x = x0; x <= x1; x++) {
        pixels[y * WIDTH + x] = level;
      }
    }
  };
  const vertical = Math.max(up, down);
  const horizontal = Math.max(left, right);
  // How far an arm reaches past the centre so that corners close: one pixel when the other line is three wide.
  const pastX = vertical > 1 ? 1 : 0;
  const pastY = horizontal > 1 ? 1 : 0;
  const half = (weight) => (weight > 1 ? 1 : 0);
  if (left) fill(0, X + (vertical ? pastX : 0), Y - half(left), Y + half(left));
  if (right) fill(X - (vertical ? pastX : 0), 8, Y - half(right), Y + half(right));
  if (up) fill(X - half(up), X + half(up), 0, Y + (horizontal ? pastY : 0));
  if (down) fill(X - half(down), X + half(down), Y - (horizontal ? pastY : 0), 15);
  // A double line is a wide one with its core taken out. A single line that only meets it stops at its edge.
  const doubleY = vertical === 3;
  const doubleX = horizontal === 3;
  if (left === 3) fill(0, doubleY ? X : right === 3 ? X : X - 1, Y, Y, 0);
  if (right === 3) fill(doubleY ? X : left === 3 ? X : X + 1, 8, Y, Y, 0);
  if (up === 3) fill(X, X, 0, doubleX ? Y : down === 3 ? Y : Y - 1, 0);
  if (down === 3) fill(X, X, doubleX ? Y : up === 3 ? Y : Y + 1, 15, 0);
  if ((doubleX && !doubleY && up && down) || (doubleY && !doubleX && left && right)) fill(X, X, Y, Y);
  return pixels;
}

function slope(pixels, rising) {
  for (let y = 0; y < HEIGHT; y++) {
    const at = ((y + 0.5) / HEIGHT) * WIDTH - 0.5;
    const x = rising ? WIDTH - 1 - at : at;
    for (let column = 0; column < WIDTH; column++) {
      const near = 1.15 - Math.abs(column - x) * 0.87;
      pixels[y * WIDTH + column] = Math.max(pixels[y * WIDTH + column], near > 0.7 ? 2 : near > 0.3 ? 1 : 0);
    }
  }
  return pixels;
}

ARMS.split(' ').forEach((arms, i) => {
  const code = 0x2500 + i;
  let pixels;
  if (arms === 'arc') {
    const [up, right] = [[0, 1], [0, 0], [1, 0], [1, 1]][code - 0x256d];
    pixels = blank();
    const put = (x, y, level) => (pixels[y * WIDTH + (right ? x : 8 - x)] = level);
    const turn = (y) => (up ? 14 - y : y);
    for (let x = 6; x < 9; x++) put(x, Y, 2);
    for (let y = 9; y < 16; y++) put(X, turn(y), 2);
    if (up) put(X, 0, 2);
    put(5, Y, 1);
    put(5, turn(8), 2);
    put(4, turn(8), 1);
  } else if (arms === 'rise' || arms === 'fall') {
    pixels = slope(blank(), arms === 'rise');
  } else if (arms === 'cross') {
    pixels = slope(slope(blank(), true), false);
  } else {
    pixels = drawLines(...[...arms].map(Number));
  }
  const dashes = DASHES[code];
  if (dashes) {
    const sideways = arms[1] !== '0';
    const length = (sideways ? WIDTH : HEIGHT) / dashes;
    for (let at = 0; at < pixels.length; at++) {
      const along = sideways ? at % WIDTH : Math.floor(at / WIDTH);
      if (Math.floor((along + 1) / length) > Math.floor(along / length)) {
        pixels[at] = 0;
      }
    }
  }
  glyphs.set(code, { pixels });
});

// --- Blocks, U+2580 to U+259F ---------------------------------------------------------------------------------------

/** Fills by coverage, so that nine columns can be halved: the middle one becomes a half pixel. */
function area(x0, x1, y0, y1, pixels = blank()) {
  for (let at = 0; at < pixels.length; at++) {
    const x = at % WIDTH;
    const y = Math.floor(at / WIDTH);
    const covered = Math.max(0, Math.min(x + 1, x1) - Math.max(x, x0)) * (y >= y0 && y < y1 ? 1 : 0);
    pixels[at] = Math.min(2, pixels[at] + Math.round(covered * 2));
  }
  return pixels;
}
const shade = (level) => Uint8Array.from({ length: WIDTH * HEIGHT }, (_, at) => level(at % WIDTH, Math.floor(at / WIDTH)));
const third = (x, y) => (x + (y % 2)) % 3 === 0;

glyphs.set(0x2580, { pixels: area(0, 9, 0, 8) });
for (let n = 1; n <= 8; n++) glyphs.set(0x2580 + n, { pixels: area(0, 9, 16 - 2 * n, 16) });
for (let n = 1; n <= 7; n++) glyphs.set(0x2590 - n, { pixels: area(0, Math.round((9 * n) / 4) / 2, 0, 16) });
glyphs.set(0x2590, { pixels: area(4.5, 9, 0, 16) });
glyphs.set(0x2591, { pixels: shade((x, y) => (third(x, y) ? 1 : 0)) });
glyphs.set(0x2592, { pixels: shade(() => 1) });
glyphs.set(0x2593, { pixels: shade((x, y) => (third(x, y) ? 1 : 2)) });
glyphs.set(0x2594, { pixels: area(0, 9, 0, 2) });
glyphs.set(0x2595, { pixels: area(8, 9, 0, 16) });
// Quarters as upper left, upper right, lower left, lower right.
['0010', '0001', '1000', '1011', '1001', '1110', '1101', '0100', '0110', '0111'].forEach((quarters, i) => {
  const pixels = blank();
  [...quarters].forEach((on, q) => (on === '1' ? area(q % 2 ? 4.5 : 0, q % 2 ? 9 : 4.5, q < 2 ? 0 : 8, q < 2 ? 8 : 16, pixels) : 0));
  glyphs.set(0x2596 + i, { pixels });
});

// --- Output ---------------------------------------------------------------------------------------------------------

const DIGITS = 'MNPQRSTUVWXYZ0123456789ABCD';
const codes = [...glyphs.keys()].sort((a, b) => a - b);
const lines = codes.map((code) => {
  const { pixels } = glyphs.get(code);
  let text = '';
  for (let at = 0; at < pixels.length; at += 3) {
    text += DIGITS[(pixels[at] - 1) * 9 + (pixels[at + 1] - 1) * 3 + (pixels[at + 2] - 1) + 13];
  }
  return `${code.toString(16).padStart(4, '0')} ${text}`;
});
writeFileSync(
  here('../../src/screen/font.ts'),
  `// Tern 9x16, the character ROM of TERN-1. Made by tools/font/build.mjs from the drawings beside it; edit those instead.
// One character per line: code point in hexadecimal, then sixteen rows of nine trits as three base-27 digits each.
export const FONT = \`
${lines.join('\n')}
\`;
`,
);
writeFileSync(
  here('../../../src/TernarySim.Machine/Devices/CharacterRom.Font.cs'),
  `namespace TernarySim.Machine;

// Tern 9x16. Made by web/tools/font/build.mjs from the drawings beside it, together with web/src/screen/font.ts; edit those drawings instead.
public static partial class CharacterRom
{
    /// <summary>One character per line: code point in hexadecimal, then sixteen rows of nine trits as three base-27 digits each.</summary>
    internal const string Font =
        """
${lines.map((line) => `        ${line}`).join('\n')}
        """;
}
`,
);
console.log(`${lines.length} characters`);

const [, , preview] = process.argv;
if (preview) {
  const cells = codes.map((code) => [code, [...glyphs.get(code).pixels].join('')]);
  writeFileSync(
    preview,
    `<body style="margin:0;background:#111"><canvas id="c"></canvas><script>
const cells=${JSON.stringify(cells)},texts=${JSON.stringify(process.argv.slice(3))};
const k=texts.length?Number(texts.shift()):3,across=texts.length?80:Math.floor(1600/(11*k)),by=new Map(cells);
const c=document.getElementById('c'),g=c.getContext('2d');
const show=(px,x,y)=>{for(let i=0;i<144;i++){const l=px[i];if(l>0){g.fillStyle=l==2?'#eee':'#808080';g.fillRect((x+i%9)*k,(y+Math.floor(i/9))*k,k,k)}}};
if(texts.length){c.width=1600;c.height=texts.length*16*k+20;texts.forEach((t,r)=>[...t].forEach((ch,i)=>show(by.get(ch.codePointAt(0))||by.get(0xfffd),i*9+2,r*16+2)))}
else{c.width=1600;c.height=Math.ceil(cells.length/across)*18*k;cells.forEach(([,px],n)=>show(px,(n%across)*11+1,Math.floor(n/across)*18+1))}
</script>`,
  );
}
