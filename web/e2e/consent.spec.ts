import { expect, test, type Page } from '@playwright/test';
import { mockServer } from './mock.mjs';

/** Everything the browser keeps for this page. */
async function storage(page: Page): Promise<string[]> {
  return await page.evaluate(async () => [
    ...Object.keys(localStorage),
    ...Object.keys(sessionStorage).map((key) => `session:${key}`),
    ...(await indexedDB.databases()).map((database) => `db:${database.name}`),
    ...document.cookie.split(';').filter((cookie) => cookie.trim() !== ''),
  ]);
}

async function visit(page: Page) {
  const requests: string[] = [];
  page.on('request', (request) => requests.push(request.url()));
  const server = await mockServer(page);
  // One minute of the page's life passes in an instant, enough for every report that is on a timer.
  await page.clock.install();
  await page.goto('/#computer/screen');
  await expect(page.locator('.tern-space canvas')).toBeVisible();
  return { server, diagnostics: () => server.posts.filter((post) => post.path === '/api/diagnostics'), requests };
}
const live = (page: Page): Promise<void> => page.clock.runFor(125_000);
const provokeError = (page: Page): Promise<void> => page.evaluate(() => void window.dispatchEvent(new ErrorEvent('error', { error: new Error('made for the test') })));

test('the first paint asks with two equal buttons and nothing happens before the answer', async ({ page }) => {
  const { diagnostics, requests } = await visit(page);
  const [reject, accept] = [page.getByRole('button', { name: 'Reject' }), page.getByRole('button', { name: 'Accept' })];
  const [a, b] = [await reject.boundingBox(), await accept.boundingBox()];
  expect([a?.width, a?.height]).toEqual([b?.width, b?.height]);
  const look = (element: Element): string[] => {
    const style = getComputedStyle(element);
    return [style.backgroundColor, style.color, style.borderColor, style.fontWeight];
  };
  expect(await reject.evaluate(look)).toEqual(await accept.evaluate(look));
  await provokeError(page);
  await live(page);
  expect(diagnostics()).toEqual([]);
  expect(await storage(page)).toEqual([]);
  expect(requests.filter((url) => !url.startsWith('http://localhost:') && !url.startsWith('data:') && !url.startsWith('blob:'))).toEqual([]);
});

test('somebody without a mouse comes to the question first, and can answer it', async ({ page }) => {
  await visit(page);
  await page.keyboard.press('Tab');
  await expect(page.getByRole('button', { name: 'Reject' })).toBeFocused();
  await page.keyboard.press('Tab');
  await expect(page.getByRole('button', { name: 'Accept' })).toBeFocused();
  await page.keyboard.press('Shift+Tab');
  await page.keyboard.press('Enter');
  await expect(page.getByRole('button', { name: 'Accept' })).toBeHidden();
  expect(await storage(page)).toEqual(['ternarysim.consent']);
  // For a screen reader the page has a title of its own.
  await expect(page.getByRole('heading', { level: 1 })).toHaveText(/TERN-1/);
});

test('after Reject no diagnostics leave the page and only the answer is stored', async ({ page }) => {
  const { diagnostics } = await visit(page);
  await page.getByRole('button', { name: 'Reject' }).click();
  await expect(page.getByRole('button', { name: 'Accept' })).toBeHidden();
  await provokeError(page);
  await live(page);
  await page.reload();
  await provokeError(page);
  await live(page);
  await expect(page.getByRole('button', { name: 'Accept' })).toBeHidden();
  expect(diagnostics()).toEqual([]);
  expect(await storage(page)).toEqual(['ternarysim.consent']);
});

test('after Accept diagnostics are sent, and the footer takes it back', async ({ page }) => {
  const { diagnostics } = await visit(page);
  await page.getByRole('button', { name: 'Accept' }).click();
  await provokeError(page);
  await live(page);
  await expect.poll(() => diagnostics().map((post) => (JSON.parse(post.body ?? '{}') as { kind: string }).kind)).toEqual(expect.arrayContaining(['start', 'error', 'frameRate']));

  await page.getByRole('button', { name: 'Privacy choices' }).click();
  await page.getByRole('button', { name: 'Reject' }).click();
  const before = diagnostics().length;
  await provokeError(page);
  await live(page);
  expect(diagnostics()).toHaveLength(before);
});

test('the privacy signal opens the question already rejected', async ({ page }) => {
  await page.addInitScript(() => Object.defineProperty(navigator, 'globalPrivacyControl', { value: true }));
  const { diagnostics } = await visit(page);
  await expect(page.getByRole('button', { name: 'Reject' })).toHaveAttribute('aria-pressed', 'true');
  await expect(page.getByRole('button', { name: 'Accept' })).toBeDisabled();
  await expect(page.getByText('Global Privacy Control')).toBeVisible();
  await provokeError(page);
  await live(page);
  expect(diagnostics()).toEqual([]);
  expect(await storage(page)).toEqual([]);
});

test('a Reject in one tab stops the reports of the others', async ({ page, context }) => {
  const { diagnostics } = await visit(page);
  await page.getByRole('button', { name: 'Accept' }).click();
  await expect.poll(() => diagnostics().length).toBeGreaterThan(0);
  const other = await context.newPage();
  await mockServer(other);
  await other.goto('/#computer/screen');
  await other.getByRole('button', { name: 'Privacy choices' }).click();
  await other.getByRole('button', { name: 'Reject' }).click();
  await page.waitForTimeout(300);
  const before = diagnostics().length;
  await provokeError(page);
  await live(page);
  expect(diagnostics()).toHaveLength(before);
});
