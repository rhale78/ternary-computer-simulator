// Records real cycles of small programs for the tests: node web/src/datapath/fixture/record.mjs <server url> <out.json>
// Every program is placed in RAM of a private server and stepped cycle by cycle.
// Run it twice on the same server: the tests expect the caches as the first run leaves them.
// 2027-01-01: all films but `lent` are still those of 2026-12-25, with the two renamed wires. Since then a machine that stands still has the next
// instruction in Execute already, so new recordings begin two cycles later, and some tests look at just these two.
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { decodeFrame, asBytes, asJson } from '../../net/frames.ts';
import { findPlaces, MODULES, readLevels } from '../model/signals.ts';

const PROGRAMS = {
  arithmetic: { cycles: 15, source: 'MOV A, 1000\nMOV B, 3\nADD A, B\nADD A, 1\nCMP A, B\nSUB B, 5\nNOP\nNOP\nHLT' },
  memory: { cycles: 25, source: `MOV A, 60000\nMOV B, 42\nST [A], B\nLD C, [A]\nADD C, C\nLD D, [A]\nNOP\nMOV X, 60${100 + (Math.floor(Date.now() / 3000) % 800)}\nLD E, [X]\nLD E, [X]\nLD E, [X]+\nNOP\nHLT` },
  jumps: { cycles: 35, source: 'MOV A, 3\nagain: NOP\nDJNZ A, again\nCMP A, 0\nJEQ yes\nMOV B, 9\nyes: JLT no\nMOV B, 7\nJMP on\nno: MOV B, 8\non: NOP\nNOP\nHLT' },
  calls: { cycles: 27, source: 'MOV SP, 61000\nCALL f\nNOP\nNOP\nHLT\nf: MOV A, 1\nPUSH A\nPOP B\nRET' },
  multiply: { cycles: 61, source: 'MOV A, 7\nMOV B, 6\nMUL A, B\nADD A, 1\nDIV A, B\nADD A, 1\nHLT' },
  special: { cycles: 25, source: 'MFS A, CFG\nSETEQ B\nSHL A, 2\nAND A, 5\nINT 7\nNOP\nHLT' },
  noforward: { cycles: 25, cfg: 118, source: 'MOV A, 5\nADD A, 1\nADD A, 1\nMOV B, A\nHLT' },
  interrupt: { cycles: 25, key: 4, source: 'EI\nMOV A, 1\nagain: ADD A, 1\nADD A, 2\nJMP again\nRETI' },
  waiting: { cycles: 16, source: 'MOV SP, 61000\nMOV A, 7\nPUSH A\nMUL A, 6\nHLT' },
  corners: { cycles: 44, source: 'MOV X, 60901\nMOV D, 1000000\nSTT [X], D\nLD X, [X]+\nMOV A, -5\nCMP A, 9\nBR3 one, two\nNOP\none: ADC A, 4\nMFS B, CFG\nMTS CFG, B\ntwo: NOP\nHLT' },
  late: { cycles: 34, key: 7, source: 'MOV A, 3\nEI\nagain: MUL A, 5\nADD A, 1\nJMP again\nRETI' },
  // The block mover has the bus while a loop from the cache goes on, until a store needs the bus too.
  lent: { cycles: 96, source: 'MOV A, 62000\nOUT -8, A\nMOV A, 63000\nOUT -7, A\nMOV A, 9\nOUT -6, A\nMOV X, 60950\nMOV A, 1\nOUT -9, A\nADD B, 1\nADD B, 2\nADD B, 3\nMOV A, 9\nOUT -6, A\nMOV A, 1\nOUT -9, A\nST [X], B\nADD B, 1\nHLT' },
  unpiped: { cycles: 25, cfg: 0, source: 'MOV A, 5\nADD A, 1\nMOV B, A\nHLT' },
  // An ordinary program (mode +) with the page guard on: a page the guard does not know, one that is only for reading, and HLT.
  // The guard keeps its entries from one recording to the next, so the first two must not share a page.
  unknown: { cycles: 24, cfg: 364, mode: 1, traps: true, source: 'MOV A, 62000\nMOV B, 42\nLD C, [A]\nADD B, 1\nNOP\nRETI' },
  readonly: { cycles: 28, cfg: 364, traps: true, source: 'MOV A, 59778\nMTS CAUSE, A\nMOV B, 27\nMTS FLAGS, B\nMOV A, 60000\nST [A], B\nNOP\nRETI' },
  forbidden: { cycles: 20, cfg: 364, mode: 1, traps: true, source: 'MOV A, 1\nHLT\nNOP\nNOP\nRETI' },
};

