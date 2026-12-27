import { expect, test } from '@playwright/test';
import { mockServer } from './mock.mjs';

test('drive C can be kept as a file, and comes back only after a question', async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('ternarysim.consent', JSON.stringify({ version: 1, decidedAt: new Date().toISOString(), categories: { diagnostics: false, advertising: false } }));
    localStorage.setItem('ternarysim.settings', JSON.stringify({ welcomed: true }));
  });
  await mockServer(page, {});
  const sent: (number | undefined)[] = [];
  await page.route('**/api/files**', (route) => route.fulfill({ json: [] }));
  await page.route('**/api/drive', async (route) => {
    sent.push(route.request().postDataBuffer()?.length);
    await route.fulfill(sent.length === 1 ? { status: 400, json: { error: 'This is not a backup of drive C.' } } : { json: { kept: 'drive-c-replaced-1.tfs' } });
  });
  await page.goto('/#files');
  const drive = page.getByRole('region', { name: 'Drive C' });
  // A download does not come through page.route, so the server's own tests look at the file.
  await expect(drive.getByRole('link', { name: 'Back up' })).toHaveAttribute('href', '/api/drive');

  const choose = async () => {
    const chooser = page.waitForEvent('filechooser');
    await drive.getByRole('button', { name: 'Restore' }).click();
    await (await chooser).setFiles({ name: 'old.tfs', mimeType: 'application/octet-stream', buffer: Buffer.from('disk') });
  };
  const question = page.getByRole('dialog', { name: 'Restore drive C?' });
  await choose();
  await expect(question).toContainText('old.tfs');
  await question.getByRole('button', { name: 'Close' }).click();
  await expect(question).toBeHidden();
  expect(sent).toEqual([]);

  await choose();
  await question.getByRole('button', { name: 'Restore' }).click();
  await expect(page.getByText('This is not a backup of drive C.')).toBeVisible();
  await choose();
  await question.getByRole('button', { name: 'Restore' }).click();
  await expect(page.getByText('drive-c-replaced-1.tfs')).toBeVisible();
  expect(sent).toEqual([4, 4]);
});

test('files come and go as text, as bytes and as .TRB', async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('ternarysim.consent', JSON.stringify({ version: 1, decidedAt: new Date().toISOString(), categories: { diagnostics: false, advertising: false } }));
    localStorage.setItem('ternarysim.settings', JSON.stringify({ welcomed: true }));
  });
  await mockServer(page, { powered: false });
  const put: string[] = [];
  await page.route('**/api/files**', (route) => {
    const path = new URL(route.request().url()).searchParams.get('path');
    return route.fulfill({ json: path === 'C:\\' ? [{ name: 'A.DAT', path: 'C:\\A.DAT', directory: false, size: 3, modified: '2026-12-25T10:00:00', readOnly: false }] : [] });
  });
  await page.route('**/api/file?**', (route) => {
    const query = new URL(route.request().url()).searchParams;
    if (route.request().method() === 'PUT') {
      put.push(`${query.get('path')} ${query.get('form')}`);
      return route.fulfill({ status: 204 });
    }
    return query.get('form') === 'bytes'
      ? route.fulfill({ status: 422, json: { error: 'Tryte 0 is -1, and a byte is 0 to 255.' } })
      : route.fulfill({ body: 'x', headers: { 'X-File-Form': 'trits' } });
  });
  await page.goto('/#files');
  const drive = page.getByRole('region', { name: 'Drive C' });
  await drive.getByRole('option', { name: /A\.DAT/ }).click();

  await drive.getByRole('button', { name: 'Download as' }).click();
  await page.getByRole('menuitem', { name: 'As bytes' }).click();
  await expect(page.getByText('Tryte 0 is -1')).toBeVisible();
  await drive.getByRole('button', { name: 'Download as' }).click();
  const coming = page.waitForEvent('download');
  await page.getByRole('menuitem', { name: 'As .TRB' }).click();
  expect((await coming).suggestedFilename()).toBe('A.DAT.TRB');

  await drive.getByRole('button', { name: 'Copy to H' }).click();
  await expect(page.getByText('It is on drive H as A.DAT.TRB')).toBeVisible();

  const choosing = page.waitForEvent('filechooser');
  await drive.getByRole('button', { name: 'Upload as' }).click();
  await page.getByRole('menuitem', { name: 'As text' }).click();
  await (await choosing).setFiles({ name: 'B.BIN', mimeType: 'application/octet-stream', buffer: Buffer.from('b') });
  await expect.poll(() => put.length).toBe(2);
  const again = page.waitForEvent('filechooser');
  await drive.getByRole('button', { name: 'Upload', exact: true }).click();
  await (await again).setFiles({ name: 'C.TRB', mimeType: 'application/octet-stream', buffer: Buffer.from('c') });
  await expect.poll(() => put).toEqual(['H:\\A.DAT.TRB null', 'C:\\B.BIN text', 'C:\\C trits']);
});

test('a question for a name can be answered by typing at once, and a question without a field begins at its cross', async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('ternarysim.consent', JSON.stringify({ version: 1, decidedAt: new Date().toISOString(), categories: { diagnostics: false, advertising: false } }));
    localStorage.setItem('ternarysim.settings', JSON.stringify({ welcomed: true }));
  });
  await mockServer(page, { powered: false });
  await page.route('**/api/files**', (route) => route.fulfill({ json: [] }));
  await page.goto('/#files');
  await page.getByRole('region', { name: 'Drive C' }).getByRole('button', { name: 'New text file', exact: true }).click();
  const question = page.getByRole('dialog', { name: 'New text file' });
  await expect(question.getByRole('textbox')).toBeFocused();
  await page.keyboard.type('NOTES.TXT');
  await expect(question.getByRole('textbox')).toHaveValue('NOTES.TXT');
  await page.keyboard.press('Escape');
  await expect(question).toBeHidden();

  await page.getByRole('button', { name: 'Help and shortcuts' }).click();
  await expect(page.getByRole('dialog').getByRole('button', { name: 'Close' })).toBeFocused();
});
