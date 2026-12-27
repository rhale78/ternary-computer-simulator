const V = [-1, 0, 1];
const enc = (f) => f.map((v) => v + 1).join('');
const sum = (a, b) => { const t = a + b; return t > 1 ? t - 3 : t < -1 ? t + 3 : t; };
const un = { CM: () => -1, NOT: (a) => -a, NTI: (a) => (a === -1 ? 1 : -1), PTI: (a) => (a === 1 ? -1 : 1), C1: () => 1, C0: () => 0, ROT: (a) => (a === 1 ? -1 : a + 1), ISZ: (a) => (a === 0 ? 1 : -1) };
const bin = { MIN: Math.min, MAX: Math.max, IMPK: (a, b) => Math.max(-a, b), IMPL: (a, b) => Math.min(1, 1 - a + b), SUM: sum, CONS: (a, b) => (a === b ? a : 0), ANY: (a, b) => Math.sign(a + b), MUL: (a, b) => a * b };
function unaryClosure(u, b) {
  const set = new Map([[enc(V), V.slice()]]);
  let ch = true;
  while (ch) { ch = false; const cur = [...set.values()];
    for (const n of u) for (const g of cur) { const h = g.map(un[n]); if (!set.has(enc(h))) { set.set(enc(h), h); ch = true; } }
    for (const n of b) for (const g of cur) for (const k of cur) { const h = g.map((v, i) => bin[n](v, k[i])); if (!set.has(enc(h))) { set.set(enc(h), h); ch = true; } } }
  return set.size;
}
const sets = [
  ['Kleene {NOT, MIN, MAX}', ['NOT'], ['MIN', 'MAX']],
  ['Kleene + constant +1', ['NOT', 'C1'], ['MIN', 'MAX']],
  ['Kleene + constant 0', ['NOT', 'C0'], ['MIN', 'MAX']],
  ['Kleene + ISZ', ['NOT', 'ISZ'], ['MIN', 'MAX']],
  ['Kleene + cyclic ROT', ['NOT', 'ROT'], ['MIN', 'MAX']],
  ['Lukasiewicz {NOT, IMPL}', ['NOT'], ['IMPL']],
  ['Lukasiewicz + constant 0', ['NOT', 'C0'], ['IMPL']],
  ['{STI, NTI, PTI, MIN, MAX} (library)', ['NOT', 'NTI', 'PTI'], ['MIN', 'MAX']],
  ['{NTI, PTI, MIN, MAX} (no STI)', ['NTI', 'PTI'], ['MIN', 'MAX']],
  ['{NTI, PTI, MIN, MAX, SUM}', ['NTI', 'PTI'], ['MIN', 'MAX', 'SUM']],
  ['{NTI, PTI, CONS}', ['NTI', 'PTI'], ['CONS']],
  ['{NTI, PTI, ANY}', ['NTI', 'PTI'], ['ANY']],
  ['{NTI, PTI, SUM}', ['NTI', 'PTI'], ['SUM']],
  ['{SUM, MUL} (field GF(3))', [], ['SUM', 'MUL']],
  ['{SUM, MUL, constant +1}', ['C1'], ['SUM', 'MUL']],
  ['{NOT, CONS, ANY}', ['NOT'], ['CONS', 'ANY']],
  ['{NOT, MIN, MAX, SUM}', ['NOT'], ['MIN', 'MAX', 'SUM']],
  ['{NTI, MIN, MAX}', ['NTI'], ['MIN', 'MAX']],
  ['{NOT, NTI, MIN}', ['NOT', 'NTI'], ['MIN']],
  ['Kleene + all three constants', ['NOT', 'C1', 'C0', 'CM'], ['MIN', 'MAX']],
  ['library + all constants', ['NOT', 'NTI', 'PTI', 'C1', 'C0', 'CM'], ['MIN', 'MAX']],
  ['{NTI, PTI, MIN, MAX} + constants', ['NTI', 'PTI', 'C1', 'C0', 'CM'], ['MIN', 'MAX']],
  ['Lukasiewicz + all constants', ['NOT', 'C1', 'C0', 'CM'], ['IMPL']],
  ['{SUM, MUL} + all constants', ['C1', 'C0', 'CM'], ['SUM', 'MUL']],
];
for (const [name, u, b] of sets) { const c = unaryClosure(u, b); console.log(name.padEnd(40), 'unary functions generated:', c, '/ 27', c === 27 ? '=> complete (Slupecki)' : ''); }
