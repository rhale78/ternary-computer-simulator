// Turns the drawings in this folder into os/bin/win/art.asm: two letter fonts, their bold form, the cells of the
// terminal, icons and mouse pointers, all in the form in which the loops of loops.asm and graph.h draw fastest.
// node os/bin/win/art/make.mjs            writes art.asm
import { readFileSync, writeFileSync } from 'node:fs';
import { icons, small, pointers } from './icons.mjs';

const read = (name) => readFileSync(new URL(name, import.meta.url), 'utf8').replaceAll('\r', '');
const out = ['; art.asm - letters, icons and mouse pointers. Made by art/make.mjs from the drawings in art; edit those instead.',
  '; A mask is a word per row of six pixels, leftmost lowest: 1 in the three trits of each pixel that gets the colour.', '', '        .data'];

function data(label, kind, values) {
  out.push(`${label}:`);
  for (let at = 0; at < values.length; at += 12) out.push(`        .${kind} ${values.slice(at, at + 12).join(', ')}`);
}
const PIXEL = [0, 1, 2, 3, 4, 5].map((n) => 27 ** n);
const maskWord = (row, from) => PIXEL.reduce((sum, value, i) => sum + (row[from + i] ? 13 * value : 0), 0);
const colourWord = (row, from) => PIXEL.reduce((sum, value, i) => sum + (row[from + i] ?? 0) * value, 0);

// --- letters: a Map from the character to rows of 0 and 1 ---------------------------------------------------------------

