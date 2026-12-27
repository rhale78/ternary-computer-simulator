// A second development server beside a running one: its own dependency cache, so the two never touch each other's files.
// TERN_TAG=me TERN_SERVER=http://localhost:5201 npx vite -c tools/vite.private.config.ts --port 5202 --strictPort
import { mergeConfig } from 'vite';
import base from '../vite.config.ts';

const tag = process.env['TERN_TAG'] ?? 'private';

export default mergeConfig(base, { cacheDir: `../artifacts/vite-${tag}` });
