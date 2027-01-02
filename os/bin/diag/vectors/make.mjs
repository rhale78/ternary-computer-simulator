// Makes os/bin/diag/vectors.asm: what the instructions of the T18 must answer. The right results are worked out here,
// from docs/spec/01-isa.md and with the numbers of JavaScript, so a mistake of the processor cannot hide in them.
// node os/bin/diag/vectors/make.mjs
import { writeFileSync } from 'node:fs';

const TRITS = 18;
const SIZE = 3n ** 18n;
const MAX = (SIZE - 1n) / 2n;
const big = BigInt;
const abs = (n) => (n < 0n ? -n : n);
const sign = (n) => (n > 0n ? 1n : n < 0n ? -1n : 0n);
const mod = (n, m) => ((n % m) + m) % m;
const wrap = (n) => mod(n + MAX, SIZE) - MAX;
const high = (n) => (n - wrap(n)) / SIZE;

const trits = (n) => {
  const all = [];
  for (let rest = n, i = 0; i < TRITS; i++) {
    const low = mod(rest + 1n, 3n) - 1n;
    all.push(Number(low));
    rest = (rest - low) / 3n;
  }
  return all;
};
const word = (all) => all.reduceRight((sum, trit) => sum * 3n + big(trit), 0n);
const each = (a, b, f) => word(trits(a).map((t, i) => f(t, trits(b)[i])));
const dot = (a, b) => trits(a).reduce((all, t, i) => all + big(Number(t) * Number(trits(b)[i])), 0n);
const count = (n) => Number(mod(n + 13n, 27n) - 13n);
const shift = (a, n) => word(Array.from({ length: TRITS }, (_, i) => trits(a)[i - n] ?? 0));
const turn = (a, n) => word(Array.from({ length: TRITS }, (_, i) => trits(a)[(i - n + 2 * TRITS) % TRITS]));

// A result with S and C. S is the sign of the exact result.
const sum = (exact) => ({ r: wrap(exact), c: sign(high(exact)), s: high(exact) !== 0n ? sign(high(exact)) : sign(wrap(exact)) });
const logic = (r) => ({ r, c: 0n, s: sign(r) });

// Coded decimal: six digits of three trits. What DAA and DAS must answer is simply the sum in decimal: six digits of it,
// and the seventh in C.
const decimal = (exact) => {
  const c = Math.trunc(exact / 1000000);
  const r = coded(exact % 1000000);
  return { r, c: big(c), s: c !== 0 ? big(c) : sign(r) };
};
const coded = (n) => [...String(Math.abs(n)).padStart(6, '0')].reduce((all, d) => all * 27n + big(d), 0n) * big(Math.sign(n));

const all = (text) => word([...text.replaceAll(' ', '')].reverse().map((c) => (c === '+' ? 1 : c === '-' ? -1 : 0)));
const STRIPES = all('+-0+-0+-0+-0+-0+-0');
const CHECKS = all('-0+-0+-0+-0+-0+-0+');
const BLOCKS = all('+++000---+++000---');
const pairs = [
  [0n, 0n], [1n, -1n], [40n, 2n], [MAX, 1n], [-MAX, -1n], [MAX, MAX], [-MAX, MAX], [9841n, 1n], [STRIPES, CHECKS],
  [BLOCKS, STRIPES], [CHECKS, -9841n], [123456789n, -98765n], [-31415926n, 9841n], [88573n, 88573n],
];
const divisions = [
  [0n, 5n], [7n, 2n], [-7n, 2n], [7n, -2n], [-7n, -2n], [MAX, 1n], [MAX, -1n], [MAX, MAX], [-MAX, 9841n], [123456789n, 1000n],
  [5n, 123456789n], [STRIPES, CHECKS], [BLOCKS, 81n], [-100000000n, 7n], [19683n, 9841n],
];
const shifts = [
  [MAX, 0n], [MAX, 1n], [-MAX, -1n], [STRIPES, 5n], [CHECKS, -7n], [BLOCKS, 13n], [BLOCKS, -13n], [1n, 9n], [123456789n, 14n], [STRIPES, 9841n],
];
const singles = [0n, 1n, -1n, MAX, -MAX, STRIPES, CHECKS, BLOCKS, 123456789n, -9841n].map((b) => [77n, b]);
const lines = [];

