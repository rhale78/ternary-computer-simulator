// interpolate functions on GF(3) with representatives -1,0,1 as polynomials mod 3
const V = [-1, 0, 1];
const mod3 = (n) => ((n % 3) + 3) % 3;
const names = []; for (let i = 0; i < 3; i++) for (let j = 0; j < 3; j++) names.push([i, j]);
function solve(f) {
  // unknown c[k], sum c_k x^i y^j = f(x,y) mod 3 at 9 points
  const A = [], b = [];
  for (const x of V) for (const y of V) { A.push(names.map(([i, j]) => mod3(x ** i * y ** j)).slice()); b.push(mod3(f(x, y))); }
  // gaussian elimination mod 3
  const n = 9; const M = A.map((row, r) => [...row, b[r]]);
  for (let c = 0; c < n; c++) {
    let p = c; while (p < n && M[p][c] === 0) p++;
    if (p === n) throw new Error('singular');
    [M[c], M[p]] = [M[p], M[c]];
    const inv = M[c][c] === 1 ? 1 : 2; for (let k = 0; k <= n; k++) M[c][k] = mod3(M[c][k] * inv);
    for (let r = 0; r < n; r++) { if (r !== c && M[r][c] !== 0) { const m = M[r][c]; for (let k = 0; k <= n; k++) M[r][k] = mod3(M[r][k] - m * M[c][k]); } }
  }
  return M.map((r) => r[n]);
}
const fmt = (c) => { const rep = (v) => (v === 2 ? -1 : v); const terms = []; c.forEach((v, k) => { if (v) { const [i, j] = names[k]; const mono = (i ? 'x' + (i > 1 ? '²' : '') : '') + (j ? 'y' + (j > 1 ? '²' : '') : ''); const co = rep(v); terms.push((co === 1 ? '+' : '−') + (mono ? ' ' + mono : ' 1')); } }); return terms.join(' '); };
const fs = { MIN: Math.min, MAX: Math.max, CONS: (a, b) => (a === b ? a : 0), ANY: (a, b) => Math.sign(a + b), NTI: (a) => (a === -1 ? 1 : -1), PTI: (a) => (a === 1 ? -1 : 1), STI: (a) => -a };
for (const [n, f] of Object.entries(fs)) { const c = solve((x, y) => f(x, y)); console.log(n.padEnd(5), fmt(c)); }
// verify polynomials
const check = (n, c) => { for (const x of V) for (const y of V) { let v = 0; c.forEach((co, k) => { const [i, j] = names[k]; v += co * x ** i * y ** j; }); v = mod3(v); const e = mod3(fs[n](x, y)); if (v !== e) return false; } return true; };
for (const n of Object.keys(fs)) { console.log(n, 'verified', check(n, solve((x, y) => fs[n](x, y)))); }
