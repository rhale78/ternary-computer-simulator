const V = [-1, 0, 1];
const SIZE = 19683;
const dec = new Int8Array(SIZE * 9);
for (let f = 0; f < SIZE; f++) { let m = f; for (let i = 0; i < 9; i++) { dec[f * 9 + i] = (m % 3) - 1; m = Math.floor(m / 3); } }
const pw = [1, 3, 9, 27, 81, 243, 729, 2187, 6561];
const enc = (arr) => { let s = 0; for (let i = 0; i < 9; i++) { s += (arr[i] + 1) * pw[i]; } return s; };
// functions of (a,b) with index i = (a+1)*3 + (b+1) ; encode digit i
const X = new Int8Array(9), Y = new Int8Array(9);
for (let a = -1; a <= 1; a++) for (let b = -1; b <= 1; b++) { X[(a + 1) * 3 + b + 1] = a; Y[(a + 1) * 3 + b + 1] = b; }
const sum = (a, b) => { const t = a + b; return t > 1 ? t - 3 : t < -1 ? t + 3 : t; };
const un = { NOT: (a) => -a, NTI: (a) => (a === -1 ? 1 : -1), PTI: (a) => (a === 1 ? -1 : 1), C1: () => 1, C0: () => 0, ROT: (a) => (a === 1 ? -1 : a + 1), ISZ: (a) => (a === 0 ? 1 : -1), ISP: (a) => (a === 1 ? 1 : -1) };
const bin = { MIN: Math.min, MAX: Math.max, IMPK: (a, b) => Math.max(-a, b), IMPL: (a, b) => Math.min(1, 1 - a + b), SUM: sum, CONS: (a, b) => (a === b ? a : 0), ANY: (a, b) => Math.sign(a + b), MUL: (a, b) => a * b };
function closure(unNames, binNames) {
  const seen = new Uint8Array(SIZE); const list = [];
  const add = (code) => { if (!seen[code]) { seen[code] = 1; list.push(code); return true; } return false; };
  add(enc(X)); add(enc(Y));
  let done = 0; const tmp = new Int8Array(9);
  while (done < list.length && list.length < SIZE) {
    const end = list.length;
    for (let k = done; k < end; k++) {
      const g = list[k];
      for (const n of unNames) { for (let i = 0; i < 9; i++) { tmp[i] = un[n](dec[g * 9 + i]); } add(enc(tmp)); }
      for (const n of binNames) {
        for (let j = 0; j < end; j++) { const h = list[j];
          for (let i = 0; i < 9; i++) { tmp[i] = bin[n](dec[g * 9 + i], dec[h * 9 + i]); } add(enc(tmp));
          for (let i = 0; i < 9; i++) { tmp[i] = bin[n](dec[h * 9 + i], dec[g * 9 + i]); } add(enc(tmp));
        }
      }
    }
    done = end;
  }
  return list.length;
}
const sets = JSON.parse(process.argv[2]);
for (const [name, [u, b]] of sets) { const t = Date.now(); console.log(name.padEnd(46), closure(u, b), (Date.now() - t) + 'ms'); }
