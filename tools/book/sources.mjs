// The one place that opens files. A source of the book lies below docs/, with a plain name and a known ending, and is
// really there: no link of the file system leads anywhere else. What only teachers may see is opened for them alone.
import { lstatSync, readFileSync, readdirSync, realpathSync } from 'node:fs';
import { dirname, join, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { isPlainName, shown } from './addresses.mjs';
import { Missing, Refusal } from './refusal.mjs';

const KNOWN = /\.(md|svg|png|gif|jpe?g|bas|c|h|asm|tct|py|bat|txt|csv)$/i;
const TEACHERS = 'teacher-keys';
export const isForTeachers = (name) => name.split('/')[0].toLowerCase() === TEACHERS;

const real = realpathSync.native;
const isThere = (path) => lstatSync(path, { throwIfNoEntry: false }) !== undefined;

export class Sources {
  #root;
  #folders;
  #opened = new Set();

  constructor(root, { teacher = false } = {}) {
    this.#root = real(resolve(root));
    this.#folders = teacher ? ['docs', TEACHERS] : ['docs'];
  }

  /** The path of a name like "docs/book/README.md", when it is what it says. */
  #path(name) {
    const parts = typeof name === 'string' ? name.split('/') : [''];
    if (!parts.every(isPlainName)) {
      throw new Refusal(`${shown(name)}: files and folders may have only a to z, A to Z, digits, "-", "_" and "." in their names, and no "." at the ends`);
    }
    const path = join(this.#root, ...parts);
    if (!isThere(path)) {
      throw new Missing(`${name} is not there`);
    }
    const found = real(path);
    if (found.toLowerCase() === path.toLowerCase() && found !== path) {
      throw new Missing(`${name} is not there; large and small letters count`);
    }
    if (found !== path) {
      throw new Refusal(`${name} is a link of the file system; the book does not follow any`);
    }
    return path;
  }

  /** 'file' or 'folder', for anything in the repository. It is not opened. */
  kind(name) {
    return lstatSync(this.#path(name)).isDirectory() ? 'folder' : 'file';
  }

  read(name) {
    const path = this.#path(name);
    if (!this.#folders.includes(name.split('/')[0]) || !KNOWN.test(name) || !lstatSync(path).isFile()) {
      throw new Refusal(`${name} is no source of the book`);
    }
    this.#opened.add(path);
    return readFileSync(path);
  }

  text(name) {
    try {
      return new TextDecoder('utf-8', { fatal: true }).decode(this.read(name)).replace(/\r\n?/g, '\n');
    } catch (error) {
      throw error instanceof TypeError ? new Refusal(`${name} is not written in UTF-8`) : error;
    }
  }

  /** What lies in a folder, in a fixed order. A folder that is not there is empty. */
  list(name) {
    if (!this.#folders.includes(name.split('/')[0])) {
      throw new Refusal(`${name} is no folder of the book`);
    }
    let path;
    try {
      path = this.#path(name);
    } catch (error) {
      if (error instanceof Missing) {
        return [];
      }
      throw error;
    }
    return readdirSync(path)
      // The Finder of a Mac leaves this one everywhere.
      .filter((one) => one !== '.DS_Store')
      .sort((a, b) => (a < b ? -1 : 1))
      .map((one) => ({ name: `${name}/${one}`, folder: this.kind(`${name}/${one}`) === 'folder' }));
  }

  /** All files below a folder */
  all(name) {
    return this.list(name).flatMap((one) => (one.folder ? this.all(one.name) : [one.name]));
  }

  /** The last look before anything is written: what was opened, by its real path. */
  checkPublic() {
    const keys = join(this.#root, TEACHERS);
    const below = [keys, isThere(keys) ? real(keys) : keys].map((one) => (one + sep).toLowerCase());
    for (const path of this.#opened) {
      if (below.some((one) => real(path).toLowerCase().startsWith(one))) {
        throw new Refusal(`${path} is for teachers only and was opened for a book that everybody may read`);
      }
    }
  }
}

const THEME = join(dirname(fileURLToPath(import.meta.url)), 'theme');

/** The scripts and colours of the pages: they lie beside this program, and are part of it. */
export const themeFiles = () => readdirSync(THEME).filter((name) => /^[a-z]+\.(js|css)$/.test(name)).sort().map((name) => [name, readFileSync(join(THEME, name))]);

/** A font of the web app, or null when its packages are not installed. */
export function fontFile(root, family, name) {
  if (!isPlainName(family) || !isPlainName(name)) {
    throw new Refusal(`${shown(name)} is no font`);
  }
  const path = join(resolve(root), 'web', 'node_modules', '@fontsource-variable', family, 'files', name);
  const content = isThere(path) ? readFileSync(path) : null;
  return content?.subarray(0, 4).toString('latin1') === 'wOF2' ? content : null;
}
