import { resolve } from 'node:path';
import type { Plugin } from 'vite';
import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';

/** Where the TernarySim server runs. Set TERN_SERVER to use a private copy while developing. */
const server = process.env['TERN_SERVER'] ?? 'http://localhost:5117';

/** Puts the readable book (tools/book) beside the built app. A text that is refused stops the build; complaints are only said. */
function book(): Plugin {
  let out = '';
  return {
    name: 'tern-book',
    apply: 'build',
    configResolved(config) {
      out = resolve(config.root, config.build.outDir, 'book');
    },
    async closeBundle() {
      // Not a plain import: the config is bundled, and the generator has to stay beside its own files.
      const generator = new URL('../tools/book/site.mjs', import.meta.url).href;
      const { buildBook } = await import(generator);
      const { pages, complaints, fonts } = buildBook({ root: resolve(import.meta.dirname, '..'), out });
      complaints.forEach((one: string) => console.warn(one));
      if (!fonts) {
        throw new Error('The fonts of the book are missing; run "npm ci" in web/');
      }
      console.log(`The book: ${pages} pages, ${complaints.length} complaints about the texts`);
    },
  };
}

export default defineConfig({
  plugins: [react(), book()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': { target: server },
      '/book': { target: server },
      '/ws': { target: server.replace('http', 'ws'), ws: true },
    },
  },
  build: { target: 'es2024', chunkSizeWarningLimit: 1600 },
  test: { environment: 'node', include: ['src/**/*.test.ts', 'src/**/*.test.tsx'], css: { include: [/[?&]raw/] } },
});
