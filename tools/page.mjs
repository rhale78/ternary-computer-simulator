// Builds TernarySim as a page without a server: a folder of files that any web server can hand out, and nothing of it runs there.
//
//   node tools/page.mjs [--out artifacts/page] [--quick] [--only web]
//
// --quick   the machine is interpreted instead of compiled. Builds in a third of the time, and runs ten times slower: for a look, not for users.
// --only    web: only the page anew. The machine and the system stay as the last run left them.
//
// It needs the .NET SDK with the workload wasm-tools, and "npm ci" in web/. See docs/simulator/in-the-browser.md.
import { spawn } from 'node:child_process';
import { createHash } from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { gzipSync } from 'node:zlib';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const args = process.argv.slice(2);
const option = (name, fallback) => (args.includes(name) ? args[args.indexOf(name) + 1] : fallback);
const out = path.resolve(root, option('--out', 'artifacts/page'));
const only = option('--only', '');
const work = path.join(root, 'artifacts/page-work');
const machine = path.join(work, 'machine');

function run(name, command, options, more = {}) {
  const began = Date.now();
  return new Promise((resolve, reject) => {
    const child = spawn(command, options, { cwd: root, ...more, env: { ...process.env, ...more.env } });
    let text = '';
    child.stdout.on('data', (part) => (text += part));
    child.stderr.on('data', (part) => (text += part));
    child.on('error', reject);
    child.on('close', (code) => {
      console.log(`${name}: ${code === 0 ? 'done' : `failed with ${code}`} after ${Math.round((Date.now() - began) / 1000)} s`);
      return code === 0 ? resolve(text) : reject(new Error(`${name}\n${text.split('\n').filter((line) => /error|Error/.test(line)).slice(0, 20).join('\n') || text.slice(-3000)}`));
    });
  });
}

function filesIn(folder, below = '') {
  return fs.readdirSync(path.join(folder, below), { withFileTypes: true }).flatMap((entry) => {
    const name = below ? `${below}/${entry.name}` : entry.name;
    return entry.isDirectory() ? filesIn(folder, name) : [name];
  });
}

/** For each file the length of its name, the name, the length of its content, the content. PageHost.Unpack reads it. */
function archive(folder, wanted) {
  const length = (n) => {
    const bytes = Buffer.alloc(4);
    bytes.writeInt32LE(n);
    return bytes;
  };
  return Buffer.concat(
    filesIn(folder).filter(wanted).sort().flatMap((name) => {
      const [title, content] = [Buffer.from(name), fs.readFileSync(path.join(folder, name))];
      return [length(title.length), title, length(content.length), content];
    }),
  );
}

async function buildSystem() {
  const system = path.join(work, 'system');
  await run('The system', 'dotnet', ['run', '--project', 'src/TernarySim.Cli', '-c', 'Release', '--artifacts-path', path.join(work, 'tools'), '--', 'build', '-o', system]);
  const read = (name) => fs.readFileSync(path.join(system, name));
  const parts = {
    rom: read('rom.trytes'),
    disk: read('disk.tfs'),
    kernel: read('kernel.sym'),
    romSymbols: read('rom.sym'),
    sources: archive(path.join(root, 'os'), (name) => /\.(c|h|asm|tct|bas)$/i.test(name)),
    symbols: archive(system, (name) => name.startsWith('symbols/')),
  };
  fs.rmSync(machine, { recursive: true, force: true });
  fs.mkdirSync(machine, { recursive: true });
  const files = {};
  for (const [name, content] of Object.entries(parts)) {
    // Not .gz: some servers would unpack that on the way, and others not.
    const packed = gzipSync(content, { level: 9 });
    files[name] = { name: `${name}.bin`, bytes: packed.length };
    fs.writeFileSync(path.join(machine, files[name].name), packed);
  }
  const version = createHash('sha256').update(parts.rom).update(parts.disk).digest('hex').slice(0, 16);
  fs.writeFileSync(path.join(machine, 'system.json'), JSON.stringify({ version, files }, null, 1));
}

async function buildMachine() {
  const quick = args.includes('--quick');
  const place = path.join(work, quick ? 'quick' : 'compiled');
  // Names of files change with their content, so old ones would stay beside the new ones.
  fs.rmSync(path.join(place, 'publish'), { recursive: true, force: true });
  await run('The machine', 'dotnet', ['publish', 'src/TernarySim.Web', '-c', 'Release', '--nologo', '-v', 'q', `-p:Aot=${!quick}`, '--artifacts-path', place]);
  return path.join(place, 'publish/TernarySim.Web/release/wwwroot/_framework');
}

const buildWeb = () => run('The page', process.execPath, ['node_modules/vite/bin/vite.js', 'build', '--base', './', '--outDir', path.join(work, 'web'), '--emptyOutDir'], { cwd: path.join(root, 'web'), env: { VITE_IN_PAGE: '1' } });


fs.mkdirSync(work, { recursive: true });
const framework = path.join(work, 'framework.txt');
if (only !== 'web') {
  const [, place] = await Promise.all([buildSystem(), buildMachine(), buildWeb()]);
  fs.writeFileSync(framework, place);
} else {
  await buildWeb();
}
fs.rmSync(out, { recursive: true, force: true });
fs.cpSync(path.join(work, 'web'), out, { recursive: true });
fs.cpSync(machine, path.join(out, 'machine'), { recursive: true });
// The program itself is packed here, and worker.ts unpacks it: not every server packs such files on the way. Copies that the SDK has packed for servers
// that know about them stay out.
const program = fs.readFileSync(framework, 'utf8');
fs.mkdirSync(path.join(out, 'machine/_framework'), { recursive: true });
for (const name of filesIn(program).filter((name) => !/\.(br|gz)$/.test(name))) {
  const content = fs.readFileSync(path.join(program, name));
  const packs = name.endsWith('.wasm');
  fs.writeFileSync(path.join(out, 'machine/_framework', packs ? `${name}.bin` : name), packs ? gzipSync(content, { level: 9 }) : content);
}
// GitHub Pages leaves out folders that begin with a line unless it finds this.
fs.writeFileSync(path.join(out, '.nojekyll'), '');
const first = filesIn(path.join(out, 'machine')).filter((name) => !/symbols|sources/.test(name)).reduce((sum, name) => sum + fs.statSync(path.join(out, 'machine', name)).size, 0);
console.log(`The first visit loads ${(first / 1e6).toFixed(1)} MB before the machine starts`);
const size = filesIn(out).reduce((sum, name) => sum + fs.statSync(path.join(out, name)).size, 0);
console.log(`${out}: ${filesIn(out).length} files, ${(size / 1e6).toFixed(1)} MB`);
