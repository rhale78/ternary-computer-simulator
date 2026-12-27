import { readFileSync } from 'node:fs';
import { expect, test } from '@playwright/test';
import { mockServer } from './mock.mjs';

const fixture = (name: string) => JSON.parse(readFileSync(new URL(`../src/lab/fixtures/${name}.json`, import.meta.url), 'utf8'));

test('the voltages of a gate on the lab board can be followed in time', async ({ page }) => {
  const errors: string[] = [];
  page.on('pageerror', (error) => errors.push(error.message));
  await page.addInitScript(() => {
    localStorage.setItem('ternarysim.consent', JSON.stringify({ version: 1, decidedAt: new Date().toISOString(), categories: { diagnostics: false, advertising: false } }));
    localStorage.setItem('ternarysim.settings', JSON.stringify({ welcomed: true }));
  });
  await mockServer(page);
  const [cells, drawings] = [fixture('cells'), fixture('transistors')];
  await page.route('**/api/cells?**', (route) => {
    const names = (new URL(route.request().url()).searchParams.get('names') ?? '').split(',');
    return route.fulfill({ json: (Array.isArray(cells) ? cells : Object.values(cells)).filter((cell: { name: string }) => names.includes(cell.name)) });
  });
  await page.route('**/api/cells/STI/transistors', (route) => route.fulfill({ json: drawings.STI }));
  await page.goto('/#lab');
  const board = page.locator('.lab canvas').first();
  await page.getByRole('button', { name: 'STI', exact: true }).click();
  const box = (await board.boundingBox())!;
  await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2);
  await page.keyboard.press('Escape');
  await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2);
  await page.getByRole('button', { name: 'Voltages over time' }).click();

  const dialog = page.getByRole('dialog', { name: /voltages over time/ });
  await expect(dialog.getByText('Delay')).toBeVisible();
  // The transistors are there to be seen, not squeezed to nothing between the curves and the numbers.
  expect((await dialog.locator('canvas').boundingBox())!.height).toBeGreaterThan(150);
  const delay = async (): Promise<number> => {
    const text = (await dialog.locator('dd').first().textContent())!;
    return parseFloat(text) * (text.endsWith('ns') ? 1000 : 1);
  };
  const one = await delay();
  await dialog.getByLabel('Output leads to').selectOption('16');
  expect(await delay()).toBeGreaterThan(one * 5);

  const time = dialog.getByRole('slider', { name: 'Time' });
  await time.press('End');
  await expect(dialog.locator('output')).toContainText(/Y [+−]5\.0 V/);
  await dialog.getByRole('button', { name: 'Close' }).click();
  await expect(dialog).toBeHidden();
  expect(errors).toEqual([]);
});
