// GF(3) polynomial helpers; polynomials as arrays low->high with entries 0..2
const m3 = (a) => ((a % 3) + 3) % 3;
const P = [1, 0, 0, 0, -1, 0, 0, 0, 0, 1].map(m3); // 1 - x^4 + x^9
function mulx(r) { // r length 9: returns x*r mod P
  const top = r[8]; const out = [0, ...r.slice(0, 8)];
  // x^9 = x^4 - 1
  out[4] = m3(out[4] + top); out[0] = m3(out[0] - top); return out;
}
// the machine's register: value as 9 balanced trits c0..c8 (c8 = TopTrit 3^8)
const toTr = (v) => { const t = []; let m = v; for (let i = 0; i < 9; i++) { let r = ((m % 3) + 3) % 3; if (r === 2) r = -1; t.push(r); m = (m - r) / 3; } return t; };
const fromTr = (t) => t.reduce((a, d, i) => a + d * 3 ** i, 0);
const add = (a, b) => { const s = a + b; return s > 1 ? -1 : s < -1 ? 1 : s; };
function nextCheck(check, trit) {
  const c = toTr(check); const last = c[8]; const back = add(last, trit);
  const moved = [0, ...c.slice(0, 8)];
  if (back === 0) return fromTr(moved);
  const fourth = moved[4]; moved[0] = moved[0] - back; moved[4] = add(fourth, back); return fromTr(moved);
}
function checkOf(trytes) {
  let check = 1;
  for (const t of trytes) { const tr = toTr9(t); for (let i = 0; i < 9; i++) check = nextCheck(check, tr[i]); }
  const c = toTr(check); let res = 0; for (let i = 0; i < 9; i++) res -= c[8 - i] * 3 ** i; return res;
}
function toTr9(v) { return toTr(v); }
const frames = [[2, 1, 100, -100, 9841, -9841, 0], [0, 1], [0, 1, 0], [0, 1, 1], [0, 1, 5], [3, 7, 1234, -4321, 77]];
const expect = [5089, -6402, 7034, 7284, 8971, 6890];
frames.forEach((f, i) => console.log(JSON.stringify(f), checkOf(f), expect[i], checkOf(f) === expect[i] ? 'MATCH' : 'DIFF'));
// polynomial model: R_n = x^n + x^9 * M(x) mod P, with M = sum t_j x^(n-1-j)
function polyModel(trits) {
  let R = [1, 0, 0, 0, 0, 0, 0, 0, 0]; // x^0
  for (const t of trits) { R = mulx(R); // R' = x R + t x^9 mod P = xR + t (x^4 - 1)
    const tt = m3(t); R[4] = m3(R[4] + tt); R[0] = m3(R[0] - tt); }
  return R;
}
function regAsPoly(check) { return toTr(check).map(m3); }
let ok = true;
for (let k = 0; k < 2000; k++) { const n = 1 + Math.floor(Math.random() * 60); const tr = Array.from({ length: n }, () => Math.floor(Math.random() * 3) - 1); let check = 1; for (const t of tr) check = nextCheck(check, t); const a = regAsPoly(check), b = polyModel(tr); if (a.join() !== b.join()) ok = false; }
console.log('register == x*R + t*(x^4-1) model:', ok);
// order of x mod P
let r = [0, 1, 0, 0, 0, 0, 0, 0, 0], k = 1; const one = [1, 0, 0, 0, 0, 0, 0, 0, 0]; while (r.join() !== one.join() && k < 100000) { r = mulx(r); k++; }
console.log('order of x mod P:', k, ' 3^9-1 =', 3 ** 9 - 1);
// irreducibility: check no roots / factor degrees via gcd(x^(3^d) - x, P) for d=1..4
function polyMulMod(a, b) { let res = Array(9).fill(0); let cur = a.slice(); for (let i = 0; i < 9; i++) { if (b[i]) { res = res.map((v, j) => m3(v + b[i] * cur[j])); } cur = mulx(cur); } return res; }
function powMod(a, e) { let res = [1, 0, 0, 0, 0, 0, 0, 0, 0]; let base = a.slice(); while (e > 0) { if (e & 1) res = polyMulMod(res, base); base = polyMulMod(base, base); e = Math.floor(e / 2); } return res; }
// x^(3^d) mod P for d = 1..9
let xp = [0, 1, 0, 0, 0, 0, 0, 0, 0]; const frob = []; for (let d = 1; d <= 9; d++) { xp = powMod(xp, 3); frob.push(xp.slice()); }
console.log('x^(3^9) == x mod P:', frob[8].join() === [0, 1, 0, 0, 0, 0, 0, 0, 0].join());
// P irreducible iff x^(3^9)=x and gcd(x^(3^3)-x, P)=1 (9=3*3: only d=3 maximal proper divisor)
const sub = (a, b) => a.map((v, i) => m3(v - b[i]));
const x1 = [0, 1, 0, 0, 0, 0, 0, 0, 0];
const g3 = sub(frob[2], x1); console.log('x^27 - x mod P =', g3.join(''), '(nonzero means P has no factor of degree dividing 3 only if gcd=1; check gcd below)');
// gcd of polynomials
function deg(a) { for (let i = a.length - 1; i >= 0; i--) { if (a[i]) return i; } return -1; }
function gcd(a, b) { a = a.slice(); b = b.slice(); while (deg(b) >= 0) { // a mod b
    while (deg(a) >= deg(b) && deg(a) >= 0) { const d = deg(a) - deg(b); const inv = b[deg(b)] === 1 ? 1 : 2; const f = m3(a[deg(a)] * inv); for (let i = 0; i <= deg(b); i++) { a[i + d] = m3(a[i + d] - f * b[i]); } }
    [a, b] = [b, a]; } return a; }
