// Trains the net of os/samples/DIGIT.C and writes its weights, os/samples/DIGITNET.H.
//   node tools/digit/train.mjs
// 324 trits go in, 54 units look at all of them, and 10 sums say how much the drawing looks like each digit. Every weight is -1, 0 or +1, and so is what
// a unit says. While it learns, each weight has a hidden number with a fraction; the net only ever uses that number's trit. The numbers are moved as if
// there were no rounding ("straight-through estimator"). The same seed gives the same net.
import { writeFileSync } from 'node:fs';
import { dice, draw, look, PAD, SIDE } from './drawings.mjs';

const INPUTS = SIDE * SIDE;
const UNITS = 54;
const DIGITS = 10;
const ROUNDS = Number(process.env.ROUNDS ?? 16);
const DRAWINGS = 20_000;
const BATCH = 50;
/** A unit says + from this sum on, and - from the opposite one down. */
const THRESHOLD = 14;

const random = dice(1958);
const numbers = (n, size) => Float32Array.from({ length: n }, () => (random() - 0.5) * 2 * size);
const layer = (n, size) => ({ value: numbers(n, size), slope: new Float32Array(n), mean: new Float32Array(n), square: new Float32Array(n) });
const first = layer(INPUTS * UNITS, 0.1);
const second = layer(UNITS * DIGITS, 0.1);
const bias = layer(UNITS, 0.01);
const end = layer(DIGITS, 0.01);

/** The trits of a table of weights: small ones, measured against the others of the same unit, become 0. */
function tritsOf(value, columns) {
  const trits = new Int8Array(value.length);
  for (let at = 0; at < value.length; at += columns) {
    const row = value.subarray(at, at + columns);
    const limit = (0.7 * row.reduce((sum, w) => sum + Math.abs(w), 0)) / columns;
    row.forEach((w, i) => (trits[at + i] = w > limit ? 1 : w < -limit ? -1 : 0));
  }
  return trits;
}

// 30 sums of the bias are one step of the hidden number.
const whole = (value, scale) => Int32Array.from(value, (w) => Math.round(w * scale));

function net() {
  return { first: tritsOf(first.value, INPUTS), second: tritsOf(second.value, UNITS), bias: whole(bias.value, 30), end: whole(end.value, 10) };
}

function run(n, seen) {
  const sums = new Int32Array(UNITS);
  const says = new Int8Array(UNITS);
  for (let u = 0; u < UNITS; u++) {
    let sum = n.bias[u];
    for (let i = 0, at = u * INPUTS; i < INPUTS; i++) {
      sum += n.first[at + i] * seen[i];
    }
    sums[u] = sum;
    says[u] = sum >= THRESHOLD ? 1 : sum <= -THRESHOLD ? -1 : 0;
  }
  const scores = new Int32Array(DIGITS);
  for (let d = 0; d < DIGITS; d++) {
    scores[d] = n.end[d];
    for (let u = 0; u < UNITS; u++) {
      scores[d] += n.second[d * UNITS + u] * says[u];
    }
  }
  return { sums, says, scores };
}

const best = (scores) => scores.indexOf(Math.max(...scores));

function learn(n, seen, digit) {
  const { sums, says, scores } = run(n, seen);
  const powers = Array.from(scores, (s) => Math.exp((s - Math.max(...scores)) * 0.25));
  const total = powers.reduce((a, b) => a + b, 0);
  const back = new Float32Array(UNITS);
  for (let d = 0; d < DIGITS; d++) {
    const wrong = powers[d] / total - (d === digit ? 1 : 0);
    end.slope[d] += wrong;
    for (let u = 0; u < UNITS; u++) {
      second.slope[d * UNITS + u] += wrong * says[u];
      back[u] += wrong * n.second[d * UNITS + u];
    }
  }
  for (let u = 0; u < UNITS; u++) {
    // Far beyond the threshold a small change of the sum changes nothing.
    if (Math.abs(sums[u]) < 3 * THRESHOLD && back[u] !== 0) {
      bias.slope[u] += back[u];
      for (let i = 0, at = u * INPUTS; i < INPUTS; i++) {
        first.slope[at + i] += back[u] * seen[i];
      }
    }
  }
}

