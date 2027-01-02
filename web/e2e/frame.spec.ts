import { expect, test, type Page } from '@playwright/test';
import { mockServer } from './mock.mjs';

type Server = Awaited<ReturnType<typeof mockServer>>;

async function open(page: Page, place = '', change = {}): Promise<Server> {
  await page.addInitScript(() => {
    localStorage.setItem('ternarysim.consent', JSON.stringify({ version: 1, decidedAt: new Date().toISOString(), categories: { diagnostics: false, advertising: false } }));
    localStorage.setItem('ternarysim.settings', JSON.stringify({ welcomed: true }));
  });
  const server = await mockServer(page, change);
  await page.goto(`/${place}`);
  await expect(page.locator('.honest')).toContainText('TernDOS runs at 5 MHz');
  return server;
}
/** Where the picture is, once it has been fitted into its pane. A canvas without a picture is 300 pixels wide. */
async function pictureBox(page: Page) {
  const canvas = page.locator('.tern-space canvas');
  await expect.poll(async () => (await canvas.boundingBox())?.width ?? 0).toBeGreaterThan(700);
  const box = await canvas.boundingBox();
  if (!box) {
    throw new Error('The picture is gone.');
  }
  return box;
}
const sentKeys = (server: Server) => server.sent.filter((message) => message.t === 'key').map((message) => [message.code, message.char, message.down]);

test('typing on the screen reaches the machine, and Ctrl+Alt gives the keys back', async ({ page }) => {
  const server = await open(page, '#computer/screen');
  await page.locator('.tern-space canvas').click();
  await page.keyboard.press('d');
  await page.keyboard.press('Shift+A');
  await page.keyboard.press('F1');
  // Messages arrive a moment after the keys.
  await expect.poll(() => sentKeys(server)).toEqual([
    [68, 100, true], [68, 0, false],
    [16, 0, true], [65, 65, true], [65, 0, false], [16, 0, false],
    [96, 0, true], [96, 0, false],
  ]);
  await expect(page.getByRole('dialog', { name: 'Help' })).toBeHidden();
  await page.keyboard.down('Control');
  await page.keyboard.down('Alt');
  await page.keyboard.up('Alt');
  await page.keyboard.up('Control');
  await expect(page.getByText('Click the screen to type')).toBeVisible();
  await expect.poll(() => sentKeys(server).slice(-2)).toEqual([[17, 0, true], [17, 0, false]]);
  await page.keyboard.press('F1');
  await expect(page.getByRole('dialog', { name: 'Help' })).toBeVisible();
});

test('pasted text is typed', async ({ page }) => {
  const server = await open(page, '#computer/screen');
  await page.locator('.tern-space canvas').click();
  await page.locator('.tern-keys').evaluate((element) => {
    const data = new DataTransfer();
    data.setData('text/plain', 'dir\r\ncls\n');
    element.dispatchEvent(new ClipboardEvent('paste', { clipboardData: data, bubbles: true, cancelable: true }));
  });
  await expect.poll(() => server.sent.filter((message) => message.t === 'text')).toEqual([{ t: 'text', text: 'dir\rcls\r' }]);
});

test('Shift and drag copies a rectangle without disturbing the machine', async ({ page, context }) => {
  await context.grantPermissions(['clipboard-read', 'clipboard-write']);
  const server = await open(page, '#computer/screen');
  const box = await pictureBox(page);
  const cell = (column: number, row: number): [number, number] => [box.x + ((column * 9 + 4 + 3) / 726) * box.width, box.y + ((row * 16 + 8 + 3) / 406) * box.height];
  await page.keyboard.down('Shift');
  await page.mouse.move(...cell(0, 5));
  await page.mouse.down();
  await page.mouse.move(...cell(9, 7));
  await page.mouse.up();
  await page.keyboard.up('Shift');
  await expect(page.getByText('Copied 3 lines.')).toBeVisible();
  // Windows turns line ends into CR LF on the clipboard.
  expect((await page.evaluate(() => navigator.clipboard.readText())).replaceAll('\r', '')).toBe('HELLO    C\nQUEENS   C\nSORTING  E');
  expect(server.sent.filter((message) => message.t === 'mouse' && message.buttons !== 0)).toEqual([]);
});

