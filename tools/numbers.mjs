// The numbers in the texts: how large the board is, and how long something takes.
//
//   tern bench --sizes --texts docs/numbers.json    counts the circuits again
//   node tools/numbers.mjs                          writes the present numbers into all texts
//   node tools/numbers.mjs --check                  changes nothing, and fails when a text is out of date
//   node tools/numbers.mjs --find                   shows numbers from the file that stand in a text without a name
//
// In a text, the name of a number stands behind it in a comment:   17,349<!--=board.gates--> gates
// Nobody sees the comment, neither on GitHub nor in the book. What stands before it is replaced: digits with points and commas.
// docs/numbers.json has the numbers: "counted" comes from the program above, "measured" is kept by hand, each with what measures it.
import { execFileSync } from 'node:child_process';
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const TAG = /(\d[\d,.]*\d|\d)<!--=([^\s>]*?)-->/g;
const LONE = /<!--=([^>]*)-->/g;

/** name -> text, of both halves of the file */
export function numbersOf(json) {
  const names = new Map(Object.entries(json.counted ?? {}));
  for (const [name, { value }] of Object.entries(json.measured ?? {})) {
    if (names.has(name)) {
      throw new Error(`${name} is counted and measured`);
    }
    names.set(name, value);
  }
  return names;
}

/** The text with the present numbers. complain(line, what) hears of names that nobody knows and of comments without a number. */
export function update(text, numbers, complain = () => {}) {
  return text
    .split('\n')
    .map((line, i) => {
      let good = 0;
      const now = line.replace(TAG, (_, old, name) => {
        good++;
        if (!numbers.has(name)) {
          complain(i + 1, `there is no number with the name ${name}`);
          return `${old}<!--=${name}-->`;
        }
        return `${numbers.get(name)}<!--=${name}-->`;
      });
      if ([...line.matchAll(LONE)].length !== good) {
        complain(i + 1, 'a name stands behind something that is no number');
      }
      return now;
    })
    .join('\n');
}

/** Where a number of the file stands without a name, outside of code. Only such with a comma or a point: 27 may mean anything. */
export function find(text, numbers) {
  const names = new Map();
  for (const [name, value] of numbers) {
    if (/[,.]/.test(value)) {
      names.set(value, [...(names.get(value) ?? []), name]);
    }
  }
  const found = [];
  let inCode = false;
  text.split('\n').forEach((line, i) => {
    if (/^\s*```/.test(line)) {
      inCode = !inCode;
    } else if (!inCode) {
      for (const match of line.replace(/`[^`]*`/g, (code) => ' '.repeat(code.length)).matchAll(/(?<![\d,.])\d{1,3}(?:,\d{3})+(?![\d,]*\d)|(?<![\d,.])\d+\.\d+(?![\d.]*\d)/g)) {
        if (names.has(match[0]) && !line.slice(match.index + match[0].length).startsWith('<!--=')) {
          found.push({ line: i + 1, at: match.index, number: match[0], names: names.get(match[0]) });
        }
      }
    }
  });
  return found;
}

/** All texts of the repository, and the keys for teachers where this computer has them. */
function texts(root) {
  const files = execFileSync('git', ['ls-files', '--cached', '--others', '--exclude-standard', '*.md'], { cwd: root, encoding: 'utf8' }).split('\n').filter(Boolean);
  const keys = join(root, 'teacher-keys');
  const below = (folder) =>
    readdirSync(folder, { withFileTypes: true }).flatMap((entry) => (entry.isDirectory() ? below(join(folder, entry.name)) : entry.name.endsWith('.md') ? [join(folder, entry.name)] : []));
  return [...files.map((file) => join(root, file)), ...(existsSync(keys) ? below(keys) : [])];
}

function main(args) {
  const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
  const numbers = numbersOf(JSON.parse(readFileSync(join(root, 'docs/numbers.json'), 'utf8')));
  let changed = 0;
  let problems = 0;
  let names = 0;
  for (const file of texts(root)) {
    const old = readFileSync(file, 'utf8');
    if (args[0] === '--find') {
      for (const { line, number, names: possible } of find(old, numbers)) {
        console.log(`${file.slice(root.length + 1)}:${line}: ${number}  ${possible.join(' ')}`);
      }
      continue;
    }
    names += [...old.matchAll(TAG)].length;
    const now = update(old, numbers, (line, what) => {
      problems++;
      console.error(`${file.slice(root.length + 1)}:${line}: ${what}`);
    });
    if (now !== old) {
      changed++;
      console.log(`${file.slice(root.length + 1)}${args[0] === '--check' ? ' is out of date' : ''}`);
      if (args[0] !== '--check') {
        writeFileSync(file, now);
      }
    }
  }
  if (args[0] !== '--find') {
    console.log(`${names} numbers with a name, ${changed} text${changed === 1 ? '' : 's'} ${args[0] === '--check' ? 'out of date' : 'changed'}, ${problems} problem${problems === 1 ? '' : 's'}`);
  }
  return problems > 0 || (args[0] === '--check' && changed > 0) ? 1 : 0;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  process.exitCode = main(process.argv.slice(2));
}
