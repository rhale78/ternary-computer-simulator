// Checks the page without a server in a real browser, after tools/page.mjs has built it:
//
//   node tools/page-check.mjs [folder] [--pictures folder]        default: ../artifacts/page
//
// It hands the files out below /somewhere/, as GitHub Pages does, and answers nothing else. Needs Chrome.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import http from 'node:http';
import path from 'node:path';
import { chromium } from 'playwright';

const args = process.argv.slice(2);
const pictures = args.includes('--pictures') ? args[args.indexOf('--pictures') + 1] : null;
const folder = path.resolve(args[0] && !args[0].startsWith('--') ? args[0] : '../artifacts/page');
const TYPES = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.wasm': 'application/wasm', '.json': 'application/json', '.svg': 'image/svg+xml', '.woff2': 'font/woff2' };
const PLACE = '/somewhere/';
const missing = [];
const server = http.createServer((request, response) => {
  const address = decodeURIComponent(request.url.split('?')[0]);
  let file = path.join(folder, address.slice(PLACE.length));
  if (address.endsWith('/')) {
    file = path.join(file, 'index.html');
  }
  if (!address.startsWith(PLACE) || !file.startsWith(folder) || !fs.existsSync(file) || request.method !== 'GET') {
    missing.push(`${request.method} ${address}`);
    response.writeHead(404).end();
    return;
  }
  response.writeHead(200, { 'content-type': TYPES[path.extname(file)] ?? 'application/octet-stream' });
  fs.createReadStream(file).pipe(response);
});
await new Promise((ready) => server.listen(0, '127.0.0.1', ready));
const origin = `http://127.0.0.1:${server.address().port}`;
const browser = await chromium.launch({ channel: 'chrome', headless: true });
const began = Date.now();
const say = (text) => console.log(`${((Date.now() - began) / 1000).toFixed(1).padStart(5)} s  ${text}`);

