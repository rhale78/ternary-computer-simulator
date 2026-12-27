// radix economy
const N = 3 ** 18;
console.log('r  r/ln r   digits for N=3^18   cost r*ceil(log_r N)');
for (let r = 2; r <= 10; r++) {
  let d = 0; let p = 1; while (p < N) { p *= r; d++; }
  console.log(r, (r / Math.log(r)).toFixed(4), d, r * d);
}
console.log('e', (Math.E / 1).toFixed(4), 'e/ln e =', (Math.E / Math.log(Math.E)).toFixed(4));
console.log('3 vs 2 ratio', (3 / Math.log(3)) / (2 / Math.log(2)));
// per-bit price from transistor counts
console.log('STI/INV', 8 / 2, 'MIN/AND2', 16 / 6, 'SUM/XOR2', 36 / 12, 'per bit', 3 / Math.log2(3), (16 / 6) / Math.log2(3), 4 / Math.log2(3));
// 14 trits vs bits
console.log('3^14', 3 ** 14, 'bits', 14 * Math.log2(3), '3^13', 3 ** 13, 'digits', Math.log10(3 ** 13), 'u', 1 / (3 ** 13 + 1), 'ieee single u', 2 ** -24);
// cost model with wires: C = r * n  compare 2 vs 3 for same N, with n digits real
const Ns = [3 ** 9, 3 ** 18, 3 ** 27];
for (const n of Ns) { const b = Math.ceil(Math.log2(n)); const t = Math.round(Math.log(n) / Math.log(3)); console.log('N', n, 'bits', b, 'trits', t, 'binary cost', 2 * b, 'ternary cost', 3 * t); }
