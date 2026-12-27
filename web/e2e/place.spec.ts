import { expect, test } from '@playwright/test';
import { circuit } from './circuit';
import { mockServer, recorded } from './mock.mjs';

test('the circuit stays where it is when the processor is built again while it is on its way', async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('ternarysim.consent', JSON.stringify({ version: 1, decidedAt: new Date().toISOString(), categories: { diagnostics: false, advertising: false } }));
    localStorage.setItem('ternarysim.settings', JSON.stringify({ welcomed: true }));
  });
  const film = recorded();
  const known = circuit(film);
  const server = await mockServer(page, {}, film);
  let hash = 'one';
  await page.route('**/api/design', (route) => route.fulfill({ json: { hash, ...film.design, gates: 9000, flops: 1200, nets: 20000, transistors: 180000, depth: 90, maxHz: 6e6, criticalPath: [], gateHz: 12000, transistorHz: 90 } }));
  // Slow enough that the second new processor comes while the view is still on its way to the old place.
  await page.route('**/api/cells?**', async (route) => {
    await new Promise((done) => setTimeout(done, 300));
    const names = (new URL(route.request().url()).searchParams.get('names') ?? '').split(',');
    await route.fulfill({ json: names.flatMap((name) => known.get(name) ?? []) });
  });
  const across = page.getByRole('scrollbar', { name: 'Circuit, left to right' });
  await page.goto('/?part=u1&inside=1#computer/explorer');
  // The bar appears when the camera stands before the processor, whose inside is still being drawn then.
  await expect(across).toBeVisible({ timeout: 15_000 });
  await page.waitForTimeout(1000);
  const there = await across.getAttribute('aria-valuenow');
  for (const next of ['two', 'three']) {
    hash = next;
    server.setStatus({ designHash: next });
    await expect(page.getByText('Drawing the board')).toBeVisible();
    await expect(page.getByText('Drawing the board')).toBeHidden({ timeout: 15_000 });
  }
  await expect(across).toBeVisible();
  await expect(across).toHaveAttribute('aria-valuenow', there!);
});