function letters(file, height) {
  const found = new Map();
  for (const block of read(file).split(/\n(?== )/).slice(1)) {
    const [head, ...lines] = block.trimEnd().split('\n').filter((line) => line !== '');
    const at = head.lastIndexOf(' | ');
    const names = head.slice(2, at).split(' ');
    const top = Number(head.slice(at + 3));
    const rows = lines.map((line) => line.split(/ +/));
    names.forEach((name, i) => {
      const width = rows[0][i].length;
      if (rows.some((row) => row.length !== names.length || row[i].length !== width || /[^.#]/.test(row[i])) || top + rows.length > height || found.has(name)) {
        throw new Error(`${file}: bad drawing of ${name}`);
      }
      const all = Array.from({ length: height }, () => Array(width).fill(0));
      rows.forEach((row, y) => [...row[i]].forEach((mark, x) => (all[top + y][x] = mark === '#' ? 1 : 0)));
      found.set(name, all);
    });
  }
  return found;
}

const ACCENTS = {
  '\u0308': ['.#.#.'], '\u0301': ['...#.', '..#..'], '\u0300': ['.#...', '..#..'], '\u0302': ['..#..', '.#.#.'], '\u0303': ['.#..#', '#.##.'],
};
// The letters with marks are put together. `bottom` is the row of the lowest line of the mark.
function addAccents(font, smallBottom, capitalBottom) {
  for (const letter of 'äëïöüáéíóúàèìòùâêîôûñÄÖÜÉ') {
    if (font.has(letter)) continue;
    const [base, mark] = letter.normalize('NFD');
    const body = font.get(base === 'i' ? 'ı' : base).map((row) => [...row]);
    const width = body[0].length;
    if (width < 5) {
      body.forEach((row) => { while (row.length < 5) { row.push(0); if (row.length < 5) row.unshift(0); } });
    }
    const shift = Math.floor((body[0].length - 5) / 2);
    const lines = ACCENTS[mark];
    const bottom = base < 'a' ? capitalBottom : smallBottom;
    lines.slice(base < 'a' ? -1 : -2).forEach((line, i, all) => [...line].forEach((dot, x) => { if (dot === '#') body[bottom - all.length + 1 + i][x + shift] = 1; }));
    font.set(letter, body);
  }
}

const bold = (font) => new Map([...font].map(([name, rows]) => [name, rows.map((row) => [...row, 0].map((dot, x) => (dot || row[x - 1] ? 1 : 0)))]));

// A letter wider than six pixels becomes two pieces. A piece has a code; text is turned into codes before it is drawn.
function textFont(label, font, height, digits) {
  const widths = [];
  const masks = [];
  const pieces = (rows, advance) => {
    const codes = [];
    for (let x = 0; x < advance; x += 6) {
      widths.push(Math.min(6, advance - x));
      rows.forEach((row) => masks.push(maskWord(row, x)));
      codes.push(widths.length);
    }
    return codes;
  };
  const empty = Array.from({ length: height }, () => []);
  const codes = new Map([[' ', pieces(empty, 3)]]);
  for (const [name, rows] of font) codes.set(name, pieces(rows, rows[0].length + 1));
  const strange = codes.get('?');
  const table = Array.from({ length: 224 }, (_, i) => codes.get(String.fromCharCode(32 + i)) ?? strange);
  const rest = [...codes].filter(([name]) => name.codePointAt(0) > 255);
  data(`${label}_first`, 'tryte', table.map((pair) => pair[0]));
  data(`${label}_second`, 'tryte', table.map((pair) => pair[1] ?? 0));
  data(`${label}_others`, 'tryte', [...rest.flatMap(([name, pair]) => [name.codePointAt(0), pair[0], pair[1] ?? 0]), 0]);
  data(`${label}_widths`, 'tryte', widths);
  data(`${label}_masks`, 'word', masks);
  out.push(`${label}:`, `        .word ${height}, 1, ${widths.length}, ${digits}, ${label}_widths, 1, ${label}_masks`,
    `        .word ${label}_first, ${label}_second, ${label}_others`);
}

const plain = letters('letters.txt', 12);
addAccents(plain, 2, 0);
textFont('win_plain', plain, 12, 6);
textFont('win_bold', bold(plain), 12, 7);

// --- the cells of the terminal ---------------------------------------------------------------------------------------------

const cell = letters('cells.txt', 10);
addAccents(cell, 1, 0);
const cells = [Array.from({ length: 10 }, () => [])];
const numberOf = new Map([[' ', 0], ['\u00a0', 0]]);
for (const [name, rows] of cell) {
  numberOf.set(name, cells.length);
  cells.push(rows);
}
const drawCell = (code, on) => {
  numberOf.set(String.fromCharCode(code), cells.length);
  cells.push(Array.from({ length: 10 }, (_, y) => Array.from({ length: 6 }, (__, x) => (on(x, y) ? 1 : 0))));
};
// Lines: where they go (left, up, right, down) and how: 1 thin, 2 double. Heavy lines look like thin ones here.
const LINES = {
  '─━': '1010', '│┃': '0101', '┌┏╭': '0011', '┐┓╮': '1001', '└┗╰': '0110', '┘┛╯': '1100', '├┣': '0111', '┤┫': '1101', '┬┳': '1011', '┴┻': '1110', '┼╋': '1111',
  '═': '2020', '║': '0202', '╔': '0022', '╗': '2002', '╚': '0220', '╝': '2200', '╠': '0222', '╣': '2202', '╦': '2022', '╩': '2220', '╬': '2222',
};
for (const [names, ways] of Object.entries(LINES)) {
  const [left, up, right, down] = [...ways].map(Number);
  const two = Math.max(left, up, right, down) === 2;
  const on = (x, y) => (two
    ? ((y === 3 || y === 6) && ((left && x < 2) || (right && x > 3))) || ((x === 1 || x === 4) && ((up && y < 4) || (down && y > 5)))
      || (x >= 1 && x <= 4 && ((y === 3 && !up) || (y === 6 && !down))) || (y >= 3 && y <= 6 && ((x === 1 && !left) || (x === 4 && !right)))
    : (y === 4 && ((left && x <= 2) || (right && x >= 2))) || (x === 2 && ((up && y <= 4) || (down && y >= 4))));
  for (const name of names) drawCell(name.charCodeAt(0), on);
}
for (let n = 1; n <= 8; n++) drawCell(0x2580 + n, (x, y) => y >= 10 - (10 * n) / 8);
for (let n = 1; n <= 7; n++) drawCell(0x2590 - n, (x) => x < (6 * n) / 8);
drawCell(0x2580, (x, y) => y < 5);
drawCell(0x2590, (x) => x >= 3);
drawCell(0x2591, (x, y) => (x + y) % 3 === 0 && y % 2 === 0);
drawCell(0x2592, (x, y) => (x + y) % 2 === 0);
drawCell(0x2593, (x, y) => !((x + y) % 3 === 0 && y % 2 === 0));
const unknown = numberOf.get('□');
const cellOf = (code) => numberOf.get(String.fromCharCode(code)) ?? unknown;
data('win_cell_latin', 'tryte', Array.from({ length: 224 }, (_, i) => cellOf(32 + i)));
data('win_cell_shapes', 'tryte', Array.from({ length: 256 }, (_, i) => cellOf(0x2500 + i)));
data('win_cell_others', 'tryte', [...[...numberOf].filter(([name]) => name.charCodeAt(0) > 255 && (name.charCodeAt(0) < 0x2500 || name.charCodeAt(0) > 0x25ff))
  .flatMap(([name, number]) => [name.charCodeAt(0), number]), 0]);
out.push(`win_cell_unknown: .word ${unknown}`);
data('win_cell_masks', 'word', cells.flatMap((rows) => rows.map((row) => maskWord(row, 0))));

// --- pictures: strips of six pixels, colours and mask -----------------------------------------------------------------------

function strips(rows, width, shift) {
  const colours = [];
  const masks = [];
  for (let x = 0; x < width; x += 6) {
    for (const row of rows) {
      const moved = [...Array(shift).fill(null), ...row];
      const part = Array.from({ length: 6 }, (_, i) => moved[x + i] ?? null);
      masks.push(maskWord(part.map((c) => c !== null), 0));
      colours.push(colourWord(part.map((c) => c ?? 0), 0));
    }
  }
  return { colours, masks };
}
function picture(label, rows, width, shift = 0) {
  const { colours, masks } = strips(rows, width, shift);
  data(`${label}_colours`, 'word', colours);
  data(`${label}_masks`, 'word', masks);
  return `        .word ${width / 6}, ${rows.length}, ${label}_colours, ${label}_masks`;
}
const list = (label, lines) => out.push(`${label}:`, ...lines);
list('win_icons', Object.entries(icons).map(([name, rows]) => picture(`win_icon_${name}`, rows, 36, 2)));
list('win_small', Object.entries(small).map(([name, rows]) => picture(`win_small_${name}`, rows, 18)));
list('win_pointers', Object.entries(pointers).flatMap(([name, rows]) => [0, 1, 2].map((shift) => picture(`win_pointer_${name}${shift}`, rows, 18, shift))));

writeFileSync(new URL('../art.asm', import.meta.url), `${out.join('\n')}\n`);
console.log(`icons: ${Object.keys(icons).join(' ')}\nsmall: ${Object.keys(small).join(' ')}\npointers: ${Object.keys(pointers).join(' ')}`);
