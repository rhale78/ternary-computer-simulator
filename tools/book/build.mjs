// Makes the readable book:  node tools/book/build.mjs [folder] [--teacher] [--strict]
//   folder     where it goes; without one: web/dist/book, and teacher-keys/html with --teacher
//   --teacher  with the answer keys from teacher-keys/, for a teacher's own computer
//   --strict   complaints about the texts count as a failure
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { Refusal } from './refusal.mjs';
import { buildBook } from './site.mjs';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
const known = new Set(['--teacher', '--strict']);
const options = process.argv.slice(2).filter((one) => one.startsWith('-'));
const [folder, ...more] = process.argv.slice(2).filter((one) => !one.startsWith('-'));
const teacher = options.includes('--teacher');
if (more.length > 0 || options.some((one) => !known.has(one))) {
  console.error('Usage: node tools/book/build.mjs [folder] [--teacher] [--strict]');
  process.exit(2);
}
try {
  const out = folder ? resolve(folder) : join(root, teacher ? 'teacher-keys/html' : 'web/dist/book');
  const { pages, complaints, fonts } = buildBook({ root, out, teacher });
  complaints.forEach((one) => console.warn(one));
  if (!fonts) {
    console.warn('The fonts are missing, so the book uses those of the computer. "npm ci" in web/ brings them.');
  }
  console.log(`${pages} pages, ${complaints.length} complaints: ${join(out, 'index.html')}`);
  process.exitCode = options.includes('--strict') && complaints.length > 0 ? 1 : 0;
} catch (error) {
  if (!(error instanceof Refusal)) {
    throw error;
  }
  console.error(`The book is not made. ${error.message}`);
  process.exitCode = 1;
}
