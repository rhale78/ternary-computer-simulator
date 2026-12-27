// Pictures of the processor view at a chosen cycle of a small program, for tools/shot.mjs. Only for a private server.
// PROGRAM='MOV A, 1;ADD A, 2' CYCLES=3 [AFTER='js'] node tools/shot.mjs http://localhost:5311/#computer/datapath out.png 1100 780 src/datapath/fixture/picture.mjs
const START = 30000;

export default async function setUp(page) {
  const base = new URL(page.url()).origin;
  const source = (process.env.PROGRAM ?? 'MOV A, 1000;MOV B, 3;ADD A, B;ADD A, 1;CMP A, B;NOP;NOP;HLT').replaceAll(';', '\n');
  const response = await fetch(`${base}/api/compile`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ language: 'asm', name: 'FILM', source: `.text\n.global main\nmain:\n${source}\n`, optimize: false, save: false }),
  });
  const built = await response.json();
  if (!built.success) {
    throw new Error(JSON.stringify(built.diagnostics));
  }
  const first = built.listing.findIndex((line) => line.label === 'main');
  const trytes = built.listing.slice(first, first + source.split('\n').length).flatMap((line) => line.trytes);
  const socket = new WebSocket(`${base.replace('http', 'ws')}/ws`);
  await new Promise((resolve) => (socket.onopen = resolve));
  const send = (message) => socket.send(JSON.stringify(message));
  send({ t: 'pause' });
  await page.waitForTimeout(300);
  send({ t: 'setMemory', address: START, values: trytes.concat(Array(9).fill(0)) });
  for (const [name, value] of [['I', -1], ['IVEC', 45927], ['CFG', Number(process.env.CFG ?? 121)], ['PC', START]]) {
    send({ t: 'setRegister', name, value });
  }
  await page.waitForTimeout(400);
  const accept = page.getByRole('button', { name: 'Reject' });
  if (await accept.isVisible().catch(() => false)) {
    await accept.click();
  }
  if (process.env.BEFORE) {
    await page.evaluate(process.env.BEFORE);
    await page.waitForTimeout(300);
  }
  for (let i = 0; i < Number(process.env.CYCLES ?? 5); i++) {
    await page.getByRole('button', { name: /^(Next cycle|Step a cycle|Step one clock cycle)/ }).first().click();
    await page.waitForTimeout(150);
  }
  if (process.env.AFTER) {
    await page.evaluate(process.env.AFTER);
  }
  await page.mouse.move(5, 5);
  await page.waitForTimeout(500);
  socket.close();
}
