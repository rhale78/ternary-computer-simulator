// redundant digit set {-2..2}, radix 3: constant-depth addition
function transfer(s) { return s >= 2 ? 1 : s <= -2 ? -1 : 0; }
function addRedundant(x, y) { // arrays low-first digits in [-2,2]
  const n = Math.max(x.length, y.length) + 1; const X = [...x, ...Array(n - x.length).fill(0)], Y = [...y, ...Array(n - y.length).fill(0)];
  const s = X.map((v, i) => v + Y[i]); const t = s.map(transfer); const w = s.map((v, i) => v - 3 * t[i]);
  const z = w.map((v, i) => v + (i > 0 ? t[i - 1] : 0));
  return { s, t, w, z };
}
const val = (d) => d.reduce((a, v, i) => a + v * 3 ** i, 0);
let bad = 0, maxz = 0, maxw = 0;
for (let trial = 0; trial < 200000; trial++) {
  const n = 1 + Math.floor(Math.random() * 12);
  const x = Array.from({ length: n }, () => Math.floor(Math.random() * 5) - 2), y = Array.from({ length: n }, () => Math.floor(Math.random() * 5) - 2);
  const r = addRedundant(x, y);
  if (val(r.z) !== val(x) + val(y)) bad++;
  for (const v of r.z) maxz = Math.max(maxz, Math.abs(v)); for (const v of r.w) maxw = Math.max(maxw, Math.abs(v));
}
console.log('redundant add: bad', bad, 'max |z|', maxz, 'max |w|', maxw);
// exhaustive single position: s in [-4,4]
for (let s = -4; s <= 4; s++) { const t = transfer(s), w = s - 3 * t; console.log('s', s, 't', t, 'w', w); }
// Balanced ternary {-1,0,1} is not redundant: need carry. Count how far a carry can ripple: all-ones + 1 : 111..1 + 001 -> carry ripples n
// prefix adder via function composition: stage function f_i(cin) -> cout for digits (a,b)
const sum = (a, b) => { const t = a + b; return t > 1 ? t - 3 : t < -1 ? t + 3 : t; };
function stageFn(a, b) { const f = {}; for (const c of [-1, 0, 1]) { const t = a + b + c; f[c] = t > 1 ? 1 : t < -1 ? -1 : (t === 1 && false) ? 1 : 0; } return f; }
// careful: carry out for t in [-3,3]: t=2,3 -> 1; t=-2,-3 -> -1; else 0
function carryOut(t) { return t >= 2 ? 1 : t <= -2 ? -1 : 0; }
function stage(a, b) { const f = {}; for (const c of [-1, 0, 1]) { f[c] = carryOut(a + b + c); } return f; }
const comp = (g, f) => { const h = {}; for (const c of [-1, 0, 1]) { h[c] = g[f[c]]; } return h; }; // apply f then g
function toDigits(v, n) { const d = []; let m = v; for (let i = 0; i < n; i++) { let r = ((m % 3) + 3) % 3; if (r === 2) r = -1; d.push(r); m = (m - r) / 3; } return d; }
let bad2 = 0; const n = 18, M = (3 ** n - 1) / 2;
for (let trial = 0; trial < 100000; trial++) {
  const a = Math.floor(Math.random() * (2 * M + 1)) - M, b = Math.floor(Math.random() * (2 * M + 1)) - M;
  const A = toDigits(a, n), B = toDigits(b, n);
  const fs = A.map((x, i) => stage(x, B[i]));
  // sequential carries
  let c = 0; const seqC = [0]; for (let i = 0; i < n; i++) { c = fs[i][c]; seqC.push(c); }
  // prefix by tree: compute P[i] = f_{i} o ... o f_0 using log-depth combine
  let layer = fs.map((f, i) => ({ lo: i, hi: i, f }));
  // simple Kogge-Stone style
  let P = fs.map((f) => f); let d = 1; let depth = 0;
  while (d < n) { const Q = P.map((p, i) => (i >= d ? comp(p, P[i - d]) : p)); P = Q; d *= 2; depth++; }
  for (let i = 0; i < n; i++) { if (P[i][0] !== seqC[i + 1]) bad2++; }
  if (trial === 0) console.log('prefix depth for n=18:', depth);
}
console.log('prefix carries bad', bad2);
// number of distinct carry functions of a block (function {-1,0,1}->{-1,0,1}, monotone)
const seen = new Set(); for (let a = -1; a <= 1; a++) for (let b = -1; b <= 1; b++) { const f = stage(a, b); seen.add(JSON.stringify(f)); }
console.log('distinct single-stage carry functions', seen.size, [...seen]);
// closure under composition
let S = new Map([...seen].map((k) => [k, JSON.parse(k)])); let ch = true;
while (ch) { ch = false; for (const f of [...S.values()]) for (const g of [...S.values()]) { const h = comp(g, f); const k = JSON.stringify(h); if (!S.has(k)) { S.set(k, h); ch = true; } } }
console.log('closure of block carry functions', S.size);
for (const v of S.values()) console.log(JSON.stringify(v));
