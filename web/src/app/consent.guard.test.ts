import { expect, it } from 'vitest';

/** Looks at the source, so that nobody can walk around the consent gate by accident. */
const sources = import.meta.glob<string>(['/src/**/*.{ts,tsx,css}', '/index.html', '!/src/**/*.test.{ts,tsx}'], {
  query: '?raw',
  import: 'default',
  eager: true,
});
const files = Object.entries(sources).map(([name, text]) => ({ name: name.slice(1), text }));

/** Comments may mention anything; only code can do harm. */
const withoutComments = (text: string): string => text.replace(/\/\*[\s\S]*?\*\/|<!--[\s\S]*?-->/g, '').replace(/(^|\s)\/\/.*$/gm, '$1');
const using = (pattern: RegExp): string[] => files.filter((file) => pattern.test(withoutComments(file.text))).map((file) => file.name);

it('finds the source', () => {
  expect(files.length).toBeGreaterThan(30);
  expect(files.find((file) => file.name === 'src/design/controls.css')?.text).toContain('.key');
  expect(files.find((file) => file.name === 'index.html')?.text).toContain('main.tsx');
});

it('only the diagnostics module can post diagnostics, and only the consent gate can start it', () => {
  expect(using(/['"`/]diagnostics['"`?/]?\s*[,)]/).filter((name) => !name.startsWith('src/app/consent'))).toEqual(['src/app/diagnostics.ts']);
  expect(using(/from\s+['"][^'"]*\/diagnostics['"]|import\(['"][^'"]*\/diagnostics['"]\)/)).toEqual(['src/app/consent.ts']);
  expect(using(/sendBeacon|reportError\(|PerformanceObserver|ReportingObserver/)).toEqual([]);
});

it('the address of the reports appears in one place, also in parts or in a variable', () => {
  expect(using(/['"`/]diagnostics['"`?/]/).filter((name) => name !== 'src/app/consent.ts')).toEqual(['src/app/diagnostics.ts']);
});

it('there is no address of another host in the code at all', () => {
  expect(using(/['"`(=]\s*(https?:|wss?:)?\/\/[\w$[]/i)).toEqual([]);
});

it('finds what it looks for', () => {
  const foreign = /['"`(=]\s*(https?:|wss?:)?\/\/[\w$[]/i;
  for (const bad of ["new Image().src = 'https://t.example/p.gif'", 'const u = `//cdn.example/x.js`', '@import url(//fonts.example/a.css)', '<script src="https://x.example/a.js">']) {
    expect(withoutComments(bad)).toMatch(foreign);
  }
  expect(withoutComments("const url = '/api/diagnostics';")).toMatch(/['"`/]diagnostics['"`?/]/);
  expect(withoutComments('// see https://x.example\n/* https://y.example */ const a = 1;')).not.toMatch(foreign);
});

it('nothing is loaded from another host', () => {
  expect(using(/\b(fetch|import|importScripts|WebSocket|EventSource|Worker|open)\(\s*['"`](https?:|wss?:)?\/\//)).toEqual([]);
  expect(using(/\bfrom\s+['"](https?:)?\/\//)).toEqual([]);
  expect(using(/(\bsrc|\baction|srcSet)\s*=\s*\{?\s*['"`](https?:)?\/\//)).toEqual([]);
  expect(using(/<link[^>]+href=['"](https?:)?\/\//)).toEqual([]);
  expect(using(/(@import|url\()\s*['"]?(https?:)?\/\//)).toEqual([]);
});

it('no scripts, frames or tracking pixels are injected', () => {
  expect(using(/createElement\(\s*['"`](script|iframe|object|embed)['"`]/)).toEqual([]);
  expect(using(/<(iframe|object|embed)\b/)).toEqual([]);
  expect(using(/document\.cookie|cookieStore|caches\.open|serviceWorker/)).toEqual([]);
});

it('browser storage is used in the known places only', () => {
  const allowed = [
    'src/app/consent.ts', // the consent record itself
    'src/app/storage.ts', // settings and layout, written when the user changes them
    'src/explorer/layout/store.ts', // drawings of the circuit, so that they are not computed again: nothing about the user
  ];
  expect(using(/\b(localStorage|sessionStorage|indexedDB)\b/).filter((name) => !allowed.includes(name))).toEqual([]);
});
