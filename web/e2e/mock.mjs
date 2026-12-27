// A stand-in for the server, for tests and for looking at the interface without a machine. Never part of the app.
import { readFileSync } from 'node:fs';
const LINES = [
  'TernDOS 1.0                                             0t1T0 = 6',
  '',
  'C:\\>dir samples',
  ' Volume in drive C is TERNDOS',
  '',
  'HELLO    C          148  2026-06-01  09:12',
  'QUEENS   C        1,204  2026-06-01  09:12',
  'SORTING  EXE      3,511  2026-06-01  09:14',
  '        3 files, 4,863 trytes. 13,122 sectors free.',
  '',
  '\u2554\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2564\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2557  \u250c\u2500\u2500\u2500\u2500\u252c\u2500\u2500\u2500\u2500\u2510  \u2588\u2593\u2592\u2591 \u2580\u2584\u258c\u2590',
  '\u2551 The quick \u2502 brown fox \u2551  \u2502 \u03b1\u03b2 \u2502 \u0416\u044f \u2502  \u2190\u2191\u2192\u2193 \u2264\u2265\u2260\u00b1\u00d7\u00f7',
  '\u255a\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2567\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u2550\u255d  \u2514\u2500\u2500\u2500\u2500\u2534\u2500\u2500\u2500\u2500\u2518',
  '',
  'jumps over the lazy dog. Gr\u00fc\u00dfe, \u00e7a va? \u00a1Ma\u00f1ana! {[(#$%&@)]}',
  '',
  'C:\\>',
];
const PARTS = [-13, 0, 13];

export function screen(lines = LINES) {
  const data = new Int16Array(36 + 4000);
  data[1] = (lines.length - 1) * 80 + 4;
  for (let i = 0; i < 27; i++) {
    data[8 + i] = PARTS[Math.floor(i / 9)] * 729 + PARTS[Math.floor(i / 3) % 3] * 27 + PARTS[i % 3];
  }
  data[3] = -13;
  for (let i = 0; i < 2000; i++) {
    data[36 + i * 2] = 32;
    data[37 + i * 2] = 13 - 13 * 27;
  }
  lines.forEach((line, row) => {
    [...line].forEach((character, column) => {
      const at = 36 + (row * 80 + column) * 2;
      data[at] = character.codePointAt(0);
      data[at + 1] = (row === 0 ? 13 - 12 * 27 : row > 9 && row < 13 ? 12 - 13 * 27 : 0 * 27 - 13 * 27 + 13) + (row === 3 ? 729 * 9 : 0);
    });
    if (row === 0) {
      for (let column = 0; column < 80; column++) {
        data[37 + column * 2] = 13 - 12 * 27;
      }
    }
  });
  return data;
}

export const status = {
  powered: true,
  running: true,
  stop: null,
  clockHz: 5_000_000,
  actualHz: 4_998_000,
  instructionsPerSecond: 2_100_000,
  engine: 'auto',
  engineNow: 'mixed',
  circuitShare: 0.00248,
  phase: 2,
  halted: false,
  recording: false,
  features: { pipeline: true, forwarding: true, prediction: true, icache: true, dcache: true, waitStates: 2, fastAdder: false, largeCache: false },
  clock: { sync: 'second', ahead: 0 },
  designHash: 'mock',
  cycles: 1_234_567,
  instructions: 600_000,
  program: { pid: 4, name: 'EDIT.EXE', path: 'C:\\BIN\\EDIT.EXE', console: 0 },
  where: {
    address: 41_013,
    text: 'ADD   A, 1',
    symbol: 'main',
    offset: 14,
    file: 'hello.c',
    line: 12,
    source: '    count = count + 1;',
    unit: 'u1/core/execute/alu',
    unitText: 'Execute: 41 + 1 = 42',
    busText: 'reads 81 from RAM',
  },
  voices: [],
};
const cpu = {
  registers: { A: 42, B: 7, C: 0, D: -12, E: 0, X: 41_000, Y: 0, FP: 60_210, SP: 60_202 },
  pc: 41_013,
  s: 1,
  c: 0,
  i: 1,
  special: { EPC: 0, EFL: 0, IVEC: -729_000, CFG: 121, CYC: 1_234_567, CAUSE: -10, SCR0: 0, SCR1: 0 },
};
const part = (name, cell, kind) => ({ name, cell, kind, title: cell === 'SUM' ? 'SUM gate' : cell, connections: {} });
const CELLS = {
  board: [part('u1', 'cpu', 'module')],
  cpu: [part('core', 'core', 'module')],
  core: [part('execute', 'execute', 'module')],
  execute: [part('alu', 'alu', 'module')],
  alu: [part('adder', 'adder', 'module')],
  adder: [part('fa0', 'SUM', 'gate')],
};
const NODES = ['+5 V', '0 V', '-5 V', 'a', 'b', 'out'];

function frame(blocks) {
  const padded = (length) => (length + 7) & ~7;
  const buffer = Buffer.alloc(16 + blocks.reduce((sum, block) => sum + 8 + padded(block.data.length), 0));
  buffer.write('TRN1', 0, 'latin1');
  buffer.writeUInt32LE(blocks.length, 4);
  buffer.writeDoubleLE(status.cycles, 8);
  let at = 16;
  for (const { type, id = 0, data } of blocks) {
    buffer.writeUInt8(type, at);
    buffer.writeUInt16LE(id, at + 2);
    buffer.writeUInt32LE(data.length, at + 4);
    data.copy(buffer, at + 8);
    at += 8 + padded(data.length);
  }
  return buffer;
}
const json = (value) => Buffer.from(JSON.stringify(value));

