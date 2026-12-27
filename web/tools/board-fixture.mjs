// Records the board for the tests of its drawing, src/explorer/layout/board.fixture.json: the board and one entry for every kind of part.
// node tools/board-fixture.mjs <address of a running server>
// Needed after a change of the board or of a chip's pins. The recording is of the plain board: standard adder, small caches, no gates for ROM and disk.
// A server starts with the fast adder, so this asks for the plain board first, and for the settings of a new server at the end. So use a server of your own.
import { writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const source = process.argv[2];
if (!source) {
  throw new Error('Say where the server is: node tools/board-fixture.mjs http://localhost:5270');
}
const cells = async (names) => (await fetch(`${source}/api/cells?names=${names.map(encodeURIComponent).join(',')}`)).json();
const design = async () => (await (await fetch(`${source}/api/design`)).json()).top;
const talk = new WebSocket(`${source.replace('http', 'ws')}/ws`);
await new Promise((resolve, reject) => {
  talk.onopen = resolve;
  talk.onerror = () => reject(new Error(`No TernarySim answers at ${source}`));
});
const set = (features) => talk.send(JSON.stringify({ t: 'features', features }));
set({ fastAdder: false });
for (let i = 0; (await design()) !== 'TERN1'; i++) {
  if (i > 240) {
    throw new Error('The server does not change to the plain board');
  }
  await new Promise((next) => setTimeout(next, 500));
}
const top = await design();
const [board] = await cells([top]);
const parts = {};
for (const name of new Set(board.instances.map((one) => one.cell))) {
  [parts[name]] = await cells([name]);
}
const file = fileURLToPath(new URL('../src/explorer/layout/board.fixture.json', import.meta.url));
writeFileSync(file, `${JSON.stringify({ board, parts })}\n`);
set(null);
await new Promise((next) => setTimeout(next, 500));
talk.close();
console.log(`${board.title}: ${Object.keys(parts).length} kinds of parts, ${board.totals.gates} gates, ${board.totals.transistors} transistors`);
