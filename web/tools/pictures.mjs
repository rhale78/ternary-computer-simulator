// Takes the three pictures of README.md again. Use a server with a fresh --data folder, so that nothing of yours is in them:
//   node tools/pictures.mjs http://localhost:<port>        writes docs/pictures/*.png
import { chromium } from 'playwright';
import { mkdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const url = process.argv[2] ?? 'http://localhost:5200';
const folder = fileURLToPath(new URL('../../docs/pictures/', import.meta.url));
mkdirSync(folder, { recursive: true });
const browser = await chromium.launch({ channel: 'chrome', headless: true });
try {
  // The layouts are buttons only in a wide window, so the page is made smaller afterwards.
  const page = await browser.newPage({ viewport: { width: 1600, height: 900 }, deviceScaleFactor: 0.75 });
  const wait = (ms) => page.waitForTimeout(ms);
  const layout = async (name) => { await page.locator('.presets-wide label', { hasText: name }).first().click(); await wait(3500); };
  const type = async (text, ms) => {
    await page.locator('.tern-space canvas').first().click();
    await page.keyboard.type(text, { delay: 60 });
    await page.keyboard.press('Enter');
    await wait(ms);
  };
  const shot = (name) => page.screenshot({ path: `${folder}${name}.png` });

  await page.goto(url);
  await page.getByRole('button', { name: 'Reject' }).click();
  await wait(6000);
  await page.locator('.welcome button').last().click();
  await layout('Watch');
  await type('CLS', 1500);
  await type('CALC 42 + 0t1T0', 1500);
  await type('DIR C:\\SAMPLES\\H*.*', 4000);
  await shot('watch');

  // A program that computes, stopped in the middle, so that the five stages are full.
  await type('CC -o H:\\LIFE.EXE C:\\SAMPLES\\LIFE.C', 2500);
  await page.keyboard.press('Control+Alt');
  await page.getByRole('button', { name: 'Pause' }).first().click();
  await wait(1000);
  await layout('Processor');
  for (let i = 0; i < 6; i++) { await page.getByRole('button', { name: 'Next cycle' }).click(); await wait(700); }
  await shot('processor');

  await page.getByRole('button', { name: /^Run/ }).first().click();
  await layout('Use');
  await wait(25000);
  await type('WIN', 9000);
  await shot('desktop');
} finally {
  await browser.close();
}
