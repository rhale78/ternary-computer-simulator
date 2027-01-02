// Writes the schematics of the book from the design itself.
//
//   node tools/book-schematics/main.mjs [--tern path/to/tern.dll] [--out folder] [--work folder] [--reuse]
//
// It asks `tern` for the netlist (`tern export verilog TERN1`, the whole board) and for the transistor drawings
// (`tern export transistors`), and draws from those files. Nothing is typed in from memory, except the layout of the
// board picture and the data of the waveforms, which say so in their captions.
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseModules } from './verilog.mjs';
import { moduleDiagram } from './modules.mjs';
import { boardPictures } from './board.mjs';
import { transistorPictures } from './transistors.mjs';
import { wavePictures } from './waves.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const args = process.argv.slice(2);
const option = (name, fallback) => {
  const i = args.indexOf(name);
  return i >= 0 ? args[i + 1] : fallback;
};
const tern = path.resolve(option('--tern', path.join(root, 'artifacts/cli/bin/TernarySim.Cli/debug/tern.dll')));
const out = path.resolve(option('--out', path.join(root, 'docs/book/4-machine/schematics')));
const work = path.resolve(option('--work', path.join(root, 'artifacts/book-schematics')));
const reuse = args.includes('--reuse');

if (!reuse || !fs.existsSync(path.join(work, 'verilog', 'TERN1.v'))) {
  fs.mkdirSync(work, { recursive: true });
  execFileSync('dotnet', [tern, 'export', 'verilog', 'TERN1', '-o', path.join(work, 'verilog')], { stdio: 'inherit' });
  execFileSync('dotnet', [tern, 'export', 'transistors', '-o', path.join(work, 'transistors')], { stdio: 'inherit' });
}

const defs = new Map();
for (const file of fs.readdirSync(path.join(work, 'verilog')).filter((f) => f.endsWith('.v') && f !== 'testbench.v')) {
  for (const [name, module] of parseModules(fs.readFileSync(path.join(work, 'verilog', file), 'utf8'))) {
    defs.set(name, module);
  }
}

fs.mkdirSync(path.join(out, 'transistors'), { recursive: true });
const made = [];
const save = (file, svg, what) => {
  fs.writeFileSync(path.join(out, file), svg);
  made.push({ file, what });
};

/** Modules drawn from their netlist: [module, file, title, kind]. */
const MODULES = [
  ['FullAdder', 'gate-full-adder', 'Full adder (gate level)', 'gate'],
  ['RippleAdder3', 'gate-ripple-adder-3', 'Ripple adder of three trits (gate level)', 'gate'],
  ['WordRegister', 'gate-word-register', 'Word register: 18 trits (gate level)', 'gate'],
  ['PortDecoder', 'gate-port-decoder', 'Port decoder of U2 (gate level)', 'gate'],
  ['BusUnit', 'gate-bus-unit', 'Bus unit of U1 (gate level)', 'gate'],
  ['LogicUnit', 'gate-logic-unit', 'Logic unit of the ALU (gate level)', 'gate'],
  ['InterruptLine', 'gate-interrupt-line', 'One interrupt line of U9 or U24 (gate level)', 'gate'],
  ['HazardUnit', 'gate-hazard-unit', 'Hazard unit of the T18 (gate level)', 'gate'],
  ['ConditionCheck', 'gate-condition-check', 'Condition check of jumps (gate level)', 'gate'],
  ['Alu', 'block-alu', 'ALU (block level)', 'block'],
  ['Core', 'block-core', 'T18 core: the five stages (block level)', 'block'],
  ['T18', 'chip-u1-t18', 'U1 T18 processor (block level)', 'block'],
  ['SystemController', 'chip-u2-system-controller', 'U2 system controller (block level)', 'block'],
  ['MemoryController', 'chip-u3-memory-controller', 'U3 memory controller (block level)', 'block'],
  ['RamBank', 'chip-u4-u6-ram-bank', 'U4, U5, U6 RAM bank (macro)', 'block'],
  ['UpperRamBank', 'chip-u20-u22-upper-ram-bank', 'U20, U21, U22 upper RAM bank (macro)', 'block'],
  ['Rom', 'chip-u7-rom', 'U7 ROM (macro)', 'block'],
  ['VideoController', 'chip-u8-video', 'U8 video controller (macro)', 'block'],
  ['InterruptController', 'chip-u9-interrupt-controller', 'U9 and U24, interrupt controller (block level)', 'block'],
  ['Timer', 'chip-u10-timer', 'U10 timer (block level)', 'block'],
  ['InputController', 'chip-u11-keyboard-mouse', 'U11 keyboard and mouse (macro)', 'block'],
  ['DiskController', 'chip-u12-disk', 'U12 disk (macro)', 'block'],
  ['HostBridge', 'chip-u13-host-bridge', 'U13 host bridge (block level)', 'block'],
  ['SystemPort', 'chip-u14-system-port', 'U14 sound, system (macro)', 'block'],
  ['SerialPort', 'chip-u15-serial', 'U15 serial port (block level)', 'block'],
  ['NetworkPort', 'chip-u16-network', 'U16 network controller (block level)', 'block'],
  ['Counters', 'chip-u17-counters', 'U17 counters (block level)', 'block'],
  ['GeneralPins', 'chip-u18-pins', 'U18 general-purpose pins (block level)', 'block'],
  ['BlockMover', 'chip-u19-block-mover', 'U19 block mover (block level)', 'block'],
  ['RealTimeClock', 'chip-u23-clock', 'U23 clock and calendar (block level)', 'block'],
  ['MathChip', 'chip-u25-math', 'U25 math chip (block level)', 'block'],
  ['BusWatcher', 'chip-u26-watch', 'U26 bus watcher (block level)', 'block'],
  ['BinaryChip', 'chip-u27-binary', 'U27 binary coprocessor (block level)', 'block'],
];
for (const [name, file, title, kind] of MODULES) {
  const module = defs.get(name);
  if (!module) {
    console.error('no such module: ' + name);
    process.exitCode = 1;
    continue;
  }
  const { svg, instances } = moduleDiagram(module, defs, { title });
  save(file + '.svg', svg, `${title}; ${instances} parts; ${kind === 'gate' ? 'netlist of module ' + name : 'netlist of module ' + name + ', one level'}`);
}

for (const [file, svg, what] of boardPictures(defs)) {
  save(file, svg, what);
}
for (const [file, svg, what] of transistorPictures(path.join(work, 'transistors'))) {
  save(file.startsWith('transistors/') ? file : 'transistors/' + file, svg, what);
}
for (const [file, svg, what] of wavePictures()) {
  save(file, svg, what);
}

fs.writeFileSync(path.join(out, 'MANIFEST.txt'), made.map((m) => `${m.file}\t${m.what}`).join('\n') + '\n');
console.log(`${made.length} pictures in ${out}`);