// before: the flags S + 3C when the instruction starts. a: the first operand, b: the second.
function add(number, name, a, b, f, before = 0n) {
  const { r, s, c } = f(a, b, before);
  lines.push(`        .word ${[number, a, b, before, r, s + 3n * c].join(', ')} ; ${name}`);
}
const every = (number, name, list, f, before) => list.forEach(([a, b], i) => add(number, name, a, b, f, before?.(i)));
const carries = (i) => [0n, 3n, -3n, 1n, -1n][i % 5];
const carry = (flags) => sign(flags - (mod(flags + 1n, 3n) - 1n));
const low = (flags) => mod(flags + 1n, 3n) - 1n;

every(5, 'MOV', pairs, (a, b, f) => ({ r: b, s: low(f), c: carry(f) }), (i) => [4n, -4n, 2n, -2n][i % 4]);
every(6, 'ADD', pairs, (a, b) => sum(a + b), carries);
every(7, 'SUB', pairs, (a, b) => sum(a - b), carries);
for (const c of [3n, 0n, -3n]) {
  every(8, 'ADC', pairs, (a, b, f) => sum(a + b + carry(f)), () => c);
  every(9, 'SBB', pairs, (a, b, f) => sum(a - b + carry(f)), () => c);
}
every(10, 'CMP', pairs, (a, b) => ({ ...sum(a - b), r: a }), carries);
every(11, 'NEG', singles, (a, b) => logic(-b), carries);
every(12, 'ABS', singles, (a, b) => logic(abs(b)), carries);
every(13, 'SGN', singles, (a, b) => logic(sign(b)), carries);
every(14, 'AND', pairs, (a, b) => logic(each(a, b, Math.min)), carries);
every(15, 'OR', pairs, (a, b) => logic(each(a, b, Math.max)), carries);
every(16, 'XOR', pairs, (a, b) => logic(each(a, b, (x, y) => ((x + y + 4) % 3) - 1)), carries);
every(17, 'MSK', pairs, (a, b) => logic(each(a, b, (x, y) => x * y)), carries);
every(18, 'SHL', shifts, (a, b) => logic(shift(a, count(b))), carries);
every(19, 'SHR', shifts, (a, b) => logic(shift(a, -count(b))), carries);
every(20, 'ROL', shifts, (a, b) => logic(turn(a, count(b))), carries);
every(21, 'NTI', singles, (a, b) => logic(each(b, 0n, (x) => (x < 0 ? 1 : -1))), carries);
every(22, 'PTI', singles, (a, b) => logic(each(b, 0n, (x) => (x > 0 ? -1 : 1))), carries);
every(28, 'CNS', pairs, (a, b) => logic(each(a, b, (x, y) => (x === y ? x : 0))), carries);
every(31, 'DOT', pairs, (a, b, f) => ({ r: dot(a, b), s: low(f), c: carry(f) }), carries);
every(23, 'MUL', pairs, (a, b) => sum(a * b), carries);
every(23, 'MUL', divisions, (a, b) => sum(a * b), carries);
every(24, 'MULH', pairs, (a, b) => logic(high(a * b)), carries);
every(25, 'DIV', divisions, (a, b) => logic(a / b), carries);
every(26, 'MOD', divisions, (a, b) => logic(a % b), carries);
for (const [a, b] of [[7, 5], [123456, 654321], [999999, 1], [-7, -5], [-999999, -999999], [500000, 500000], [0, 0], [98, 13], [999999, 999999], [-95, -8], [808080, 191919]]) {
  const raw = coded(a) + coded(b);
  add(29, 'DAA', 77n, wrap(raw), () => decimal(a + b), sum(raw).s + 3n * sum(raw).c);
}
for (const [a, b] of [[12, 5], [5, 12], [100000, 1], [1, 100000], [654321, 654321], [-12, -5], [999999, 123456], [50, 49]]) {
  const raw = coded(a) - coded(b);
  add(30, 'DAS', 77n, wrap(raw), () => decimal(a - b), sum(raw).s + 3n * sum(raw).c);
}

const head = `; vectors.asm - what the instructions of the processor must answer. Made by vectors/make.mjs; change that instead.
; Each line: operation, first operand, second operand, flags before (S + 3C), result, flags after. 0 is the end.

        .data
diag_vectors:
`;
writeFileSync(new URL('../vectors.asm', import.meta.url), `${head}${lines.join('\n')}\n        .word 0\n`);
console.log(`${lines.length} cases`);