test('the mouse is reported in cells and pixels', async ({ page }) => {
  const server = await open(page, '#computer/screen');
  const box = await pictureBox(page);
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
  await page.mouse.down({ button: 'right' });
  await page.mouse.up({ button: 'right' });
  const mouse = () => server.sent.filter((message) => message.t === 'mouse');
  await expect.poll(() => mouse().find((message) => message.buttons === 3)).toMatchObject({ col: 40, row: 12, px: 121, py: 81 });
  await expect.poll(() => mouse().at(-1)).toMatchObject({ buttons: 0 });
});

test('run controls, clock and hardware talk to the server', async ({ page }) => {
  const server = await open(page);
  await page.getByRole('button', { name: 'Pause' }).click();
  await page.getByRole('button', { name: 'Step', exact: true }).click();
  await page.getByRole('button', { name: 'What one step is' }).click();
  await page.getByRole('menuitemradio', { name: /Clock cycle/ }).click();
  await page.keyboard.press('F9');
  await page.getByRole('slider', { name: 'Clock' }).focus();
  await page.keyboard.press('End');
  await page.getByRole('button', { name: 'Hardware' }).click();
  await page.getByRole('switch', { name: 'Pipeline' }).click();
  await page.getByRole('radio', { name: /Every gate/ }).click();
  await page.getByRole('radio', { name: /Video: every gate/ }).click();
  const kinds = ['pause', 'step', 'clock', 'features', 'engine'];
  await expect.poll(() => server.sent.filter((message) => kinds.includes(message.t))).toEqual([
    { t: 'pause' },
    { t: 'step', unit: 'instruction' },
    { t: 'step', unit: 'cycle' },
    { t: 'step', unit: 'cycle' },
    { t: 'clock', hz: 0 },
    { t: 'features', features: expect.objectContaining({ pipeline: false, forwarding: true }) },
    { t: 'engine', mode: 'gates' },
    { t: 'features', features: expect.objectContaining({ everyGate: true, forwarding: true }) },
  ]);
});

