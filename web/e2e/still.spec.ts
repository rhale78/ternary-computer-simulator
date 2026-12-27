import { expect, test, type Locator, type Page } from '@playwright/test';
import { circuit } from './circuit';
import { mockServer, recorded } from './mock.mjs';

/** Nothing may jump: words that stand still while the machine runs have to stay where they are, whatever the values between them do. */

const [MINUS, ZERO, PLUS, FLOATING, CONFLICT] = [0, 1, 2, 3, 4];

async function quiet(page: Page): Promise<void> {
  await page.addInitScript(() => {
    localStorage.setItem('ternarysim.consent', JSON.stringify({ version: 1, decidedAt: new Date().toISOString(), categories: { diagnostics: false, advertising: false } }));
    localStorage.setItem('ternarysim.settings', JSON.stringify({ welcomed: true }));
  });
}

/** Where each of these words stands within a part of the page, in pixels. A missing one is told by name. */
const places = (within: Locator, words: string[]): Promise<Record<string, string>> =>
  within.evaluate((root, list) => {
    const found: Record<string, string> = {};
    for (const word of list) {
      const walk = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
      let at = 'missing';
      let n = 0;
      while (walk.nextNode()) {
        const text = walk.currentNode.textContent ?? '';
        const start = text.indexOf(word);
        if (start >= 0) {
          const range = document.createRange();
          range.setStart(walk.currentNode, start);
          range.setEnd(walk.currentNode, start + word.length);
          const { x, y } = range.getBoundingClientRect();
          at = `${n++ === 0 ? '' : `${at}; `}${x.toFixed(1)}, ${y.toFixed(1)}`;
        }
      }
      found[word] = at;
    }
    return found;
  }, words);

const noneMissing = (found: Record<string, string>): void => expect(Object.entries(found).filter(([, at]) => at === 'missing')).toEqual([]);

test('the words of the rail and of the line at the bottom stay where they are', async ({ page }) => {
  await quiet(page);
  const server = await mockServer(page);
  await page.goto('/#computer/screen,explorer');
  const rail = page.getByRole('navigation', { name: /Depth/ });
  await expect(rail).toContainText('of 22 conduct');
  const words = ['Screen', 'Assembly', 'hello.c', 'main', 'Machine', 'Register', '= ', 'Its 18 trits', 'Last result', 'Carry', 'Board', 'This instruction', 'CPU', 'Gates', 'fa0', 'in Execute', 'gives', 'Transistors', ' of ', 'conduct', 'pass'];
  const line = ['TernDOS runs', 'on the fast engine', 'cycles per second are', 'gate by gate'];
  const before = { ...(await places(rail, words)), ...(await places(page.locator('.honest'), line)) };
  noneMissing(before);
  const moments = [
    { a: -193_710_244, flag: -1, nodes: [MINUS, MINUS, MINUS, MINUS, MINUS, MINUS], conducts: () => true, hz: 850_000, share: 0.9 },
    { a: 0, flag: 0, nodes: [PLUS, PLUS, PLUS, FLOATING, CONFLICT, ZERO], conducts: () => false, hz: 5_020_000, share: 0.000002 },
    { a: 7, flag: 1, nodes: [PLUS, ZERO, MINUS, PLUS, ZERO, MINUS], conducts: (i: number) => i % 2 === 0, hz: 4_990_000, share: 0.0024 },
  ];
  for (const { a, flag, nodes, conducts, hz, share } of moments) {
    server.setCpu({ registers: { A: a }, s: flag, c: flag });
    server.setGate(nodes, conducts);
    server.setStatus({ actualHz: hz, circuitShare: share, cycles: 9_876_543_210 });
    await expect(rail).toContainText(a.toLocaleString('en-US'));
    await expect(rail).toContainText(['negative', 'zero', 'positive'][flag + 1]!);
    // Pictures come at most four times per second.
    await page.waitForTimeout(400);
    expect({ ...(await places(rail, words)), ...(await places(page.locator('.honest'), line)) }).toEqual(before);
  }
});

/** The explorer with the recorded board. The real chips have pins of 1 to 27 trits. */
async function board(page: Page, place: string) {
  await quiet(page);
  const film = recorded();
  const known = circuit(film);
  const server = await mockServer(page, {}, film);
  await page.route('**/api/cells?**', async (route) => {
    const names = (new URL(route.request().url()).searchParams.get('names') ?? '').split(',');
    await route.fulfill({ json: names.flatMap((name) => known.get(name) ?? []) });
  });
  await page.goto(`/${place}#computer/screen,explorer`);
  const { nets } = known.get(film.design.top) as { nets: { offset: number; width: number }[] };
  const trits = Math.max(...nets.map(({ offset, width }) => offset + width));
  return { set: (level: number) => server.setNets(level, { '': trits }), server };
}

