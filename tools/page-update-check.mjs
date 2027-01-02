// Moves a used drive C from one release to another, as the page without a server does when a visitor comes back after an update, and starts it. In Node, no browser.
//
//   dotnet publish src/TernarySim.Web -c Release -p:Aot=false --artifacts-path artifacts/page-work/quick
//   git archive <old release> os | tar x -C <folder>        and   tern build <folder>/os -o <folder>/system
//   node tools/page-update-check.mjs artifacts/page-work/quick/publish/TernarySim.Web/release/wwwroot artifacts/page-work/machine <folder>/system
//
// It writes a file and changes one of the system in the old release, moves the drive, starts the new release, looks for both, and adds the symbols late.
import assert from 'node:assert/strict';
import { pathToFileURL } from 'node:url'; import path from 'node:path'; import fs from 'node:fs'; import { gunzipSync } from 'node:zlib';
const [F, NEW, OLD] = process.argv.slice(2).map((p) => path.resolve(p));
const { dotnet } = await import(pathToFileURL(path.join(F, '_framework/dotnet.js')).href);
const { getAssemblyExports, getConfig } = await dotnet.create();
const m = (await getAssemblyExports(getConfig().mainAssemblyName)).TernarySim.Web.Program;
const f = (n) => new Uint8Array(gunzipSync(fs.readFileSync(path.join(NEW, n + '.bin'))));
const o = (n) => new Uint8Array(fs.readFileSync(path.join(OLD, n)));
const text = (b) => Buffer.from(b).toString(); const t0 = Date.now(); const say = (...a) => console.log(((Date.now() - t0) / 1000).toFixed(1), ...a);
const nap = () => new Promise((r) => setImmediate(r));
const spin = async (ms) => { const end = Date.now() + ms; while (Date.now() < end) { m.Tick(); m.TakeEvents(); await nap(); } };
const ask = async (method, address, body = '') => { let answer; m.Ask(method, address, body).then((a) => (answer = JSON.parse(a))); while (!answer) { m.Tick(); await nap(); } return answer; };
const names = async () => (await ask('GET', '/images')).body.map((i) => `${i.name ?? i.path}:${i.functions?.length ?? i.functions ?? i.symbols ?? '?'}`);
const until = async (what, ms) => { const end = Date.now() + ms; while (Date.now() < end) { if (await what()) return true; await spin(300); } return false; };
const up = () => until(async () => (await names()).some((n) => n.startsWith('COMMAND')), 25000);
const type = (line) => m.Receive(JSON.stringify({ t: 'text', text: line + '\n' }));
const read = async (p) => (await ask('GET', '/file?path=' + encodeURIComponent(p))).body?.text?.trim().slice(0, 40);
m.Create(); m.Start(o('rom.trytes'), o('disk.tfs'), new Uint8Array(), text(o('kernel.sym')), text(o('rom.sym'))); m.Receive('{"t":"clock","hz":0}');
assert.ok(await up()); say('the old system runs'); await spin(1500);
type('ECHO from before > C:\\MINE.TXT'); type('ECHO my own > C:\\SAMPLES\\HELLO.C');
assert.ok(await until(async () => (await read('C:\\MINE.TXT')) === 'from before' && (await read('C:\\SAMPLES\\HELLO.C')) === 'my own', 12000)); await spin(3000);
const parts = []; for (let w = m.TakeWritten(); w.length; w = m.TakeWritten()) parts.push(w.slice()); const written = new Uint8Array(Buffer.concat(parts));
say('sectors', written.length / 1462);
const disk = f('disk'); const renewed = m.Renew(disk, o('disk.tfs'), written).slice(); say('moved', renewed.length / 1462, 'kept:', m.KeptFiles().join(' '), 'current:', m.IsCurrent(disk, renewed));
m.Create(); m.Start(f('rom'), disk, renewed, text(f('kernel')), text(f('romSymbols'))); m.Receive('{"t":"clock","hz":0}');
assert.ok(await up()); assert.deepEqual([await read('C:\\MINE.TXT'), await read('C:\\SAMPLES\\HELLO.C')], ['from before', 'my own']); say('the new system runs, and the files are there');
await spin(9000); say('no symbols yet', (await names()).join(' '));
m.AddSymbols(f('symbols')); await spin(2500); say('symbols came late', (await names()).join(' '));
assert.ok(!(await names()).some((n) => n.startsWith('COMMAND:0')), 'no names from symbols that came late');
type('ECHO still works > C:\\NEW.TXT'); assert.ok(await until(async () => (await read('C:\\NEW.TXT')) === 'still works', 8000)); say('and it writes'); process.exit(0);