let steps = 0;
function move(rate) {
  steps++;
  for (const l of [first, second, bias, end]) {
    for (let i = 0; i < l.value.length; i++) {
      const slope = l.slope[i] / BATCH;
      l.mean[i] = 0.9 * l.mean[i] + 0.1 * slope;
      l.square[i] = 0.999 * l.square[i] + 0.001 * slope * slope;
      const step = l.mean[i] / (1 - 0.9 ** Math.min(steps, 1000)) / (Math.sqrt(l.square[i] / (1 - 0.999 ** Math.min(steps, 100000))) + 1e-8);
      l.value[i] = Math.max(-1, Math.min(1, l.value[i] - rate * step));
      l.slope[i] = 0;
    }
  }
}

/** Shares that are right, on drawings it has never seen. */
export function judge(n, seed, count) {
  const other = dice(seed);
  const table = Array.from({ length: DIGITS }, () => new Array(DIGITS).fill(0));
  for (let i = 0; i < count; i++) {
    table[i % DIGITS][best(run(n, look(draw(i % DIGITS, other))).scores)]++;
  }
  return { right: table.reduce((sum, row, d) => sum + row[d], 0) / count, table };
}

for (let round = 0; round < ROUNDS; round++) {
  const rate = 0.004 * 0.5 * (1 + Math.cos((Math.PI * round) / ROUNDS)) + 0.0001;
  for (let i = 0; i < DRAWINGS; i += BATCH) {
    const n = net();
    for (let k = 0; k < BATCH; k++) {
      const digit = Math.floor(random() * DIGITS);
      learn(n, look(draw(digit, random)), digit);
    }
    move(rate);
  }
  console.log(`round ${round + 1}: ${(100 * judge(net(), 7, 2000).right).toFixed(1)} % right`);
}

const n = net();

// Ten drawings with what the net must see in them and say to them, for the test of DIGIT.C.
const others = dice(3);
const cases = Array.from({ length: DIGITS }, (_, digit) => {
  const pad = draw(digit, others);
  const seen = look(pad);
  const rows = Array.from({ length: SIDE }, (_, y) => Array.from(seen.subarray(SIDE * y, SIDE * (y + 1)), (t) => '-0+'[t + 1]).join(''));
  const ink = Array.from({ length: PAD }, (_, y) => Array.from(pad.subarray(PAD * y, PAD * (y + 1)), (i) => '.#'[i]).join(''));
  return [...ink, ...rows, Array.from(run(n, seen).scores).join(' ')].join('\n');
});
writeFileSync(new URL('../../tests/TernarySim.SystemImage.Tests/Shell/digits.txt', import.meta.url), `${cases.join('\n')}\n`);

const { right, table } = judge(n, 99, 10_000);
console.log(`${(100 * right).toFixed(2)} % of 10,000 new drawings\n${table.map((row, d) => `${d}: ${row.join(' ')}`).join('\n')}`);

// Eighteen weights are a word, the first one lowest.
const word = (trits) => trits.reduceRight((sum, t) => 3 * sum + t, 0);
const words = (trits) => Array.from({ length: trits.length / 18 }, (_, i) => word(Array.from(trits.subarray(18 * i, 18 * i + 18))));
const lines = (list) => {
  const text = [];
  for (let i = 0; i < list.length; i += 6) {
    text.push(`    ${list.slice(i, i + 6).join(', ')}`);
  }
  return text.join(',\n');
};
const zeros = (trits) => ((100 * trits.filter((t) => t === 0).length) / trits.length).toFixed(0);
writeFileSync(
  new URL('../../os/samples/DIGITNET.H', import.meta.url),
  `/* DIGITNET.H - the weights of DIGIT.C, made by
   tools/digit/train.mjs from ${(ROUNDS * DRAWINGS).toLocaleString('en-US')} drawings that a program has
   invented. Eighteen weights are one word: -1 subtract, 0 leave out, 1 add.
   ${zeros(n.first)} % of the first table are 0, ${zeros(n.second)} % of the second. It names
   ${(100 * right).toFixed(1)} % of 10,000 other drawings of the same kind; nobody has measured it
   with real handwriting. */
#define UNITS     ${UNITS}
#define THRESHOLD ${THRESHOLD}

const int first[UNITS][18] = {
${lines(words(n.first))}
};
const int second[10][UNITS / 18] = {
${lines(words(n.second))}
};
const int unit_start[UNITS] = {
${lines(Array.from(n.bias))}
};
const int digit_start[10] = { ${Array.from(n.end).join(', ')} };
`,
);
