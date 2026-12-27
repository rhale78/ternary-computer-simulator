// The one place that writes files: only into a folder that is empty or holds a book, and only when the whole book is made.
import { existsSync, mkdirSync, readdirSync, rmdirSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve, sep } from 'node:path';
import { isPlainName, shown } from './addresses.mjs';
import { Refusal } from './refusal.mjs';

/** Without large and small letters: on Windows they are the same folder, and elsewhere this only refuses more. */
const isInside = (folder, path) => `${path}${sep}`.toLowerCase().startsWith(`${folder}${sep}`.toLowerCase());
const KNOWN = /\.(html|svg|png|gif|jpe?g|js|css|woff2)$/i;

export function checkFolder(root, out, teacher) {
  if (teacher && isInside(resolve(root), out) && !isInside(join(resolve(root), 'teacher-keys'), out)) {
    throw new Refusal('the book for teachers may not be written inside of the repository, except into teacher-keys/, which git leaves out');
  }
  if (existsSync(out) && readdirSync(out).length > 0 && !existsSync(join(out, 'theme', 'index.js'))) {
    throw new Refusal(`${out} has something in it that is not a book; choose an empty folder`);
  }
}

/** @param {Map<string, string | Buffer>} files */
export function write(out, files) {
  for (const name of files.keys()) {
    if (!name.split('/').every(isPlainName) || !KNOWN.test(name)) {
      throw new Refusal(`${shown(name)} is no name for a file of the book`);
    }
  }
  const paths = new Map([...files].map(([name, content]) => [join(out, ...name.split('/')), content]));
  mkdirSync(out, { recursive: true });
  clear(out, paths);
  for (const [path, content] of paths) {
    mkdirSync(dirname(path), { recursive: true });
    writeFileSync(path, content);
  }
}

/** Takes away what an older book had and this one has not. */
function clear(folder, wanted) {
  for (const one of readdirSync(folder, { withFileTypes: true })) {
    const path = join(folder, one.name);
    if (one.isDirectory()) {
      clear(path, wanted);
      if (readdirSync(path).length === 0) {
        rmdirSync(path);
      }
    } else if (!one.isFile()) {
      throw new Refusal(`${path} is a link of the file system; the book is not written there`);
    } else if (!wanted.has(path)) {
      rmSync(path);
    }
  }
}
