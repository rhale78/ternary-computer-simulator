// Which sets of cells of the TERN-1 gate library are functionally complete (with the three rails as free constants),
// and which complete set has the fewest transistors? Costs from docs/hardware/gates.md.
const V = [-1, 0, 1];
const sum = (a, b) => { const t = a + b; return t > 1 ? t - 3 : t < -1 ? t + 3 : t; };
const un = {
  STI: [8, (a) => -a], NTI: [2, (a) => (a === -1 ? 1 : -1)], PTI: [2, (a) => (a === 1 ? -1 : 1)],
  ISZ: [6, (a) => (a === 0 ? 1 : -1)], ISP: [4, (a) => (a === 1 ? 1 : -1)],
};
const bin = {
  MIN: [16, Math.min], MAX: [16, Math.max], NMIN: [18, (a, b) => -Math.min(a, b)], NMAX: [18, (a, b) => -Math.max(a, b)],
  SUM: [36, sum], CONS: [16, (a, b) => (a === b ? a : 0)], ANY: [24, (a, b) => Math.sign(a + b)], MUL: [22, (a, b) => a * b],
  LEAD: [18, (a, b) => (a !== 0 ? a : b)], SAME: [28, (a, b) => (a === b ? 1 : -1)],
  WEBB: [Infinity, (a, b) => { const m = Math.max(a, b); return m === 1 ? -1 : m + 1; }], // not a cell of the library
};
const enc = (f) => f.join(',');
function unaryCount(uNames, bNames) {
  const set = new Map(); const add = (f) => { const k = enc(f); if (!set.has(k)) { set.set(k, f); return true; } return false; };
  add(V.slice()); add([-1, -1, -1]); add([0, 0, 0]); add([1, 1, 1]); // identity and the three rails
  let changed = true;
  while (changed) {
    changed = false; const cur = [...set.values()];
    for (const n of uNames) for (const g of cur) { if (add(g.map(un[n][1]))) { changed = true; } }
    for (const n of bNames) for (const g of cur) for (const h of cur) { if (add(g.map((v, i) => bin[n][1](v, h[i])))) { changed = true; } }
  }
  return set.size;
}
const U = Object.keys(un), B = Object.keys(bin).filter((n) => n !== 'WEBB');
const results = [];
for (let mu = 0; mu < 1 << U.length; mu++) {
  for (let mb = 1; mb < 1 << B.length; mb++) {
    const us = U.filter((_, i) => mu >> i & 1), bs = B.filter((_, i) => mb >> i & 1);
    const cost = us.reduce((a, n) => a + un[n][0], 0) + bs.reduce((a, n) => a + bin[n][0], 0);
    results.push({ us, bs, cost });
  }
}
results.sort((a, b) => a.cost - b.cost);
let shown = 0; const complete = [];
for (const r of results) { if (unaryCount(r.us, r.bs) === 27) { complete.push(r); if (shown++ < 12) { console.log(String(r.cost).padStart(3), [...r.us, ...r.bs].join(' ')); } } }
console.log('complete sets found:', complete.length, 'of', results.length);
console.log('single cells that are complete with the rails:', B.filter((n) => unaryCount([], [n]) === 27).join(' ') || 'none');
console.log('Webb alone with the rails:', unaryCount([], ['WEBB']) === 27 ? 'complete' : 'not complete');
console.log('Webb alone WITHOUT the rails:');
{
  const set = new Map(); const add = (f) => { const k = enc(f); if (!set.has(k)) { set.set(k, f); return true; } return false; };
  add(V.slice()); let ch = true; while (ch) { ch = false; const cur = [...set.values()]; for (const g of cur) for (const h of cur) { if (add(g.map((v, i) => bin.WEBB[1](v, h[i])))) { ch = true; } } }
  console.log('  unary functions generated:', set.size, 'of 27');
}
