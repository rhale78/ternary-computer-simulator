function run(outcomes, backward) { let c = 0, miss = 0; for (const o of outcomes) { const pred = c > 0 ? 1 : c < 0 ? -1 : (backward ? 1 : -1); if (pred !== o) miss++; c = Math.sign(c + o); } return miss; }
const rep = (a, n) => Array.from({ length: n }, () => a).flat();
const loopN = (N) => [...Array(N - 1).fill(1), -1];
const cases = {
  'loop N=10, run once (backward)': [loopN(10), true],
  'loop N=10, run 100 times': [rep(loopN(10), 100), true],
  'loop N=2, run 100 times': [rep(loopN(2), 100), true],
  'always taken, 1000 times (backward)': [Array(1000).fill(1), true],
  'always taken, 1000 times (forward)': [Array(1000).fill(1), false],
  'never taken, 1000 times (forward)': [Array(1000).fill(-1), false],
  'alternating T,N,T,N... x 500 (backward)': [rep([1, -1], 500), true],
  'alternating (forward)': [rep([1, -1], 500), false],
  'T,T,N repeated (backward)': [rep([1, 1, -1], 333), true],
};
for (const [n, [o, b]] of Object.entries(cases)) { const m = run(o, b); console.log(n.padEnd(44), o.length, 'branches', m, 'misses', (100 * m / o.length).toFixed(1) + '%'); }
// cost model: correct taken = 1 bubble, wrong = 2 bubbles, correct not-taken = 0
function cost(outcomes, backward) { let c = 0, b = 0; for (const o of outcomes) { const pred = c > 0 ? 1 : c < 0 ? -1 : (backward ? 1 : -1); if (pred === o) { b += o === 1 ? 1 : 0; } else { b += 2; } c = Math.sign(c + o); } return b; }
console.log('bubbles loop N=1000 b=3', cost(loopN(1000), true), 'per round', cost(loopN(1000), true) / 1000);
console.log('model T = N(b+2)+..: N=1000,b=3 ->', 1000 * 5, ' measured 5027; with load-use', 6026, 'diff', 6026 - 5027);