test('the sheet about a chip and the one about a wire keep their lines while the values change', async ({ page }) => {
  const { set } = await board(page, '?part=u8');
  const sheet = page.getByRole('complementary', { name: 'About the selection' });
  await expect(sheet.getByRole('button', { name: 'BANK_D' })).toBeVisible({ timeout: 15_000 });
  const pins = await sheet.locator('.pins th').allInnerTexts();
  expect(pins.length).toBeGreaterThan(10);
  set(ZERO);
  await expect(sheet.locator('.pins')).toContainText('000 000 000');
  // The text under each pin says what it is for, and stays there.
  const texts = (await sheet.locator('.pin-doc').allInnerTexts()).map((text) => text.slice(0, 30));
  expect(texts).toHaveLength(pins.length);
  pins.push(...texts);
  const before = await places(sheet, pins);
  noneMissing(before);
  for (const [level, text] of [[PLUS, '+++ +++ +++'], [MINUS, '--- --- ---'], [FLOATING, 'nobody drives it'], [CONFLICT, 'no number']] as const) {
    set(level);
    await expect(sheet.locator('.pins')).toContainText(text);
    expect(await places(sheet, pins)).toEqual(before);
  }

  // Trytes, an address, one trit
  for (const [pin, words] of [['BANK_D', ['Trytes 0, 1, 2', 'As a word']], ['REG', []], ['RW', []]] as const) {
    await expect(sheet.getByRole('button', { name: pin, exact: true })).toBeVisible();
    await sheet.getByRole('button', { name: pin, exact: true }).click();
    await expect(sheet).toContainText('Carries now');
    set(ZERO);
    await expect(sheet.locator('.facts-card')).toContainText('0');
    await page.waitForTimeout(200);
    const fixed = [...words, 'Carries now', 'Before the step', 'Driven by', 'Read by', 'Watch in the logic analyser'];
    const still = await places(sheet, fixed);
    noneMissing(still);
    for (const level of [PLUS, MINUS, FLOATING, CONFLICT]) {
      set(level);
      await expect(sheet.locator('.facts-card')).toContainText({ [PLUS]: '+', [MINUS]: '-', [FLOATING]: 'floating', [CONFLICT]: 'conflict' }[level]!);
      expect(await places(sheet, fixed)).toEqual(still);
    }
    await page.goBack().catch(() => undefined);
    await page.goto('/?part=u8#computer/screen,explorer');
  }
});

test('the card at the pointer keeps its size and its place while the value changes', async ({ page }) => {
  const { set } = await board(page, '');
  await expect(page.locator('.explorer canvas')).toBeVisible();
  await expect(page.getByText('Drawing the board')).toBeHidden({ timeout: 15_000 });
  await page.locator('.explorer canvas').focus();
  const card = page.locator('.card-float');
  // Several wires, because each has its own rows.
  for (let i = 0; i < 6; i++) {
    await page.keyboard.press('w');
    await expect(card).toBeVisible();
    set(ZERO);
    await page.waitForTimeout(300);
    const before = await card.boundingBox();
    for (const level of [PLUS, FLOATING, MINUS, CONFLICT]) {
      set(level);
      await page.waitForTimeout(250);
      expect(await card.boundingBox()).toEqual(before);
    }
  }
});

test('the rail says what a selected chip is and goes back to the instruction', async ({ page }) => {
  await board(page, '?part=u8');
  const rail = page.getByRole('navigation', { name: /Depth/ });
  await expect(rail).toContainText('Your selection', { timeout: 15_000 });
  await expect(rail.getByRole('button', { name: /^Chip: U8/ })).toBeVisible();
  await expect(rail.getByRole('button', { name: /^Gates: U8: Simulated as a whole block, without gates/ })).toBeVisible();
  await rail.getByRole('button', { name: 'Follow the instruction' }).click();
  await expect(rail).toContainText('This instruction');
  await expect(rail.getByRole('button', { name: /^CPU: Execute: 41/ })).toBeVisible();
  await rail.getByRole('button', { name: 'Show my selection' }).click();
  await expect(rail.getByRole('button', { name: /^Chip: U8/ })).toBeVisible();
});
