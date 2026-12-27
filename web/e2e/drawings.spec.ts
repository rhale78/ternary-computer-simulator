import { expect, test, type Page } from '@playwright/test';
import { mockServer, recorded } from './mock.mjs';

async function open(page: Page, settings = {}): Promise<void> {
  await page.addInitScript((more) => {
    localStorage.setItem('ternarysim.consent', JSON.stringify({ version: 1, decidedAt: new Date().toISOString(), categories: { diagnostics: false, advertising: false } }));
    localStorage.setItem('ternarysim.settings', JSON.stringify({ welcomed: true, ...more }));
  }, settings);
  await mockServer(page, {}, recorded());
  await page.goto('/#computer/datapath');
  await expect(page.locator('.datapath-drawing')).toBeVisible();
}
/** The part of the sheet that is seen: x, y, width, height. */
const seen = async (page: Page): Promise<number[]> => ((await page.locator('.datapath-drawing').getAttribute('viewBox')) ?? '').split(' ').map(Number);
const across = (page: Page) => page.getByRole('scrollbar', { name: 'Processor, left to right' });

test('a drawing that is larger than its pane gets scroll bars, and they move it', async ({ page }) => {
  await open(page);
  await expect(across(page)).toBeHidden();
  const [, , whole] = await seen(page);
  await page.getByRole('button', { name: 'Larger' }).click();
  await page.getByRole('button', { name: 'Larger' }).click();
  await expect(across(page)).toBeVisible();
  const before = await seen(page);
  expect(before[2]).toBeCloseTo(whole! / 1.25 ** 2, 1);

  const thumb = (await across(page).locator('.scroll-thumb').boundingBox())!;
  await page.mouse.move(thumb.x + thumb.width / 2, thumb.y + 6);
  await page.mouse.down();
  await page.mouse.move(thumb.x + thumb.width / 2 + 900, thumb.y + 6, { steps: 4 });
  await page.mouse.up();
  const right = await seen(page);
  expect(right[0]! + right[2]!).toBeCloseTo(1240, 0);
  expect(right[1]).toBeCloseTo(before[1]!, 3);
  await expect(across(page)).toHaveAttribute('aria-valuenow', '100');

  // A click beside the thumb goes on by a window.
  const track = (await across(page).boundingBox())!;
  await page.mouse.click(track.x + 4, track.y + 6);
  expect((await seen(page))[0]).toBeLessThan(right[0]! - 100);

  await page.getByRole('button', { name: 'Whole drawing' }).click();
  await expect(across(page)).toBeHidden();
});

test('the wheel zooms or scrolls, as chosen in the settings', async ({ page }) => {
  await open(page, { wheel: 'scroll' });
  await page.getByRole('button', { name: 'Larger' }).click();
  await page.getByRole('button', { name: 'Larger' }).click();
  await page.locator('.datapath-drawing').hover();
  const before = await seen(page);
  await page.mouse.wheel(0, 60);
  await expect.poll(async () => (await seen(page))[1]).toBeGreaterThan(before[1]!);
  expect((await seen(page))[2]).toBeCloseTo(before[2]!, 3);
  await page.keyboard.down('Control');
  await page.mouse.wheel(0, -60);
  await page.keyboard.up('Control');
  await expect.poll(async () => (await seen(page))[2]).toBeLessThan(before[2]!);
});

test('in a narrow window the drawing begins at a size that can be read', async ({ page }) => {
  await page.setViewportSize({ width: 480, height: 900 });
  await open(page);
  await expect(across(page)).toBeVisible();
  const [x, , width] = await seen(page);
  expect(x).toBe(0);
  const pixels = (await page.locator('.datapath-drawing').boundingBox())!.width;
  expect(pixels / width!).toBeGreaterThanOrEqual(0.59);
});
