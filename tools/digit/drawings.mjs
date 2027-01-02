// Drawings of digits that nobody has drawn. Each digit has a few ways to write it, given by some points; a smooth line runs through them. Then
// everything is made a little wrong, as a hand does it: points move, the whole is leaned, turned, made narrow or wide, large or small.
// So the net of os/samples/DIGIT.C learns from pictures that belong to this project, and from nobody's handwriting.

/** Side of the pad in DIGIT.C, in pixels. */
export const PAD = 81;
/** Side of the picture that the net sees. */
export const SIDE = 18;

/** Numbers from 0 to 1, the same ones for the same seed. */
export function dice(seed) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

// x to the right, y downwards, both from 0 to 1. A stroke whose first element is 'line' has corners.
const WAYS = [
  [
    [[[0.5, 0], [0.1, 0.2], [0, 0.55], [0.2, 0.92], [0.55, 1], [0.9, 0.8], [1, 0.4], [0.8, 0.08], [0.48, 0]]],
    [[[0.7, 0.05], [0.25, 0.1], [0, 0.5], [0.2, 0.93], [0.6, 0.97], [0.97, 0.6], [0.85, 0.15], [0.55, 0.02]]],
  ],
  [
    [['line', [0.5, 0], [0.5, 1]]],
    [['line', [0.2, 0.25], [0.55, 0], [0.55, 1]]],
    [['line', [0.2, 0.25], [0.5, 0], [0.5, 1]], ['line', [0.15, 1], [0.85, 1]]],
  ],
  [
    [[[0.05, 0.25], [0.3, 0.02], [0.75, 0.05], [0.9, 0.3], [0.6, 0.62], [0.05, 1]], ['line', [0.05, 1], [1, 1]]],
    [[[0.05, 0.22], [0.4, 0], [0.88, 0.15], [0.75, 0.5], [0.3, 0.85], [0.05, 0.98], [0.2, 0.8], [0.5, 0.95], [1, 0.95]]],
    [['line', [0.05, 0.05], [0.9, 0.05], [0.9, 0.5], [0.08, 0.5], [0.08, 1], [0.95, 1]]],
  ],
  [
    [[[0.05, 0.12], [0.45, 0], [0.88, 0.2], [0.7, 0.42], [0.35, 0.48]], [[0.35, 0.48], [0.85, 0.58], [0.92, 0.82], [0.5, 1], [0.02, 0.88]]],
    [['line', [0.08, 0.02], [0.9, 0.02], [0.42, 0.4]], [[0.42, 0.4], [0.85, 0.5], [0.92, 0.8], [0.5, 1], [0.03, 0.9]]],
  ],
  [
    [['line', [0.3, 0], [0.02, 0.6], [1, 0.6]], ['line', [0.7, 0.25], [0.7, 1]]],
    [['line', [0.1, 0], [0.08, 0.5], [0.85, 0.5]], ['line', [0.85, 0], [0.85, 1]]],
    [['line', [0.72, 1], [0.72, 0], [0, 0.68], [1, 0.68]]],
  ],
  [
    [['line', [0.9, 0.02], [0.2, 0.02], [0.12, 0.42]], [[0.12, 0.42], [0.5, 0.34], [0.92, 0.55], [0.85, 0.88], [0.45, 1], [0.03, 0.9]]],
    [['line', [0.95, 0], [0.12, 0], [0.12, 0.45]], [[0.12, 0.45], [0.7, 0.4], [0.95, 0.7], [0.65, 0.98], [0.05, 0.98]]],
    [['line', [0.92, 0.03], [0.08, 0.03], [0.08, 0.5], [0.92, 0.5], [0.92, 1], [0.05, 1]]],
  ],
  [
    [[[0.8, 0.02], [0.35, 0.2], [0.05, 0.6], [0.15, 0.93], [0.55, 1], [0.92, 0.8], [0.75, 0.52], [0.35, 0.52], [0.08, 0.72]]],
    [[[0.45, 0], [0.12, 0.4], [0.05, 0.8], [0.4, 1], [0.85, 0.9], [0.88, 0.62], [0.5, 0.5], [0.1, 0.68]]],
  ],
  [
    [['line', [0.02, 0.02], [0.95, 0.02], [0.35, 1]]],
    [['line', [0.02, 0.02], [0.95, 0.02], [0.4, 1]], ['line', [0.3, 0.5], [0.88, 0.5]]],
    [['line', [0.05, 0.18], [0.05, 0.02], [0.92, 0.02]], [[0.92, 0.02], [0.6, 0.45], [0.45, 1]]],
  ],
  [
    [[[0.82, 0.12], [0.45, 0], [0.12, 0.2], [0.45, 0.45], [0.9, 0.72], [0.55, 1], [0.08, 0.78], [0.45, 0.5], [0.85, 0.25], [0.78, 0.1]]],
    [[[0.5, 0], [0.15, 0.2], [0.5, 0.45], [0.85, 0.22], [0.5, 0]], [[0.5, 0.45], [0.05, 0.75], [0.5, 1], [0.95, 0.75], [0.5, 0.45]]],
  ],
  [
    [[[0.88, 0.2], [0.5, 0], [0.08, 0.25], [0.35, 0.52], [0.8, 0.38], [0.88, 0.18]], ['line', [0.88, 0.15], [0.82, 1]]],
    [[[0.85, 0.15], [0.45, 0], [0.08, 0.25], [0.4, 0.5], [0.88, 0.25], [0.88, 0.65], [0.6, 0.95], [0.15, 0.97]]],
  ],
];

