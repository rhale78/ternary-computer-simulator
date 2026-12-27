// Takes a screenshot with the browser that is already installed, without touching any open window.
// node tools/shot.mjs <url> <out.png> [width] [height] [script.js]   The optional script exports default async (page) => {}
// and may export before(page), which runs before the page loads.
import { chromium } from 'playwright';
import { pathToFileURL } from 'node:url';
import { resolve } from 'node:path';

const [url, out, width = '1600', height = '1000', script] = process.argv.slice(2);
const browser = await chromium.launch({ channel: 'chrome', headless: true });
try {
  const page = await browser.newPage({ viewport: { width: Number(width), height: Number(height) } });
  page.on('console', (message) => (message.type() === 'error' ? console.log('console error:', message.text()) : undefined));
  page.on('pageerror', (error) => console.log('page error:', error.message));
  const step = script ? await import(pathToFileURL(resolve(script)).href) : null;
  await step?.before?.(page);
  await page.goto(url, { waitUntil: 'load', timeout: 20000 });
  await page.waitForTimeout(1500);
  await step?.default?.(page);
  await page.screenshot({ path: out });
} finally {
  await browser.close();
}