const gc = gcd(P.slice(), g3.concat([0])); console.log('gcd(P, x^27 - x) degree', deg(gc), '(0 means coprime)');
const gc1 = gcd(P.slice(), sub(frob[0], x1).concat([0])); console.log('gcd(P, x^3 - x) degree', deg(gc1));
// minimum distance tests: any error polynomial of weight 2 or 3 divisible by P within length N?
const N = 3276 + 9; const pw = []; { let q = [1, 0, 0, 0, 0, 0, 0, 0, 0]; for (let i = 0; i < N; i++) { pw.push(q.join('')); q = mulx(q); } }
const key = (v) => v.join(''); const tbl = new Map(); pw.forEach((s, i) => { if (!tbl.has(s)) tbl.set(s, i); });
// weight 2: x^a +- 1 divisible  <=> x^a == -+1 => order <= a or x^a = -1 ... search
let w2 = null; for (let a = 1; a < N && !w2; a++) { if (pw[a] === '100000000' || pw[a] === '200000000') w2 = a; }
console.log('weight-2 multiple of P with degree <', N, ':', w2);
const resv = (s) => s.split('').map(Number);
const neg = (s) => resv(s).map((v) => m3(-v)).join('');
const addv = (s, t) => resv(s).map((v, i) => m3(v + resv(t)[i])).join('');
let w3 = null; outer: for (let a = 2; a < N; a++) { for (let b = 1; b < a; b++) { for (const sa of [1, 2]) { for (const sb of [1, 2]) { // sa x^a + sb x^b + 1 = 0 mod P <=> sa*x^a = -(sb x^b + 1)
  const lhs = resv(pw[a]).map((v) => m3(v * sa)).join(''); const rhs = neg(addv(resv(pw[b]).map((v) => m3(v * sb)).join(''), '100000000'));
  if (lhs === rhs) { w3 = [a, b, sa, sb]; break outer; } } } } }
console.log('weight-3 multiple (x^a, x^b, 1) of P with a <', N, ':', w3);
