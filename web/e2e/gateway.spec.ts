import { expect, test, type Page } from '@playwright/test';
import { mockServer } from './mock.mjs';

const limits = { connections: 32, flows: 32, newPerSecond: 8, newBurst: 16, pingsPerSecond: 10, bytesPerSecond: 524288, silenceSeconds: 300 };
const line = { station: 1, protocol: 'tcp', name: 'example.org', address: '93.184.216.34', port: 80, reason: null, sent: 120, received: 4096, times: 1, open: false };

/** A gateway that keeps what the page sets and refuses the host "bad". Returns every order it got. */
async function gateway(page: Page, locked = false) {
  await mockServer(page);
  let rules = { on: false, anyPublic: false, entries: [] as { host: string; ports: number[] | null }[] };
  const orders: unknown[] = [];
  await page.route('**/api/gateway', async (route) => {
    if (route.request().method() === 'PUT') {
      const wanted = route.request().postDataJSON() as typeof rules;
      orders.push(wanted);
      if (wanted.entries.some((entry) => entry.host === 'bad')) {
        await route.fulfill({ status: 400, json: { error: '"bad" is no name.' } });
        return;
      }
      rules = wanted;
    }
    await route.fulfill({ json: { ...rules, works: rules.on, locked, connections: 0, flows: 0, limits } });
  });
  await page.route('**/api/gateway/log', (route) =>
    route.fulfill({
      json: [
        { ...line, id: 2, at: '2026-12-25T12:00:01Z', allowed: false, name: null, address: '192.168.1.1', reason: 'The address is not in the list.', sent: 0, received: 0 },
        { ...line, id: 1, at: '2026-12-25T12:00:00Z', allowed: true },
      ],
    }),
  );
  await page.goto('/#computer/screen');
  await page.getByRole('button', { name: 'Reject' }).click();
  return orders;
}

test('the gateway is switched on in the settings, and the sign stays until it is off', async ({ page }) => {
  const orders = await gateway(page);
  const sign = page.locator('.gateway-sign');
  await page.getByRole('button', { name: 'Settings' }).click();
  await expect(page.getByText('Off. Programs in the machine cannot reach the internet or your home network.')).toBeVisible();
  await expect(sign).toHaveCount(0);
  await page.getByRole('button', { name: 'Open the gateway' }).click();

  const dialog = page.getByRole('dialog', { name: 'Internet gateway' });
  await dialog.getByRole('switch', { name: 'Let programs in the machine out' }).click();
  await expect(dialog.getByRole('status')).toHaveText('On, but nothing is in the list yet, so nothing can be reached.');
  await dialog.getByLabel('Name or address').first().fill('example.org');
  await dialog.getByRole('button', { name: 'Add' }).click();
  await expect(dialog.getByRole('cell', { name: 'example.org', exact: true })).toBeVisible();
  expect(orders).toEqual([
    { on: true, anyPublic: false, entries: [] },
    { on: true, anyPublic: false, entries: [{ host: 'example.org', ports: [80] }] },
  ]);
  await expect(dialog.getByText('refused. The address is not in the list.')).toBeVisible();

  await page.keyboard.press('Escape');
  await expect(sign).toHaveText('Internet on');
  await sign.click();
  await dialog.getByRole('switch', { name: 'Any public address' }).click();
  await expect(sign).toHaveText('Internet on: any address');
  // It must be seen in every window, and nothing else may be pushed out for it.
  for (const width of [1600, 1400, 1230, 800, 420]) {
    await page.setViewportSize({ width, height: 900 });
    for (const thing of [sign, page.getByRole('button', { name: 'Help', exact: true, includeHidden: true })]) {
      const box = await thing.boundingBox();
      expect(box && box.x >= 0 && box.x + box.width <= width && box.y + box.height <= 900, `${width}`).toBe(true);
    }
  }
  await page.setViewportSize({ width: 1400, height: 900 });
  await dialog.getByRole('switch', { name: 'Let programs in the machine out' }).click();
  await expect(sign).toHaveCount(0);
});

test('what the server refuses is said and stays in the field', async ({ page }) => {
  await gateway(page);
  await page.getByRole('button', { name: 'Settings' }).click();
  await page.getByRole('button', { name: 'Open the gateway' }).click();
  const dialog = page.getByRole('dialog', { name: 'Internet gateway' });
  const host = dialog.getByLabel('Name or address').first();
  await host.fill('bad');
  await dialog.getByLabel('Ports', { exact: true }).fill('80-90');
  await expect(dialog.getByRole('button', { name: 'Add' })).toBeDisabled();
  await dialog.getByLabel('Ports', { exact: true }).fill('80');
  await dialog.getByRole('button', { name: 'Add' }).click();
  await expect(dialog.getByRole('alert')).toHaveText('"bad" is no name.');
  await expect(host).toHaveValue('bad');
});

test('a gateway that is locked off shows why, and its switches do nothing', async ({ page }) => {
  const orders = await gateway(page, true);
  await page.getByRole('button', { name: 'Settings' }).click();
  await page.getByRole('button', { name: 'Open the gateway' }).click();
  const dialog = page.getByRole('dialog', { name: 'Internet gateway' });
  await expect(dialog.getByRole('switch', { name: 'Let programs in the machine out' })).toBeDisabled();
  await expect(dialog.getByRole('switch', { name: 'Any public address' })).toBeDisabled();
  await expect(dialog.getByRole('status')).toContainText('Locked off. TernarySim was started with -NoInternet');
  expect(orders).toEqual([]);
});
