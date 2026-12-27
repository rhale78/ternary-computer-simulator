const m3 = (a) => ((a % 3) + 3) % 3;
const bal = (a) => (m3(a) === 2 ? -1 : m3(a));
function pmul(a, b) { const r = Array(a.length + b.length - 1).fill(0); a.forEach((x, i) => b.forEach((y, j) => { r[i + j] = m3(r[i + j] + x * y); })); return r; }
function pmod(a, g) { a = a.slice(); const dg = g.length - 1; for (let i = a.length - 1; i >= dg; i--) { const f = a[i]; if (f) { for (let j = 0; j <= dg; j++) { a[i - dg + j] = m3(a[i - dg + j] - f * g[j]); } } } return a.slice(0, dg); }
const xn1 = (n) => { const r = Array(n + 1).fill(0); r[0] = m3(-1); r[n] = 1; return r; };
// candidates for Golay generator: degree 5 factors of x^11 - 1 over GF(3)
const cands = [];
for (let v = 0; v < 243; v++) { const g = [0, 0, 0, 0, 0, 1]; let t = v; for (let i = 0; i < 5; i++) { g[i] = t % 3; t = Math.floor(t / 3); } if (pmod(xn1(11), g).every((c) => c === 0)) cands.push(g); }
console.log('degree-5 monic factors of x^11-1:', cands.map((g) => g.map(bal).reverse().join(' ')));
const g = cands[0]; // x^5 + ...
console.log('using g (high->low, balanced):', g.map(bal).reverse().join(' '));
// all 3^6 codewords by messages of degree <6
const cw = []; for (let v = 0; v < 729; v++) { const m = []; let t = v; for (let i = 0; i < 6; i++) { m.push(t % 3); t = Math.floor(t / 3); } const c = pmul(m, g); const word = Array(11).fill(0); c.forEach((x, i) => { word[i] = x; }); cw.push(word); }
const wt = (w) => w.filter((x) => x !== 0).length;
const weights = {}; cw.forEach((w) => { const k = wt(w); weights[k] = (weights[k] || 0) + 1; });
console.log('weight distribution [11,6]:', JSON.stringify(weights), 'min nonzero', Math.min(...Object.keys(weights).map(Number).filter((k) => k > 0)));
// perfect: syndromes of all errors of weight <=2 distinct
const synd = (e) => pmod(e, g).join('');
const seen = new Map(); let clash = 0; let count = 0;
const errs = []; errs.push(Array(11).fill(0));
for (let i = 0; i < 11; i++) for (const a of [1, 2]) { const e = Array(11).fill(0); e[i] = a; errs.push(e); }
for (let i = 0; i < 11; i++) for (let j = i + 1; j < 11; j++) for (const a of [1, 2]) for (const b of [1, 2]) { const e = Array(11).fill(0); e[i] = a; e[j] = b; errs.push(e); }
for (const e of errs) { const s = synd(e); count++; if (seen.has(s)) clash++; else seen.set(s, e); }
console.log('errors of weight<=2:', count, 'distinct syndromes', seen.size, 'clashes', clash, '3^5 =', 243, '(perfect if equal)');
console.log('sphere size 1 + 2*11 + 4*C(11,2) =', 1 + 22 + 4 * 55);
// decode example: take codeword for message 1 + x, add 2 errors
const msg = [1, 1, 0, 0, 0, 0]; const c0 = pmul(msg, g); const word = Array(11).fill(0); c0.forEach((x, i) => { word[i] = x; });
const rec = word.slice(); rec[3] = m3(rec[3] + 1); rec[9] = m3(rec[9] - 1);
const s = synd(rec); const found = seen.get(s);
const fixed = rec.map((v, i) => m3(v - found[i]));
console.log('sent', word.map(bal).join(' '), '\nrecv', rec.map(bal).join(' '), '\nerror found', found.map(bal).join(' '), '\nfixed', fixed.map(bal).join(' '), 'ok', fixed.join() === word.join());
// extended code
const ext = cw.map((w) => [...w, m3(-w.reduce((a, b) => a + b, 0))]); const w2 = {}; ext.forEach((w) => { const k = wt(w); w2[k] = (w2[k] || 0) + 1; });
console.log('extended [12,6] weights:', JSON.stringify(w2));
// self-orthogonal check of extended code: all pairs of generator rows have dot 0 mod 3
const rowsExt = []; for (let i = 0; i < 6; i++) { const m = Array(6).fill(0); m[i] = 1; const c = pmul(m, g); const w = Array(11).fill(0); c.forEach((x, j) => { w[j] = x; }); rowsExt.push([...w, m3(-w.reduce((a, b) => a + b, 0))]); }
let so = true; for (const a of rowsExt) for (const b of rowsExt) { if (m3(a.reduce((s2, x, i) => s2 + x * b[i], 0)) !== 0) so = false; }
console.log('extended code self-orthogonal (hence self-dual since k=n/2):', so);
// Hamming [13,10,3]: parity check matrix columns = one nonzero vector of GF(3)^3 per projective point
const cols = []; for (let a = 0; a < 3; a++) for (let b = 0; b < 3; b++) for (let c = 0; c < 3; c++) { const v = [a, b, c]; const first = v.find((x) => x); if (first === 1) cols.push(v); }
console.log('Hamming columns', cols.length, 'sphere: 3^10 * (1 + 2*13) =', 3 ** 10 * 27, '= 3^13', 3 ** 13);
// tetracode [4,2,3]
const tet = []; for (let a = 0; a < 3; a++) for (let b = 0; b < 3; b++) { tet.push([a, b, m3(a + b), m3(a + 2 * b)]); }
console.log('tetracode words:', tet.map((w) => w.map(bal).join('')).join(' '), 'min weight', Math.min(...tet.map(wt).filter((x) => x > 0)));
