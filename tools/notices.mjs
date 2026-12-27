// Writes THIRD-PARTY-NOTICES.md from what is really used: the packages in web/package-lock.json that end up in the page, and
// the NuGet packages that lie beside the built server. Run it after a change of packages, when both are there:
//   dotnet build src/TernarySim.Server --artifacts-path artifacts/me      and      npm --prefix web ci
//   node tools/notices.mjs me            writes the file
//   node tools/notices.mjs me --check    only says whether it is up to date (exit code 1 when not)
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const tag = process.argv[2] ?? 'me';
const target = path.join(root, 'THIRD-PARTY-NOTICES.md');
const read = (file) => readFileSync(file, 'utf8').replaceAll('\r\n', '\n').trim();

/** Licences this project can live with. Another one is a reason to stop and think. */
const known = ['MIT', 'Apache-2.0', 'OFL-1.1', 'EPL-2.0 OR GPL-3.0-or-later', 'public domain'];

function webPackages() {
  const lock = JSON.parse(read(path.join(root, 'web/package-lock.json'))).packages;
  return Object.entries(lock)
    .filter(([name, one]) => name !== '' && !one.dev && !one.devOptional && !one.optional)
    .map(([name, one]) => {
      const folder = path.join(root, 'web', name);
      const file = readdirSync(folder).find((entry) => /^licen[cs]e/i.test(entry));
      if (file === undefined) { throw new Error(`${name} brings no licence text.`); }
      return { name: name.replace('node_modules/', ''), version: one.version, licence: one.license, text: read(path.join(folder, file)) };
    });
}

function serverPackages() {
  const cache = execFileSync('dotnet', ['nuget', 'locals', 'global-packages', '--list'], { encoding: 'utf8' }).replace(/^[^:]*:/, '').trim();
  const file = path.join(root, 'artifacts', tag, 'bin/TernarySim.Server/debug/TernarySim.Server.deps.json');
  if (!existsSync(file)) { throw new Error(`Build the server first: ${file} is missing.`); }
  return Object.entries(JSON.parse(read(file)).libraries).filter(([, one]) => one.type === 'package').map(([id]) => {
    const [name, version] = id.split('/');
    const folder = path.join(cache, name.toLowerCase(), version.toLowerCase());
    const spec = read(path.join(folder, `${name.toLowerCase()}.nuspec`));
    const field = (tagName) => spec.match(new RegExp(`<${tagName}[^>]*>([^<]*)</${tagName}>`))?.[1].trim();
    const named = field('license');
    // Some packages name a file instead of a licence.
    const isPublic = existsSync(path.join(folder, named)) && /is public domain/i.test(read(path.join(folder, named)));
    return { name, version, licence: isPublic ? 'public domain' : named, owner: field('copyright') ?? field('authors') };
  });
}

const web = webPackages();
const server = serverPackages();
for (const one of [...web, ...server]) {
  if (!known.includes(one.licence)) { throw new Error(`${one.name} has the licence ${one.licence}, which nobody has looked at yet.`); }
}

const fence = '`'.repeat(4);
const quote = (text) => `${fence}text\n${text}\n${fence}\n`;
const line = (...cells) => `| ${cells.join(' | ')} |`;
const copyrightOf = (text) => text.split('\n').find((row) => /^copyright .*\d{4}|^copyright \(c\)/i.test(row.trim()))?.trim().replace(/ Saira-Italic.*| RedHatMono-Italic.*/, '') ?? '';
const mit = web.find((one) => one.licence === 'MIT').text;
const apache = read(path.join(root, 'web/node_modules/typescript', readdirSync(path.join(root, 'web/node_modules/typescript')).find((name) => /^license/i.test(name))));

const page = `# Third-party notices

Made by \`tools/notices.mjs\` from the packages that are really used. Do not edit it by hand.

TernarySim itself is under the [MIT licence](LICENSE), its books, courses and lesson texts under [CC BY-SA 4.0](LICENSE-DOCS.md). This page is about the work of others.

**What the repository contains:** only our own work. The character set of the machine (Tern 9x16), TernDOS, the compiler, the network code, the drawings and the books were made for this project; published standards such as RFCs were read for them. A search through all files on 2026-12-26 found no code, font or picture of others. The packages below are not in the repository. \`npm\` and \`dotnet\` fetch them when you build. Whoever passes on a **built** copy passes them on, too, and has to add this page.

None of these licences stands against MIT for our code. The one to know about is elkjs: we use it unchanged under the EPL 2.0, as a file of its own in the built page (\`elk-worker.min\`). Its source is at <https://github.com/kieler/elkjs>. Whoever changes elkjs has to publish that change under the EPL; the rest of the project is not touched by it.

## In the web page

${line('Package', 'Version', 'Licence', 'Copyright')}
${line('---', '---', '---', '---')}
${web.map((one) => line(one.name, one.version, one.licence, copyrightOf(one.text) || 'see the project: <https://github.com/kieler/elkjs>')).join('\n')}

## In the server

${line('Package', 'Version', 'Licence', 'Copyright or authors')}
${line('---', '---', '---', '---')}
${server.map((one) => line(one.name, one.version, one.licence, one.owner ?? '')).join('\n')}

The server also needs the .NET runtime (MIT, © .NET Foundation and Contributors), which is installed separately.

## Only for building and testing

These tools are not part of a built copy: Vite, Vitest and React's type definitions (MIT), TypeScript and Playwright (Apache-2.0), lightningcss (MPL-2.0, used by Vite), xunit (Apache-2.0) and Microsoft.NET.Test.Sdk (MIT). All of them, with versions, are in \`web/package-lock.json\` and \`Directory.Packages.props\`.

## Names of others

Windows, MS-DOS, QBasic, .NET and Microsoft are trademarks of the Microsoft group of companies; Linux is a trademark of Linus Torvalds; macOS is a trademark of Apple Inc.; Chrome is a trademark of Google LLC; Node.js is a trademark of the OpenJS Foundation; React is a trademark of Meta Platforms, Inc. or its affiliates; Red Hat is a trademark of Red Hat, Inc.; GitHub is a trademark of GitHub, Inc. These and all other names of products and companies belong to their owners. They are used here only to say what something is, runs on or resembles. TernarySim is not connected with any of these owners, nor approved by them. TernDOS contains no code of any other DOS.

## Licence texts

### MIT

The text is the same for all packages with this licence; the copyright lines are in the tables above.

${quote(mit)}
### Apache-2.0

${quote(apache)}
### SIL Open Font License 1.1

For the fonts Saira and Red Hat Mono.

${quote(web.filter((one) => one.licence === 'OFL-1.1').map((one, i) => (i === 0 ? one.text : copyrightOf(one.text))).reverse().join('\n\n'))}
### Eclipse Public License 2.0

For elkjs.

${quote(web.find((one) => one.licence.startsWith('EPL')).text)}`;

if (process.argv.includes('--check')) {
  const same = existsSync(target) && read(target) === page.trim();
  console.log(same ? 'THIRD-PARTY-NOTICES.md is up to date.' : 'THIRD-PARTY-NOTICES.md is old. Run: node tools/notices.mjs ' + tag);
  process.exitCode = same ? 0 : 1;
} else {
  writeFileSync(target, page.trim() + '\n');
  console.log(`${web.length + server.length} packages.`);
}
