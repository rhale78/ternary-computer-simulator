import { toBT, fromBT } from './bt.mjs';
// uniqueness for k trits
for (const k of [1, 2, 3, 4, 5, 6, 8]) {
  const seen = new Map(); let ok = true; const M = (3 ** k - 1) / 2;
  const total = 3 ** k;
  for (let i = 0; i < total; i++) { let v = 0, m = i; for (let j = 0; j < k; j++) { const t = (m % 3) - 1; m = Math.floor(m / 3); v += t * 3 ** j; } if (seen.has(v)) ok = false; seen.set(v, 1); }
  console.log(k, 'values', seen.size, 'expected', total, 'range', M, 'distinct', ok && seen.size === total, 'min', Math.min(...seen.keys()), 'max', Math.max(...seen.keys()));
}
// rounding: dropping low trit gives nearest; check |n| <= 3^9
let bad = 0, maxErr = 0;
for (let n = -20000; n <= 20000; n++) {
  const s = toBT(n); const q = s.length > 1 ? fromBT(s.slice(0, -1)) : 0;
  const err = Math.abs(n / 3 - q); maxErr = Math.max(maxErr, err);
  if (err > 1 / 3 + 1e-12) bad++;
  if (Math.abs(n / 3 - q) > 0.5) bad++;
}
console.log('rounding bad', bad, 'maxErr', maxErr);
// leading trit sign
let bad2 = 0; for (let n = -5000; n <= 5000; n++) { const s = toBT(n); const lead = s.replace(/^0+/, '')[0]; const sg = n === 0 ? 0 : lead === 'T' ? -1 : 1; if (sg !== Math.sign(n)) bad2++; }
console.log('lead sign bad', bad2);
console.log('18 trits', (3 ** 18 - 1) / 2, '9 trits', (3 ** 9 - 1) / 2);
// Bachet: weights w_k=3^k, partial sums
console.log([0,1,2,3].map(k => (3 ** (k + 1) - 1) / 2));
// shift right by 2 trits rounds to nearest 9
let bad3 = 0; for (let n = -9000; n <= 9000; n++) { const s = toBT(n, 12); const q = fromBT(s.slice(0, -2)); if (Math.abs(n / 9 - q) > 0.5 + 1e-12) bad3++; if (Math.abs(n/9 - q) > 4/9 + 1e-12) bad3++; }
console.log('shift2 bad', bad3);
