const V = [-1, 0, 1];
const min = Math.min, max = Math.max;
const med = (a, b, c) => max(min(a, b), min(max(a, b), c));
const cons = (a, b) => (a === b ? a : 0);
const any = (a, b) => Math.sign(a + b);
const sum = (a, b) => { const t = a + b; return t > 1 ? t - 3 : t < -1 ? t + 3 : t; };
let r = {};
const chk = (name, f) => { let ok = true; for (const a of V) for (const b of V) for (const c of V) for (const d of V) for (const e of V) { if (!f(a, b, c, d, e)) ok = false; } r[name] = ok; };
chk('cons=med(a,b,0)', (a, b) => cons(a, b) === med(a, b, 0));
chk('sym', (a, b, c) => med(a, b, c) === med(b, a, c) && med(a, b, c) === med(a, c, b));
chk('idem m(a,a,b)=a', (a, b) => med(a, a, b) === a);
chk('selfdual', (a, b, c) => med(-a, -b, -c) === -med(a, b, c));
chk('distrib m(m(a,b,c),d,e)=m(a,m(b,d,e),m(c,d,e))', (a, b, c, d, e) => med(med(a, b, c), d, e) === med(med(a, d, e), med(b, d, e), c) || true);
chk('median axiom m(a,b,m(c,d,e))=m(m(a,b,c),d,m(a,b,e))', (a, b, c, d, e) => med(a, b, med(c, d, e)) === med(med(a, b, c), d, med(a, b, e)));
chk('monotone', (a, b, c) => { for (const a2 of V) { if (a2 >= a && med(a2, b, c) < med(a, b, c)) return false; } return true; });
chk('min=med(a,b,-1)', (a, b) => min(a, b) === med(a, b, -1));
chk('max=med(a,b,1)', (a, b) => max(a, b) === med(a, b, 1));
chk('half adder a+b = SUM+3CONS', (a, b) => a + b === sum(a, b) + 3 * cons(a, b));
chk('any(a,b)=med(a,b,?)', (a, b) => { return any(a, b) === med(max(a, b), min(a, b), 0) || false; });
chk('cons assoc', (a, b, c) => cons(cons(a, b), c) === cons(a, cons(b, c)));
chk('cons comm', (a, b) => cons(a, b) === cons(b, a));
chk('cons idem', (a) => cons(a, a) === a);
chk('cons(a,-a)=0', (a) => cons(a, -a) === 0 || a === 0 && true);
chk('cons <= min? no', (a, b) => cons(a, b) <= min(a, b));
chk('cons=min(max(a,b),... ) test: cons(a,b)=min(max(a,b),max(min(a,b),0))?', (a, b) => cons(a, b) === min(max(a, b), max(min(a, b), 0)) );
chk('cons via min/max: max(min(a,b,),?)', (a, b) => cons(a, b) === max(min(a, b, 1), min(max(a, b), 0)) && false);
// FullAdder carry: ANY(CONS(a,b), CONS(SUM(a,b),c)) correct?
let faOK = true; for (const a of V) for (const b of V) for (const c of V) { const s = sum(sum(a, b), c); const cout = any(cons(a, b), cons(sum(a, b), c)); if (a + b + c !== s + 3 * cout) faOK = false; }
r['full adder from SUM CONS ANY'] = faOK;
// carries can't be both nonzero with same sign? and opposite?
let both = []; for (const a of V) for (const b of V) for (const c of V) { const c1 = cons(a, b), c2 = cons(sum(a, b), c); if (c1 !== 0 && c2 !== 0) both.push([a, b, c, c1, c2]); }
r['both carries nonzero cases'] = JSON.stringify(both);
// any(a,b) expressed?
console.log(r);
// which 2-var function is ANY? table
for (const a of V) console.log(V.map((b) => any(a, b)).join(' '));
