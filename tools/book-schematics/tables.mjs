// Markdown tables from the exported files, for the book: how every library gate conducts, and the pins of every chip.
//   node tools/book-schematics/tables.mjs gates [work]   node tools/book-schematics/tables.mjs pins [work]
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseModules } from './verilog.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const [kind, workArg] = process.argv.slice(2);
const work = path.resolve(workArg ?? path.join(root, 'artifacts/book-schematics'));
const S = { '-1': '-', '0': '0', '1': '+' };

if (kind === 'gates') {
  const dir = path.join(work, 'transistors');
  const lines = [];
  for (const file of fs.readdirSync(dir).filter((f) => f.endsWith('.json')).sort()) {
    const d = JSON.parse(fs.readFileSync(path.join(dir, file), 'utf8'));
    if (d.states.length === 0) {
      continue;
    }
    const names = d.nodes.filter((n) => n.kind === 'input').map((n) => n.name);
    const out = d.nodes.find((n) => n.kind === 'output');
    lines.push(`#### ${d.cell}`, '', `| ${names.join(' | ')} | Y | devices that conduct |`, `|${names.map(() => '---|').join('')}---|---|`);
    const binary = ['INV', 'AND2', 'AND3', 'NAND2', 'NOR2', 'OR2', 'OR3', 'XOR2', 'XNOR2'].includes(d.cell);
    for (const s of d.states) {
      if (binary && s.inputs.some((v) => v === 0)) {
        continue;
      }
      if (d.cell === 'MUX2' && s.inputs[0] === 0) {
        continue;
      }
      if (d.cell === 'MUX3' && !(s.inputs[1] === -1 && s.inputs[2] === 0 && s.inputs[3] === 1)) {
        continue;
      }
      const on = s.on.map((i) => d.devices.find((x) => x.id === i).name).join(' ');
      lines.push(`| ${s.inputs.map((v) => S[v]).join(' | ')} | ${S[s.levels[out.id]]} | ${on} |`);
    }
    lines.push('');
  }
  console.log(lines.join('\n'));
} else if (kind === 'pins') {
  const defs = new Map();
  for (const f of fs.readdirSync(path.join(work, 'verilog')).filter((x) => x.endsWith('.v') && x !== 'testbench.v')) {
    for (const [n, m] of parseModules(fs.readFileSync(path.join(work, 'verilog', f), 'utf8'))) {
      defs.set(n, m);
    }
  }
  const chips = [['U1', 'T18'], ['U2', 'SystemController'], ['U3', 'MemoryController'], ['U4, U5, U6', 'RamBank'], ['U20, U21, U22', 'UpperRamBank'], ['U7', 'Rom'], ['U8', 'VideoController'], ['U9, U24', 'InterruptController'], ['U10', 'Timer'], ['U11', 'InputController'], ['U12', 'DiskController'], ['U13', 'HostBridge'], ['U14', 'SystemPort'], ['U15', 'SerialPort'], ['U16', 'NetworkPort'], ['U17', 'Counters'], ['U18', 'GeneralPins'], ['U19', 'BlockMover'], ['U23', 'RealTimeClock'], ['U25', 'MathChip'], ['U26', 'BusWatcher'], ['U27', 'BinaryChip']];
  const lines = [];
  for (const [ref, mod] of chips) {
    const m = defs.get(mod);
    // 2026-12-27: the note holds the machine's own text of the pin ("3 trits, only - and +. The text ..."). The
    // old pattern left a full stop in front of it and no space; now the text is the last column.
    lines.push(`#### ${ref}: module \`${mod}\``, '', '| Pin | Direction | Trits | What it does |', '|---|---|---|---|');
    for (const p of m.ports) {
      const only = /^\d+ trits?[,.]? ?(only - and \+)?\.? ?/.exec(p.note);
      const text = p.note.slice(only ? only[0].length : 0).replace(/\|/g, '\\|');
      lines.push(`| ${p.name} | ${p.dir === 'input' ? 'in' : p.dir === 'output' ? 'out' : 'in/out'} | ${p.bits / 2} | ${text}${only && only[1] ? ' (only - and +)' : ''} |`);
    }
    lines.push('');
  }
  console.log(lines.join('\n'));
}
