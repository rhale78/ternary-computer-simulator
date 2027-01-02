// Makes the drawing of the processor core that comes with the page, src/explorer/layout/core.drawing.json.
// node tools/core-drawing.mjs [address of a running server]
// With an address it first reads the processor and the boxes of its parts from there into core.fixture.json, which takes
// about a minute. Needed after a change of the core in Hardware; a test of the server tells when.
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';

const here = (path) => fileURLToPath(new URL(`../src/explorer/layout/${path}`, import.meta.url));
const vite = await createServer({ root: fileURLToPath(new URL('..', import.meta.url)), server: { middlewareMode: true, ws: false }, appType: 'custom', logLevel: 'error' });
try {
  const source = process.argv[2];
  if (source) {
    const { Planner } = await vite.ssrLoadModule('/src/explorer/layout/planner.ts');
    const { default: ELK } = await import('elkjs/lib/elk.bundled.js');
    const known = new Map();
    const cell = (name) => {
      known.set(name, known.get(name) ?? fetch(`${source}/api/cells?names=${encodeURIComponent(name)}`).then(async (r) => (await r.json())[0]));
      return known.get(name);
    };
    const { top, cpu } = await (await fetch(`${source}/api/design`)).json();
    const inside = async (name, part) => (await cell(name)).instances.find((i) => i.name === part).cell;
    const core = await cell(await inside(await inside(top, cpu), 'core'));
    const planner = new Planner(cell, new ELK());
    const names = [...new Set(core.instances.map((i) => i.cell))];
    const outlines = Object.fromEntries(await Promise.all(names.map(async (name) => [name, (await planner.layout(name)).outline])));
    const cells = await Promise.all(known.values());
    const sizes = cells.filter((c) => c.instances && c.name !== top).map((c) => [c.name, `${c.name} ${c.instances.length} ${c.nets.length}`]);
    const below = new Set();
    const visit = (name) => {
      if (!below.has(name)) {
        below.add(name);
        cells.find((c) => c.name === name)?.instances?.forEach((i) => visit(i.cell));
      }
    };
    visit(core.name);
    const inCore = sizes.filter(([name]) => below.has(name)).sort(([a], [b]) => (a < b ? -1 : 1)).map(([, size]) => size);
    const old = JSON.parse(readFileSync(here('core.fixture.json'), 'utf8'));
    writeFileSync(here('core.fixture.json'), JSON.stringify({ ...old, core, outlines, sizes: inCore }) + '\n');
  }
  const { core, outlines } = JSON.parse(readFileSync(here('core.fixture.json'), 'utf8'));
  const boxes = new Map(Object.entries(outlines));
  const { arrangeCore } = await vite.ssrLoadModule('/src/explorer/layout/core.ts');
  const { keyOf } = await vite.ssrLoadModule('/src/explorer/layout/drawn.ts');
  const { crossings, looksJoined, runsTogether } = await vite.ssrLoadModule('/src/explorer/layout/check.ts');
  const { frame } = await vite.ssrLoadModule('/src/explorer/layout/frame.ts');
  const start = performance.now();
  const drawing = arrangeCore(core, boxes, { crossing: Number(process.env.CROSSING ?? 200), passes: Number(process.env.PASSES ?? 14) });
  const round = (_, value) => (typeof value === 'number' ? Math.round(value * 1000) / 1000 : value);
  // CROSSING, PASSES and OUT: to try several ways at the same time. Now and then wires lie on each other in one of them and not in the next.
  writeFileSync(process.env.OUT ?? here('core.drawing.json'), JSON.stringify({ key: keyOf(core, boxes), core: drawing }, round) + '\n');
  console.log(`${drawing.wires.length} wires, ${crossings(drawing)} crossings, ${runsTogether(core, frame(core, drawing).inside).length + looksJoined(core, frame(core, drawing).inside).length} faults, ${((performance.now() - start) / 1000).toFixed(1)} s`);
} finally {
  await vite.close();
}
