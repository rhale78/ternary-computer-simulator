export function toBT(n, width = 0) {
  if (n === 0) { return '0'.padStart(width, '0'); }
  let s = ''; let m = n;
  while (m !== 0) { let r = ((m % 3) + 3) % 3; if (r === 2) { r = -1; } s = (r === -1 ? 'T' : String(r)) + s; m = (m - r) / 3; }
  return s.padStart(width, '0');
}
export function fromBT(s) { let v = 0; for (const c of s) { v = v * 3 + (c === 'T' ? -1 : Number(c)); } return v; }
if (process.argv[2] === 'table') {
  for (let n = -13; n <= 13; n++) { console.log(n, toBT(n, 3)); }
  for (const n of [0,1,2,3,4,5,6,7,8,9,10,20,27,40,100,121]) { console.log(n, toBT(n)); }
}
