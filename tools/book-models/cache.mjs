// model of CacheModel: 729 places, place = (addr+364) mod 729 (balanced residue), fill 3 trytes from the missed address
const mod = (a, m) => ((a % m) + m) % m;
function sim(addrs, len) {
  const held = new Array(729).fill(null); let miss = 0;
  const has = (a) => held[mod(a + 364, 729)] === a;
  for (const a of addrs) {
    let ok = true; for (let i = 0; i < len; i++) { if (!has(a + i)) ok = false; }
    if (!ok) { miss++; for (let i = 0; i < 3; i++) { held[mod(a + i + 364, 729)] = a + i; } }
  }
  return miss;
}
const seq = (n, s, a0 = 2000) => Array.from({ length: n }, (_, i) => a0 + i * s);
console.log('tryte loads, stride s, 300 loads: misses');
for (const s of [1, 2, 3, 4]) { console.log(' s', s, sim(seq(300, s), 1), (sim(seq(300, s), 1) / 300).toFixed(3)); }
console.log('word loads (2 trytes), stride s, 100 loads');
for (const s of [1, 2, 3]) { console.log(' s', s, sim(seq(100, s), 2)); }
console.log('tryte N=200 s=1', sim(seq(200, 1), 1), ' N=300', sim(seq(300, 1), 1));
const alt = (a, b, n) => Array.from({ length: 2 * n }, (_, i) => (i % 2 ? b : a));
console.log('two words 729 apart, 100 rounds', sim(alt(2000, 2729, 100), 2), ' 6 apart', sim(alt(2000, 2006, 100), 2));
console.log('two words 3 apart', sim(alt(2000, 2003, 100), 2), '364 apart', sim(alt(2000, 2364, 100), 2));
// array 729 trytes vs 730 trytes read repeatedly by tryte (cyclic), 3 passes
const pass = (n, p) => Array.from({ length: n * p }, (_, i) => 2000 + (i % n));
for (const n of [243, 600, 729, 730, 800]) { const m = sim(pass(n, 4), 1); console.log('array', n, 'trytes, 4 passes: misses', m, 'of', n * 4); }
