// Lays every page of the built book out as on paper (A4, the narrower of the usual two) and names what is too wide or too high for it.
// cd web && node tools/print-check.mjs [folder with the built page, default dist]
// Needs Chrome. About 20 seconds for 566 pages.
import { createServer } from 'node:http';
import { createReadStream, existsSync, readdirSync, statSync } from 'node:fs';
import { extname, join, resolve, sep } from 'node:path';
import { chromium } from '@playwright/test';

const WIDTH = 673; // 210 mm without the margins of book.css, in CSS pixels
const HEIGHT = 978;
const SLACK = 5; // a millimetre in the margin is not worth a word
const TYPES = { '.html': 'text/html', '.css': 'text/css', '.js': 'text/javascript', '.svg': 'image/svg+xml', '.png': 'image/png', '.woff2': 'font/woff2' };

const root = resolve(process.argv[2] ?? 'dist');
if (!existsSync(join(root, 'book'))) {
  throw new Error(`There is no book in ${root}. Build the page first, or name the folder`);
}
const server = createServer((request, response) => {
  const file = resolve(join(root, decodeURIComponent(request.url.split('?')[0])));
  if (!file.startsWith(root + sep) || !existsSync(file) || statSync(file).isDirectory()) {
    response.writeHead(404).end();
    return;
  }
  response.writeHead(200, { 'content-type': TYPES[extname(file)] ?? 'application/octet-stream' });
  createReadStream(file).pipe(response);
});
await new Promise((ready) => server.listen(0, '127.0.0.1', ready));
const address = `http://127.0.0.1:${server.address().port}/`;
const pages = readdirSync(join(root, 'book'), { recursive: true }).filter((name) => name.endsWith('.html')).map((name) => `book/${name.replaceAll('\\', '/')}`);

function tooLarge([width, height, slack]) {
  const found = [];
  for (const one of (document.querySelector('main') ?? document.body).querySelectorAll('pre, table, svg, img, figure, blockquote, h1, h2, h3, p, code')) {
    const box = one.getBoundingClientRect();
    if (box.width === 0 || box.height === 0 || one.parentElement.closest('svg')) {
      continue;
    }
    const style = getComputedStyle(one);
    const hidden = style.overflowX === 'visible' ? 0 : one.scrollWidth - one.clientWidth;
    const wide = Math.round(Math.max(box.right - width, hidden));
    const high = Math.round(box.height - height);
    const whole = ['svg', 'IMG'].includes(one.tagName) || (style.breakInside === 'avoid' && one.tagName !== 'FIGURE');
    if (wide > slack || (high > 0 && whole)) {
      found.push(`${one.tagName.toLowerCase()} is ${wide > slack ? `${wide} px too wide` : `${high} px too high`}: ${one.textContent.trim().slice(0, 50).replace(/\s+/g, ' ')}`);
    }
  }
  return found;
}

const browser = await chromium.launch({ channel: 'chrome' });
let next = 0;
let faults = 0;
await Promise.all(Array.from({ length: 6 }, async () => {
  const page = await browser.newPage({ viewport: { width: WIDTH, height: HEIGHT } });
  await page.emulateMedia({ media: 'print' });
  while (next < pages.length) {
    const name = pages[next++];
    await page.goto(address + name, { waitUntil: 'load' });
    for (const fault of await page.evaluate(tooLarge, [WIDTH, HEIGHT, SLACK])) {
      faults++;
      console.log(`${name}: ${fault}`);
    }
  }
}));
await browser.close();
server.close();
console.log(`${pages.length} pages, ${faults} faults`);
process.exit(faults ? 1 : 0);