try {
  const context = await browser.newContext({ viewport: { width: 1600, height: 950 } });
  const requests = [];
  const faults = [];
  context.on('request', (request) => requests.push(request.url()));
  context.on('weberror', (error) => faults.push(error.error().message));
  const open = async (hash = '') => {
    const page = await context.newPage();
    page.on('console', (message) => message.type() === 'error' && faults.push(message.text()));
    await page.goto(origin + PLACE + hash);
    return page;
  };
  /** The text of the machine's screen, from the spoken copy of it. */
  const reads = (page, text, seconds = 40) =>
    page.waitForFunction((wanted) => [...document.querySelectorAll('.tern-space *, [aria-live], [role=log]')].some((e) => e.textContent?.includes(wanted)), text, { timeout: seconds * 1000 });
  const type = async (page, line) => {
    await page.locator('.tern-space canvas').first().click();
    await page.keyboard.type(`${line}\n`, { delay: 25 });
  };
  const kept = (page) =>
    page.evaluate(
      () =>
        new Promise((resolve) => {
          const request = indexedDB.open('ternarysim');
          request.onsuccess = () => {
            const work = request.result.transaction(['values', 'sectors']);
            const reports = work.objectStore('values').get('diagnostics');
            const sectors = work.objectStore('sectors').count();
            const moments = work.objectStore('values').get('moments');
            work.oncomplete = () => (request.result.close(), resolve({ reports: reports.result?.length ?? 0, sectors: sectors.result, moments: moments.result?.length ?? 0 }));
          };
        }),
    );
  const picture = async (page, name) => pictures && page.screenshot({ path: path.join(pictures, `${name}.png`) });

  const page = await open('#computer/screen,explorer');
  // The first paint asks, with two equal buttons, before anything else is kept.
  const [reject, accept] = [page.getByRole('button', { name: 'Reject', exact: true }), page.getByRole('button', { name: 'Accept', exact: true })];
  await reject.waitFor();
  await accept.waitFor();
  await reject.click();
  say('asked, and rejected');
  await page.waitForFunction(() => document.body.innerText.includes('runs at'), null, { timeout: 40_000 });
  say('the machine runs');
  await page.waitForFunction(() => document.querySelector('.rail, nav, aside')?.closest('body')?.innerText.includes('COMMAND on'), null, { timeout: 60_000 });
  say('TernDOS is there');
  await picture(page, 'start');
  await type(page, 'ECHO three states > C:\\MINE.TXT');
  await type(page, 'CLS');
  await page.waitForTimeout(3500);
  const after = await kept(page);
  assert.ok(after.sectors > 0, 'the drive was not kept');
  assert.equal(after.reports, 0, 'there are reports after Reject');
  say(`${after.sectors} sectors of drive C are kept, no reports`);
  await page.getByRole('button', { name: 'Saved moments' }).first().click();
  await page.locator('dialog[open]').getByRole('button', { name: 'Save this moment' }).click();
  for (let i = 0; i < 40 && (await kept(page)).moments === 0; i++) {
    await page.waitForTimeout(500);
  }
  assert.equal((await kept(page)).moments, 1, 'the moment was not kept');
  say('a moment is saved');
  await page.close();

  const again = await open('#files/files');
  await again.waitForFunction(() => document.body.innerText.includes('MINE.TXT'), null, { timeout: 60_000 });
  say('the file is there on the next visit');
  await picture(again, 'files');
  await again.close();

  // Two tabs: the first one saves, the second one says that it does not, and nothing gets mixed.
  const tab = async () => {
    const one = await open('#computer/screen');
    await one.waitForFunction(() => document.body.innerText.includes('COMMAND on'), null, { timeout: 60_000 });
    return one;
  };
  const first = await tab();
  const second = await tab();
  await second.getByText('Your files are not saved.').waitFor();
  assert.equal(await first.getByText('Your files are not saved.').count(), 0);
  await type(first, 'ECHO one > C:\\ONE.TXT');
  await type(second, 'ECHO two > C:\\TWO.TXT');
  await first.waitForTimeout(1500);
  await type(first, 'ECHO three > C:\\THREE.TXT');
  // Closed at once, as people do. The words are typed and Enter is pressed; a second is little for all the rest.
  await first.waitForTimeout(1000);
  await first.close();
  await second.close();
  const files = await open('#files/files');
  await files.waitForFunction(() => document.body.innerText.includes('ONE.TXT'), null, { timeout: 60_000 });
  const listed = await files.evaluate(() => document.body.innerText);
  assert.deepEqual(['ONE.TXT', 'THREE.TXT', 'MINE.TXT', 'TWO.TXT'].map((name) => listed.includes(name)), [true, true, true, false], 'files after two tabs');
  assert.equal(await files.getByText('Copy to H').count(), 0);
  await files.getByText('ONE.TXT').first().click();
  const [saved] = await Promise.all([files.waitForEvent('download'), files.getByRole('button', { name: 'Download', exact: true }).first().click()]);
  assert.equal(fs.readFileSync(await saved.path(), 'utf8').trim(), 'one');
  await files.close();
  say('two tabs do not mix, a quick close loses nothing, and a file can be taken home');

  // A browser that says no by itself is taken at its word; one that says yes keeps reports, and here only.
  const signal = await context.newPage();
  await signal.addInitScript(() => {
    localStorage.removeItem('ternarysim.consent');
    Object.defineProperty(Navigator.prototype, 'globalPrivacyControl', { value: true, configurable: true });
  });
  await signal.goto(origin + PLACE);
  await signal.getByText('Global Privacy Control').waitFor();
  assert.equal(await signal.getByRole('button', { name: 'Accept', exact: true }).isDisabled(), true);
  await signal.waitForTimeout(1000);
  assert.equal((await kept(signal)).reports, 0, 'reports in spite of the signal');
  await signal.close();
  const yes = await context.newPage();
  await yes.goto(origin + PLACE);
  await yes.evaluate(() => localStorage.removeItem('ternarysim.consent'));
  await yes.reload();
  await yes.getByRole('button', { name: 'Accept', exact: true }).click();
  await yes.waitForTimeout(1500);
  assert.ok((await kept(yes)).reports > 0, 'no reports after Accept');
  await yes.getByRole('button', { name: 'Privacy choices' }).click();
  await yes.getByRole('button', { name: 'Reject', exact: true }).click();
  await yes.waitForTimeout(1000);
  assert.equal((await kept(yes)).reports, 0, 'Reject has not deleted the reports');
  await yes.close();
  say('the privacy signal counts as no; Accept keeps reports here, and Reject deletes them');

  assert.deepEqual(missing, [], 'addresses that are no files');
  assert.deepEqual([...new Set(requests.map((url) => new URL(url)).filter((url) => url.origin !== origin && !['blob:', 'data:'].includes(url.protocol)).map(String))], [], 'requests to other places');
  assert.deepEqual(faults, [], 'faults in the page');
  say('nothing was asked anywhere else, and there were no faults');
} catch (error) {
  console.error(error.message.split('\n').slice(0, 12).join('\n'));
  const pages = browser.contexts()[0]?.pages() ?? [];
  if (pictures && pages.length > 0) {
    await pages.at(-1).screenshot({ path: path.join(pictures, 'failed.png') });
  }
  console.error('missing:', missing.join(', ') || 'nothing');
  process.exitCode = 1;
} finally {
  await browser.close();
  server.close();
}
