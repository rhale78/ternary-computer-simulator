// Makes a TernarySim that only has to be unpacked and started: no .NET SDK, no Node.js, no build.
//   node tools/package.mjs <new folder> [win-x64|linux-x64] ...
// writes <new folder>/TernarySim-<system>/ and packs it (.zip for Windows, .tar.gz for Linux). Needs what a normal build needs, and
// once the Internet for the .NET runtime of each system. It installs nothing and publishes nothing.
import { execFileSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
export const systems = ['win-x64', 'linux-x64'];

/** What the user starts, by name. Everything else on the command line goes on to the server: --port 5200, --network, --no-internet. */
export function launcher(system) {
  return system.startsWith('win')
    ? { name: 'start.cmd', text: ['@echo off', 'rem Starts TernarySim and opens it in the browser. Close this window to stop it.', 'set "here=%~dp0"',
      '"%here%app\\TernarySim.Server.exe" --data "%here%data" --os "%here%os" --web "%here%web" %*', 'if errorlevel 1 pause', ''].join('\r\n') }
    : { name: 'start.sh', text: ['#!/bin/sh', '# Starts TernarySim and opens it in the browser. Ctrl+C stops it.', 'here="$(cd "$(dirname "$0")" && pwd)"', 'chmod +x "$here/app/TernarySim.Server"',
      'exec "$here/app/TernarySim.Server" --data "$here/data" --os "$here/os" --web "$here/web" "$@"', ''].join('\n') };
}

export function readme(system, commit) {
  const windows = system.startsWith('win');
  const lines = [
    'TernarySim - a complete computer that counts in threes', '',
    windows ? 'Start:  double-click start.cmd' : 'Start:  sh start.sh',
    'The page opens in your browser at http://localhost:5117. Only this computer can reach it.',
    windows ? 'Windows may warn about a program that it does not know. It is not signed.' : '',
    windows ? 'Stop:   close the window with the text' : 'Stop:   Ctrl+C',
    'Remove: delete this folder. Nothing was installed.', '',
    'Your disk and your shared folder are in "data". Keep that folder when you take a newer version.', '',
    'Options, written behind the start command:',
    '  --port 5200       another port, when 5117 is taken',
    '  --no-internet     for schools: programs in the machine cannot reach the Internet',
    '  --network         others on the local network may watch, not control', '',
    'The book is at http://localhost:5117/book/ while it runs.',
    'Licences: LICENSE (program), LICENSE-DOCS.md (texts), THIRD-PARTY-NOTICES.md and the folder licences.',
    `Made from commit ${commit}.`, ''];
  return lines.filter((line, i) => line !== '' || lines[i - 1] !== '').join(windows ? '\r\n' : '\n');
}

/** The runtime of .NET goes along, so its licence has to as well. */
function runtimeLicences(system, target) {
  const cache = process.env.NUGET_PACKAGES ?? path.join(homedir(), '.nuget/packages');
  const app = JSON.parse(readFileSync(path.join(target, 'app/TernarySim.Server.runtimeconfig.json'), 'utf8')).runtimeOptions.includedFrameworks;
  mkdirSync(path.join(target, 'licences'), { recursive: true });
  for (const { name, version } of app) {
    const folder = path.join(cache, `${name.toLowerCase()}.runtime.${system}`, version);
    const files = readdirSync(folder).filter((file) => /^(licen[cs]e|third-?party-?notices)/i.test(file));
    if (!files.some((file) => /^licen[cs]e/i.test(file))) { throw new Error(`${folder} has no licence text.`); }
    for (const file of files) { cpSync(path.join(folder, file), path.join(target, 'licences', `${name}-${file}`)); }
  }
}

function run(program, args, options = {}) {
  execFileSync(program, args, { stdio: 'inherit', cwd: root, shell: program === 'npm' && process.platform === 'win32', ...options });
}

function main([out, ...wanted]) {
  const list = wanted.length > 0 ? wanted : systems;
  if (out === undefined || list.some((system) => !systems.includes(system))) { console.log(`node tools/package.mjs <new folder> [${systems.join('|')}] ...`); return 2; }
  const folder = path.resolve(out);
  if (existsSync(folder) && readdirSync(folder).length > 0) { console.log(`${folder} is not empty.`); return 1; }
  const commit = execFileSync('git', ['rev-parse', '--short', 'HEAD'], { cwd: root, encoding: 'utf8' }).trim();
  if (execFileSync('git', ['status', '--porcelain'], { cwd: root, encoding: 'utf8' }).trim() !== '') { console.log('Commit first: the package says from which commit it is.'); return 1; }
  mkdirSync(folder, { recursive: true });
  const web = path.join(folder, 'web');
  if (!existsSync(path.join(root, 'web/node_modules'))) { run('npm', ['--prefix', 'web', 'ci', '--no-fund', '--no-audit']); }
  run(process.execPath, [path.join(root, 'web/node_modules/vite/bin/vite.js'), 'build', '--outDir', web, '--emptyOutDir', '--logLevel', 'warn'], { cwd: path.join(root, 'web') });
  for (const system of list) {
    const target = path.join(folder, `TernarySim-${system}`);
    run('dotnet', ['publish', 'src/TernarySim.Server', '-c', 'Release', '-r', system, '--self-contained', 'true', '--nologo', '-v', 'q', '-p:DebugType=none',
      '--artifacts-path', path.join(folder, 'build'), '-o', path.join(target, 'app')]);
    cpSync(web, path.join(target, 'web'), { recursive: true });
    cpSync(path.join(root, 'os'), path.join(target, 'os'), { recursive: true });
    for (const file of ['LICENSE', 'LICENSE-DOCS.md', 'THIRD-PARTY-NOTICES.md']) { cpSync(path.join(root, file), path.join(target, file)); }
    runtimeLicences(system, target);
    const { name, text } = launcher(system);
    writeFileSync(path.join(target, name), text);
    writeFileSync(path.join(target, 'README.txt'), readme(system, commit));
    const pack = system.startsWith('win') ? `TernarySim-${system}.zip` : `TernarySim-${system}.tar.gz`;
    // The tar of Windows writes zip files too; the one that Git brings along does not.
    const tar = process.platform === 'win32' ? path.join(process.env.SystemRoot, 'System32/tar.exe') : 'tar';
    if (pack.endsWith('.zip') && process.platform !== 'win32') { run('zip', ['-qr', pack, `TernarySim-${system}`], { cwd: folder }); }
    else { run(tar, [pack.endsWith('.zip') ? '-acf' : '-czf', pack, `TernarySim-${system}`], { cwd: folder }); }
    console.log(path.join(folder, pack));
  }
  rmSync(path.join(folder, 'build'), { recursive: true, force: true });
  rmSync(web, { recursive: true, force: true });
  return 0;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) { process.exitCode = main(process.argv.slice(2)); }
