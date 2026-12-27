const P = (n) => 3n ** BigInt(n);
const Mmax = (P(14) - 1n) / 2n, Mmin = (P(13) + 1n) / 2n;
console.log('Mmax', Mmax, 'Mmin', Mmin, 'count mantissas', 2n * (Mmax - Mmin + 1n), '2*3^13', 2n * P(13));
console.log('words 3^18', P(18), '81*3^14', 81n * P(14), 'normal share', Number(2n * P(13)) / Number(P(14)));
console.log('nonzero floats', 81n * 2n * P(13), '+zero');
const num = (M, e) => Number(M) * 3 ** (e - 13);
console.log('FLT_MAX', num(Mmax, 40), 'FLT_MIN', num(Mmin, -40), 'EPS', 3 ** -13);
console.log('u = 1/(3^13+1)', 1 / (3 ** 13 + 1), 'IEEE single 2^-24', 2 ** -24, 'ratio', (1 / (3 ** 13 + 1)) / 2 ** -24);
console.log('bits', 14 * Math.log2(3), 'digits', 14 * Math.log10(3), 'wobble', Number(Mmax) / Number(Mmin));
console.log('0.5 ->', Number(Mmax) * 3 ** (-1 - 13));
console.log('rel spacing at Mmin', 1 / Number(Mmin), 'at Mmax', 1 / Number(Mmax));
console.log('int exact up to', Number(Mmax), '(>2391484 rounded)');
// BASIC real
const M27 = (P(27) - 1n) / 2n, M27min = (P(26) + 1n) / 2n;
console.log('BASIC mant max/3^26', Number(M27) / 3 ** 26, 'min/3^26', Number(M27min) / 3 ** 26);
console.log('BASIC u = 1/2 / M27min', 0.5 / Number(M27min), '3^-26', 3 ** -26, 'digits', 27 * Math.log10(3), 'bits', 27 * Math.log2(3));
console.log('BASIC exp max', 3 ** 9841 === Infinity ? 'inf in double' : 0, '10^', 9841 * Math.log10(3));
// 1/3 exactly? 1/3 = 3^-1 -> M=3^13 , e=-1 -> 3^13*3^(-14)
console.log('1/3 exact: M=3^13, e=-1', num(P(13), -1), 1 / 3);
// error of 0.1
const m = 0.1; let e = 0; let M = m; // find e with M*3^13 normal
let best; for (let ee = -10; ee <= 10; ee++) { const Mr = m / 3 ** (ee - 13); const Mi = Math.round(Mr); if (Mi >= Number(Mmin) && Mi <= Number(Mmax)) { best = [ee, Mi, Mi * 3 ** (ee - 13)]; break; } }
console.log('0.1 ->', best, 'rel err', Math.abs(best[2] - 0.1) / 0.1);
// worst-case rel error of sum a+b with both floats: result rounded once -> <= u
// 3-term example: (1e7 + 1) - 1e7 loses?
const F = (x) => { if (x === 0) return 0; const s = Math.sign(x); let a = Math.abs(x); let ee = Math.ceil(Math.log(a / (Number(Mmax) / 3 ** 13)) / Math.log(3)); /* find e s.t. M in range */ for (let t = ee - 2; t <= ee + 2; t++) { const Mi = Math.round(a / 3 ** (t - 13)); if (Mi >= Number(Mmin) && Mi <= Number(Mmax)) { return s * Mi * 3 ** (t - 13); } } return NaN; };
console.log('F(0.1)', F(0.1), 'F(1/3)', F(1 / 3), 'F(0.5)', F(0.5), 'F(1e7+1)', F(1e7 + 1), 'F(1e7)', F(1e7));
console.log('F(F(0.1)+F(0.2))', F(F(0.1) + F(0.2)), 'vs F(0.3)', F(0.3));
// float spacing at 1e7 : 1e7 in [3^14..]: find
for (const x of [1, 1000, 1e6, 1e7, 1e9]) { let t; for (let tt = -50; tt < 60; tt++) { const Mi = x / 3 ** (tt - 13); if (Mi >= Number(Mmin) && Mi <= Number(Mmax)) { t = tt; break; } } console.log('x', x, 'e', t, 'spacing', 3 ** (t - 13)); }