test('the depth rail shows eight live lines and opens their levels', async ({ page }) => {
  await open(page, '#computer/screen,explorer');
  const rail = page.getByRole('navigation', { name: /Depth/ });
  await expect(rail.getByRole('button', { name: /conduct:/ })).toBeVisible();
  const names = await rail.getByRole('button', { name: /: / }).evaluateAll((bands) => bands.map((band) => band.getAttribute('aria-label')));
  expect(names).toEqual([
    'Screen: EDIT.EXE on console 1',
    'C: count = count + 1; hello.c 12',
    'Assembly: ADD   A, 1 main+14',
    'Machine: register A = 42, last result positive, carry none',
    'Board: CPU reads 81 from RAM',
    'CPU: Execute: 41 + 1 = 42',
    'Gates: fa0, SUM gate, in Execute, ALU, adder: a +, b - gives out 0',
    'Transistors: 7 of 22 conduct: 7 pass +, 0 pass 0, 0 pass -',
  ]);
  await rail.getByRole('button', { name: /^Machine/ }).click();
  await expect(page).toHaveURL(/#computer\/screen,machine$/);
  await expect(rail.getByRole('button', { name: /^Machine/ })).toHaveAttribute('aria-current', 'true');
  await page.keyboard.press('Alt+8');
  await expect(page).toHaveURL(/#computer\/screen,explorer$/);
  await expect(rail.getByRole('button', { name: /^Transistors/ })).toHaveAttribute('aria-current', 'true');
});

test('a lost connection is said plainly and heals by itself', async ({ page }) => {
  const server = await open(page);
  await page.unrouteAll({ behavior: 'ignoreErrors' });
  server.disconnect();
  await expect(page.locator('.honest')).toContainText('No connection to the simulator');
  await expect(page.getByRole('button', { name: 'Pause' })).toBeDisabled();
  await expect(page.locator('.honest')).toContainText('TernDOS runs at 5 MHz', { timeout: 10_000 });
});

const sentMessages = (server: Server, kind: string) => server.sent.filter((message) => message.t === kind);

test('nothing stays pressed when the keyboard goes elsewhere or the page closes', async ({ page }) => {
  const server = await open(page, '#computer/screen');
  await page.locator('.tern-space canvas').click();
  await page.keyboard.down('Control');
  await page.keyboard.down('a');
  await page.locator('.honest').click();
  await expect.poll(() => sentKeys(server)).toEqual([[17, 0, true], [65, 97, true], [17, 0, false], [65, 0, false]]);
  await page.keyboard.up('a');
  await page.keyboard.up('Control');
  await page.locator('.tern-space canvas').click();
  await page.keyboard.down('Shift');
  await page.evaluate(() => window.dispatchEvent(new PageTransitionEvent('pagehide')));
  await expect.poll(() => sentKeys(server).slice(4)).toEqual([[16, 0, true], [16, 0, false]]);
});

test('AltGr characters arrive without Ctrl and Alt', async ({ page }) => {
  const server = await open(page, '#computer/screen');
  await page.locator('.tern-space canvas').click();
  await page.locator('.tern-keys').evaluate((element) => {
    const key = (type: string, code: string, name: string, more: KeyboardEventInit) => element.dispatchEvent(new KeyboardEvent(type, { code, key: name, bubbles: true, cancelable: true, ...more }));
    const graph = { ctrlKey: true, altKey: true, modifierAltGraph: true };
    key('keydown', 'ControlLeft', 'Control', { ctrlKey: true });
    key('keydown', 'AltRight', 'AltGraph', graph);
    key('keydown', 'KeyE', '€', graph);
    key('keyup', 'KeyE', '€', graph);
    key('keyup', 'ControlLeft', 'Control', { altKey: true, modifierAltGraph: true });
    key('keyup', 'AltRight', 'AltGraph', {});
  });
  await expect.poll(() => sentMessages(server, 'key').map((message) => [message.code, message.char, message.down, message.ctrl, message.alt])).toEqual([
    [17, 0, true, true, false], [17, 0, false, false, false], [69, 0x20ac, true, false, false], [69, 0, false, false, false],
  ]);
  await expect(page.locator('.tern-keys')).toBeFocused();
});

test('finished text of an input method is typed once', async ({ page }) => {
  const server = await open(page, '#computer/screen');
  await page.locator('.tern-space canvas').click();
  const session = await page.context().newCDPSession(page);
  await session.send('Input.imeSetComposition', { text: '´', selectionStart: 1, selectionEnd: 1 });
  await session.send('Input.insertText', { text: 'é' });
  await expect.poll(() => sentMessages(server, 'text')).toEqual([{ t: 'text', text: 'é' }]);
  await expect(page.locator('.tern-keys')).toHaveValue('');
});

test('a broken-off drag does not take the mouse away for good', async ({ page }) => {
  const server = await open(page, '#computer/screen');
  const box = await pictureBox(page);
  await page.keyboard.down('Shift');
  await page.mouse.move(box.x + 100, box.y + 100);
  await page.mouse.down();
  await page.mouse.move(box.x + 200, box.y + 200);
  await page.locator('.tern-space canvas').dispatchEvent('pointercancel', { buttons: 0 });
  await expect(page.locator('.tern-mark')).toBeHidden();
  await page.mouse.up();
  await page.keyboard.up('Shift');
  const before = sentMessages(server, 'mouse').length;
  await page.mouse.move(box.x + 300, box.y + 150);
  await expect.poll(() => sentMessages(server, 'mouse').length).toBeGreaterThan(before);
});

test('the keyboard reaches the screen with one stop, and a level with its number', async ({ page }) => {
  await open(page, '#computer/code');
  await page.keyboard.press('Tab');
  await expect(page.getByRole('button', { name: 'Go to the TernDOS screen' })).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page.locator('.tern-keys')).toBeFocused();
  await page.keyboard.press('Control+Alt+Shift');
  await expect(page.locator('.tern-keys')).not.toBeFocused();
  await page.keyboard.press('Alt+4');
  await expect(page).toHaveURL(/machine$/);
  await expect(page.locator('.pane[data-view="machine"] .pane-body :focus')).toHaveCount(1);
});

test('the rail and the screen claim nothing while the power is off', async ({ page }) => {
  const server = await open(page, '#computer/screen');
  const rail = page.getByRole('navigation', { name: /Depth/ });
  await expect(rail.getByRole('button', { name: /conduct:/ })).toBeVisible();
  server.setStatus({ powered: false, running: false, stop: { kind: 'poweroff', text: 'The system is being prepared.' } });
  await expect(rail.getByRole('button', { name: 'Transistors: No power' })).toBeVisible();
  await expect(rail.getByRole('button', { name: 'Machine: No power' })).toBeVisible();
  await expect(page.locator('.tern-off')).toContainText('The system is being prepared.');
  await expect(page.locator('.honest')).toHaveText('The system is being prepared.');
});

test('three panes stay readable in a medium window', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 800 });
  await open(page, '#computer/code,machine,screen');
  await expect.poll(async () => (await page.locator('.tern-space canvas').boundingBox())?.width ?? 0).toBeGreaterThan(500);
  await page.setViewportSize({ width: 1800, height: 900 });
  await expect.poll(async () => (await page.locator('.pane').evaluateAll((panes) => new Set(panes.map((pane) => pane.getBoundingClientRect().top)).size))).toBe(1);
});

