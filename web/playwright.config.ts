import { defineConfig } from '@playwright/test';

/**
 * Tests the built page in a real browser against a stand-in server (e2e/mock.mjs), so they need neither the simulator
 * nor its data, and nobody's edits reload the page in the middle of a test.
 */
const port = Number(process.env['TERN_E2E_PORT'] ?? 5230);
const vite = 'npx vite';
const config = `-c tools/vite.private.config.ts --outDir ../artifacts/e2e-${port}`;

export default defineConfig({
  testDir: 'e2e',
  timeout: 30_000,
  workers: 2,
  reporter: 'list',
  use: { baseURL: `http://localhost:${port}`, channel: 'chrome', viewport: { width: 1400, height: 900 } },
  webServer: {
    command: `${vite} build ${config} --emptyOutDir --logLevel warn && ${vite} preview ${config} --port ${port} --strictPort`,
    env: { TERN_TAG: `e2e-${port}` },
    url: `http://localhost:${port}`,
    reuseExistingServer: false,
    timeout: 120_000,
  },
});