/** Points close to each other on a smooth line through the given ones (Catmull-Rom). */
function smooth(points) {
  const at = (i) => points[Math.max(0, Math.min(points.length - 1, i))];
  const line = [];
  for (let i = 0; i + 1 < points.length; i++) {
    const [p, q, r, s] = [at(i - 1), at(i), at(i + 1), at(i + 2)];
    for (let k = 0; k < 12; k++) {
      const t = k / 12;
      line.push([0, 1].map((n) => 0.5 * (2 * q[n] + (r[n] - p[n]) * t + (2 * p[n] - 5 * q[n] + 4 * r[n] - s[n]) * t * t + (3 * q[n] - p[n] - 3 * r[n] + s[n]) * t * t * t)));
    }
  }
  return [...line, points.at(-1)];
}

/** One pad with a digit on it: 1 where there is ink. */
export function draw(digit, random) {
  const between = (a, b) => a + (b - a) * random();
  const about = (spread) => (random() + random() + random() - 1.5) * spread;
  const ways = WAYS[digit];
  const way = ways[Math.floor(random() * ways.length)];
  const height = between(28, 70);
  const width = digit === 1 ? height * between(0.35, 0.7) : height * between(0.45, 0.95);
  const lean = about(0.35);
  const turn = about(0.22);
  const brush = between(1.6, 3.6);
  const [left, top] = [PAD / 2 + about(8), PAD / 2 + about(8)];
  const place = ([x, y]) => {
    const [a, b] = [(x - 0.5) * width - lean * (y - 0.5) * height, (y - 0.5) * height];
    return [left + a * Math.cos(turn) - b * Math.sin(turn), top + a * Math.sin(turn) + b * Math.cos(turn)];
  };
  const pad = new Uint8Array(PAD * PAD);
  for (const stroke of way) {
    const isLine = stroke[0] === 'line';
    const points = (isLine ? stroke.slice(1) : stroke).map(([x, y]) => [x + about(0.09), y + about(0.09)]);
    const line = (isLine ? points : smooth(points)).map(place);
    for (let i = 0; i + 1 < line.length; i++) {
      const [[x1, y1], [x2, y2]] = [line[i], line[i + 1]];
      const steps = Math.ceil(Math.hypot(x2 - x1, y2 - y1)) + 1;
      for (let k = 0; k <= steps; k++) {
        dab(pad, x1 + ((x2 - x1) * k) / steps, y1 + ((y2 - y1) * k) / steps, brush);
      }
    }
  }
  return pad;
}

function dab(pad, x, y, brush) {
  for (let py = Math.max(0, Math.ceil(y - brush)); py <= Math.min(PAD - 1, y + brush); py++) {
    for (let px = Math.max(0, Math.ceil(x - brush)); px <= Math.min(PAD - 1, x + brush); px++) {
      if ((px - x) ** 2 + (py - y) ** 2 <= brush * brush) {
        pad[py * PAD + px] = 1;
      }
    }
  }
}

/**
 * What the net sees: 18 by 18 trits, + ink, - paper, 0 a border between the two. The drawing is moved to the middle, and its longer side fills 16 places.
 * look() in DIGIT.C does the same in whole numbers; a test compares the two. Null for an empty pad.
 */
export function look(pad) {
  let [x1, x2, y1, y2] = [PAD, -1, PAD, -1];
  pad.forEach((ink, i) => {
    if (ink) {
      const [x, y] = [i % PAD, Math.floor(i / PAD)];
      [x1, x2, y1, y2] = [Math.min(x1, x), Math.max(x2, x), Math.min(y1, y), Math.max(y2, y)];
    }
  });
  if (x2 < 0) {
    return null;
  }
  const side = Math.max(x2 - x1, y2 - y1) + 1;
  // Three looks for each place, in both directions.
  const place = (sum, i) => Math.trunc((sum * 48 + (2 * i - 53) * side) / 96);
  const seen = new Int8Array(SIDE * SIDE);
  for (let i = 0; i < 3 * SIDE; i++) {
    const y = place(y1 + y2, i);
    for (let k = 0; k < 3 * SIDE; k++) {
      const x = place(x1 + x2, k);
      if (x >= 0 && x < PAD && y >= 0 && y < PAD && pad[y * PAD + x]) {
        seen[Math.floor(i / 3) * SIDE + Math.floor(k / 3)]++;
      }
    }
  }
  return seen.map((count) => (count >= 6 ? 1 : count <= 2 ? -1 : 0));
}
