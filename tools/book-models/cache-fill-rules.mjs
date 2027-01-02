// Miss counts for other fill rules than the machine's (three trytes from the missed address). A model only: the circuit
// reads three banks at once, so a longer fill would cost more bus cycles, which this program does not count.
const mod = (a, m) => ((a % m) + m) % m;
function sim(addrs, len, firstOf) {
  const held = new Array(729).fill(null); let miss = 0; const places = 729;
  const has = (a) => held[mod(a + 364, places)] === a;
  for (const a of addrs) {
    let ok = true; for (let i = 0; i < len; i++) { if (!has(a + i)) { ok = false; } }
    if (!ok) { miss++; let first = a; while (has(first)) { first++; } const [from, n] = firstOf(a, first); for (let i = 0; i < n; i++) { held[mod(from + i + 364, places)] = from + i; } }
  }
  return miss;
}
const rules = {
  'three from the address (the machine)': (a) => [a, 3],
  'three from the first missing one': (a, first) => [first, 3],
  'two from the address': (a) => [a, 2],
  'four from the address': (a) => [a, 4],
  'aligned pair (even address)': (a) => [a - mod(a, 2), 2],
  'aligned triple (multiple of 3)': (a) => [a - mod(a, 3), 3],
  'aligned quadruple (multiple of 4)': (a) => [a - mod(a, 4), 4],
};
const seq = (n, s, a0 = 2000) => Array.from({ length: n }, (_, i) => a0 + i * s);
const tests = [['tryte, stride 1', seq(300, 1), 1], ['word, stride 2', seq(300, 2), 2], ['word, stride 1', seq(300, 1), 2], ['fetch of 3, stride 1', seq(300, 1), 3], ['fetch of 3, stride 2', seq(300, 2), 3]];
console.log('misses of 300 accesses'.padEnd(40), tests.map((t) => t[0].padStart(22)).join(''));
for (const [name, rule] of Object.entries(rules)) {
  console.log(name.padEnd(40), tests.map(([, addrs, len]) => String(sim(addrs, len, rule)).padStart(22)).join(''));
}