test('slowing the clock down for a look has a way back', async ({ page }) => {
  const server = await open(page, '#computer/screen');
  await page.getByRole('button', { name: 'Help', exact: true }).click();
  await page.getByRole('button', { name: 'Show the three first things to try' }).click();
  await page.getByRole('button', { name: 'Set 10 Hz' }).click();
  await page.getByRole('button', { name: 'Back to 5 MHz' }).click();
  await expect.poll(() => sentMessages(server, 'clock')).toEqual([{ t: 'clock', hz: 10 }, { t: 'clock', hz: 5_000_000 }]);
});

test.describe('on a dense display', () => {
  test.use({ deviceScaleFactor: 1.5 });
  test('the picture fills its pane and stands in the middle', async ({ page }) => {
    await open(page, '#computer/screen');
    const box = await pictureBox(page);
    const space = await page.locator('.tern-space').boundingBox();
    expect(Math.abs(box.x + box.width / 2 - ((space?.x ?? 0) + (space?.width ?? 0) / 2))).toBeLessThan(1.5);
    const pixels = await page.locator('.tern-space canvas').evaluate((canvas: HTMLCanvasElement) => canvas.width / canvas.getBoundingClientRect().width);
    expect(pixels).toBeCloseTo(1.5, 2);
  });
});

test('the header fits into every width, just above and below each step of its layout too', async ({ page }) => {
  await open(page, '#computer/screen');
  const wide: string[] = [];
  for (const width of [360, 621, 900, 1121, 1221, 1300, 1301, 1400, 1461, 1530, 1531, 1600, 1920]) {
    await page.setViewportSize({ width, height: 900 });
    const needed = await page.evaluate(() => document.documentElement.scrollWidth);
    if (needed > width) {
      wide.push(`${needed} pixels in a window of ${width}`);
    }
  }
  expect(wide).toEqual([]);
});