const [url, out] = process.argv.slice(2);
const get = async (path, body) => {
  const response = await fetch(`${url}/api${path}`, body && { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  if (!response.ok) {
    throw new Error(`${path}: ${response.status} ${await response.text()}`);
  }
  return response.json();
};
const design = await get('/design');
const loaded = new Map();
const cell = async (name) => {
  if (!loaded.has(name)) {
    loaded.set(name, (await get(`/cells?names=${encodeURIComponent(name)}`))[0]);
  }
  return loaded.get(name);
};
const places = await findPlaces(design.top, design.cpu, cell);
const socket = new WebSocket(`${url.replace('http', 'ws')}/ws`);
socket.binaryType = 'arraybuffer';
await new Promise((resolve) => (socket.onopen = resolve));
const send = (message) => socket.send(JSON.stringify(message));
const levels = new Map();
let pipeline = null;
let status = null;
let frames = 0;
let cycle = 0;
socket.onmessage = ({ data }) => {
  if (typeof data === 'string') {
    const event = JSON.parse(data);
    if (event.t === 'notice') {
      console.log('notice:', event.text);
    }
    return;
  }
  const frame = decodeFrame(data);
  cycle = frame.cycle;
  for (const block of frame.blocks) {
    if (block.type === 3) {
      levels.set(MODULES[block.id - 1], Uint8Array.from(asBytes(block)));
    } else if (block.type === 8) {
      pipeline = asJson(block);
    } else if (block.type === 1) {
      status = asJson(block);
    }
  }
  frames++;
};
const pause = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
/** Waits until no frame has come for a while. */
const settled = async () => {
  for (let seen = -1; seen !== frames; ) {
    seen = frames;
    // On a busy computer the answer to a command takes a while.
    await pause(300);
  }
};
send({ t: 'subscribe', blocks: ['status', 'pipeline'], fps: 60 });
send({ t: 'pause' });
send({ t: 'watch', items: MODULES.map((module, i) => ({ id: i + 1, path: `${design.cpu}/${module}`.replace(/\/$/, ''), kind: 'nets' })) });
await settled();

const films = {};
let sample = null;
const START = 30000;
for (const [name, { source, cycles, cfg, key, mode, traps }] of Object.entries(PROGRAMS)) {
  const built = await get('/compile', { language: 'asm', name: 'FILM', source: `.text\n.global main\nmain:\n${source}\n`, optimize: false, save: false });
  if (!built.success) {
    throw new Error(`${name}: ${JSON.stringify(built.diagnostics)}`);
  }
  // The program as the assembler laid it out, moved as a whole. Jumps are relative.
  const at = built.listing.findIndex((line) => line.label === 'main');
  const count = source.split('\n').length;
  const lines = built.listing.slice(at, at + count);
  send({ t: 'setMemory', address: START, values: lines.flatMap((line) => line.trytes).concat(Array(9).fill(0)) });
  // Every vector of the traps leads to a RETI.
  if (key || traps) {
    send({ t: 'setMemory', address: 45927 - 364, values: Array(729).fill(lines.at(-1).trytes[0]) });
  }
  for (const [register, value] of [['MODE', mode ?? -1], ['I', -1], ['IVEC', 45927], ['CFG', cfg ?? 121], ['PC', START]]) {
    send({ t: 'setRegister', name: register, value });
  }
  await settled();
  const film = { program: lines.map((line) => line.text), frames: [] };
  let before = {};
  for (let i = 0; i < cycles; i++) {
    const now = readLevels(places, (module) => levels.get(module));
    const changed = Object.fromEntries(Object.entries(now).filter(([signal, text]) => before[signal] !== text));
    before = now;
    film.frames.push({
      cycle,
      levels: changed,
      pipeline: { stages: pipeline.stages, stall: pipeline.stall, forwards: pipeline.forwards, prediction: pipeline.prediction, history: pipeline.history.slice(-1) },
    });
    sample ??= i === 5 ? Object.fromEntries([...levels].map(([module, bytes]) => [module, [...bytes].join('')])) : null;
    if (sample && !films.sampleValues) {
      films.sampleValues = now;
    }
    if (i === key) {
      send({ t: 'key', code: 65, char: 97, down: true, shift: false, ctrl: false, alt: false });
      await pause(40);
    }
    const seen = frames;
    send({ t: 'step', unit: 'cycle', count: 1 });
    for (let wait = 0; frames === seen && wait < 200; wait++) {
      await pause(5);
    }
    await pause(25);
    if (status.stop && status.stop.kind !== 'step' && status.stop.kind !== 'pause') {
      console.log(name, 'stopped:', status.stop.text);
      break;
    }
  }
  // The first moment shows one instruction alone, with the processor held. One film of its own is enough for that, and
  // the others begin with all stages at work, so they have one moment less than cycles.
  const [first, second, ...others] = film.frames;
  if (name === 'waiting') {
    films.held = { program: film.program, frames: [first, second] };
  }
  films[name] = { ...film, frames: [{ ...second, levels: { ...first.levels, ...second.levels } }, ...others] };
  console.log(name, film.frames.length, 'cycles');
}
// Recorded when the server still began with an empty pipeline. The tests need that moment, so the film stays as it was;
// its levels are named by signal and do not depend on the circuits.
if (existsSync(out)) {
  films.arithmetic = JSON.parse(readFileSync(out, 'utf8')).films.arithmetic;
}
const { sampleValues, ...rest } = films;
const cells = Object.fromEntries(
  await Promise.all(
    [...loaded.keys(), 'ControlTable', 'DecodeExecuteRegister', 'ExecuteMemoryRegister'].map(async (name) => {
      const { nets, instances, ports, summary, title } = await cell(name);
      return [name, { title, summary, ports, nets: nets?.map(({ id, offset }) => ({ id, offset })), instances: instances?.map(({ name: part, cell: of, kind, connections }) => ({ name: part, cell: of, kind, connections })) }];
    }),
  ),
);
writeFileSync(out, JSON.stringify({ design: { top: design.top, cpu: design.cpu }, cells, sample, sampleValues, films: rest }));
socket.close();