/** A recorded cycle of the real processor. Its wires all carry 0 here, which is enough for tests of how a drawing is moved. */
export const recorded = () => JSON.parse(readFileSync(new URL('../src/datapath/fixture/films.fixture.json', import.meta.url), 'utf8'));

/** Answers the WebSocket and the REST calls of a Playwright page. With a film (see recorded) the processor can be drawn. Returns what the page sent and a way to change the status. */
export async function mockServer(page, change = {}, film = null) {
  let now = { ...status, ...change };
  let nowCpu = cpu;
  const sent = [];
  const posts = [];
  const sockets = new Set();
  const picture = Buffer.from(screen().buffer);
  /** What each page watches now. */
  let watched = [];
  const push = (blocks) => sockets.forEach((socket) => socket.send(frame(blocks)));
  await page.routeWebSocket(/\/ws$/, (socket) => {
    sockets.add(socket);
    socket.onMessage((text) => {
      const message = JSON.parse(text);
      sent.push(message);
      if (message.t === 'subscribe') {
        socket.send(frame([{ type: 1, data: json(now) }, { type: 7, data: json(nowCpu) }, { type: 2, data: picture }]));
      } else if (message.t === 'watch') {
        watched = message.items;
        const fets = message.items.filter((item) => item.kind === 'fets');
        if (film) {
          const { cycle, pipeline } = film.films.arithmetic.frames[3];
          const nets = message.items.filter((item) => item.kind === 'nets').map((item) => ({ type: 3, id: item.id, data: Buffer.alloc(8192, 1) }));
          socket.send(frame([...nets, { type: 8, data: json({ live: true, cacheUses: [], ...pipeline, cycle }) }]));
        }
        socket.send(
          frame(fets.map((item) => ({ type: 4, id: item.id, data: Buffer.from([2, 1, 0, 2, 0, 1, ...Array.from({ length: 22 }, (_, i) => Number(i % 3 === 0 && i < 20))]) }))),
        );
      }
    });
    socket.onClose(() => sockets.delete(socket));
  });
  await page.route('**/api/**', async (route) => {
    const url = new URL(route.request().url());
    if (route.request().method() !== 'GET') {
      posts.push({ path: url.pathname, body: route.request().postData() });
      await route.fulfill({ status: 204 });
    } else if (film && url.pathname === '/api/design') {
      await route.fulfill({ json: { hash: 'film', ...film.design, gates: 9000, flops: 1200, nets: 20000, transistors: 180000, depth: 90, maxHz: 6e6, criticalPath: [], gateHz: 12000, transistorHz: 90 } });
    } else if (film && url.pathname === '/api/cells') {
      await route.fulfill({ json: (url.searchParams.get('names') ?? '').split(',').filter((name) => film.cells[name]).map((name) => ({ name, summary: '', doc: '', totals: { gates: 0, flops: 0, transistors: 0 }, ...film.cells[name] })) });
    } else if (url.pathname === '/api/design') {
      await route.fulfill({ json: { hash: 'mock', top: 'board', cpu: 'u1', gates: 9000, flops: 1200, nets: 20000, transistors: 180000, depth: 90, maxHz: 6e6, criticalPath: [], gateHz: 12000, transistorHz: 90 } });
    } else if (url.pathname === '/api/cells') {
      const names = (url.searchParams.get('names') ?? '').split(',');
      await route.fulfill({ json: names.map((name) => ({ name, title: name, summary: '', doc: '', kind: 'module', ports: [], totals: { gates: 0, flops: 0, transistors: 0 }, instances: CELLS[name] ?? [] })) });
    } else if (url.pathname.endsWith('/transistors')) {
      await route.fulfill({
        json: {
          cell: 'SUM', width: 100, height: 100, wires: [], dots: [], pins: [], labels: [], states: [],
          nodes: NODES.map((name, id) => ({ id, name, kind: id < 3 ? 'rail' : id < 5 ? 'input' : 'output', level: null })),
          // Each transistor joins a rail with a wire that has the same level.
          devices: Array.from({ length: 22 }, (_, id) => ({ id, name: `T${id}`, type: 'n', drain: id % 3, source: [3, 4, 5][id % 3] })),
        },
      });
    } else {
      await route.fulfill({ status: 404, json: { error: 'The stand-in does not know this.' } });
    }
  });
  return {
    sent,
    posts,
    setStatus(next) {
      now = { ...now, ...next };
      sockets.forEach((socket) => socket.send(frame([{ type: 1, data: json(now) }])));
    },
    /** New registers and flags. */
    setCpu({ registers, ...rest }) {
      nowCpu = { ...nowCpu, ...rest, registers: { ...nowCpu.registers, ...registers } };
      push([{ type: 7, data: json(nowCpu) }]);
    },
    /** The same level on every wire of the parts whose levels somebody watches. `sizes` tells how many trits a part has. */
    setNets(level, sizes = {}) {
      push(watched.filter((item) => item.kind === 'nets').map((item) => ({ type: 3, id: item.id, data: Buffer.alloc(sizes[item.path] ?? 8192, level) })));
    },
    /** New levels of the six nodes of the gate, and which of its 22 transistors conduct. */
    setGate(nodes, conducts) {
      push(watched.filter((item) => item.kind === 'fets').map((item) => ({ type: 4, id: item.id, data: Buffer.from([...nodes, ...Array.from({ length: 22 }, (_, i) => Number(conducts(i)))]) })));
    },
    disconnect() {
      sockets.forEach((socket) => socket.close());
    },
  };
}
