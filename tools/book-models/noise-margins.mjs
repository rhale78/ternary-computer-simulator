// Noise margins of r equally spaced levels between -5 V and +5 V, Gaussian noise of standard deviation sigma on each level.
function erfc(x) { // Numerical Recipes erfcc, relative error below 1.2e-7
  const z = Math.abs(x); const t = 1 / (1 + 0.5 * z);
  const r = t * Math.exp(-z * z - 1.26551223 + t * (1.00002368 + t * (0.37409196 + t * (0.09678418 + t * (-0.18628806 + t * (0.27886807 + t * (-1.13520398 + t * (1.48851587 + t * (-0.82215223 + t * 0.17087277)))))))));
  return x >= 0 ? r : 2 - r;
}
const Q = (x) => 0.5 * erfc(x / Math.SQRT2);
const span = 10; // volts, -5 .. +5
const ser = (r, sigma) => { const margin = span / (2 * (r - 1)); return 2 * (1 - 1 / r) * Q(margin / sigma); };
console.log('symbol error probability, levels r, sigma volts');
console.log('sigma  r=2          r=3          r=4          r=5');
for (const sigma of [0.4, 0.6, 0.8, 1.0, 1.25]) {
  console.log(sigma.toFixed(2).padEnd(6), [2, 3, 4, 5].map((r) => ser(r, sigma).toExponential(2).padEnd(12)).join(' '));
}
// the largest sigma that keeps the symbol error below 1e-12
function maxSigma(r, target) { let lo = 0.001, hi = 20; for (let i = 0; i < 100; i++) { const mid = (lo + hi) / 2; if (ser(r, mid) > target) { hi = mid; } else { lo = mid; } } return lo; }
console.log('\nr  margin(V)  bits/symbol  max sigma for 1e-12 (V)  ratio to binary');
const base = maxSigma(2, 1e-12);
for (const r of [2, 3, 4, 5]) { const m = span / (2 * (r - 1)); const s = maxSigma(r, 1e-12); console.log(r, m.toFixed(3), Math.log2(r).toFixed(3), s.toFixed(3), (s / base).toFixed(3)); }
// the time to arrive (RC charging from a rail): t = tau * ln(distance / allowed error)
console.log('\narrival times in time constants: ln(10/5) =', Math.log(2).toFixed(3), ' ln(10/2.5) =', Math.log(4).toFixed(3), ' ratio', (Math.log(4) / Math.log(2)).toFixed(3));
// Q(x)=1e-12 check
let x = 7; while (Q(x) > 1e-12) { x += 0.001; } console.log('Q(x)=1e-12 at x =', x.toFixed(3));
