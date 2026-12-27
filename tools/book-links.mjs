// Checks relative links and images in the markdown files under a folder; anchors are checked against headings and, on a glossary page, its words.
import fs from 'node:fs';
import path from 'node:path';
const root = path.resolve(process.argv[2]);
const files = [];
(function walk(d) { for (const e of fs.readdirSync(d, { withFileTypes: true })) { const p = path.join(d, e.name); if (e.isDirectory()) { if (e.name !== 'node_modules') walk(p); } else if (p.endsWith('.md')) files.push(p); } })(root);
const slug = (h) => h.toLowerCase().replace(/[`*]/g, '').replace(/[^\p{L}\p{N}\s_-]/gu, '').trim().replace(/\s/g, '-');
const anchors = new Map();
const anchorsOf = (f) => { if (!anchors.has(f)) { const set = new Set(); const lines = fs.readFileSync(f, 'utf8').split(/\r?\n/); const words = /^# .*\bglossary$/i.test(lines[0]); for (const l of lines) { const m = /^#{1,6}\s+(.*)$/.exec(l); if (m) set.add(slug(m[1])); const lead = words && /^((?:\*\*[^*:]+\*\*(?:,\s*)?)+)(?:\s*\([^)]*\))?:\s/.exec(l); if (lead) for (const w of lead[1].matchAll(/\*\*([^*]+)\*\*/g)) set.add(slug(w[1])); } anchors.set(f, set); } return anchors.get(f); };
let bad = 0, total = 0;
for (const f of files) {
  const text = fs.readFileSync(f, 'utf8').replace(/^( *)(`{3,})[^\n]*\n[\s\S]*?^ *\2`*[ \t]*\r?$/gm, '').replace(/(`+)[^\n]*?\1/g, '');
  for (const m of text.matchAll(/!?\[[^\]]*\]\(([^)\s]+)(?:\s+"[^"]*")?\)/g)) {
    const url = m[1];
    if (/^(https?:|mailto:)/.test(url)) continue;
    total++;
    const [rel, hash] = url.split('#');
    const target = rel === '' ? f : path.resolve(path.dirname(f), decodeURIComponent(rel));
    if (!fs.existsSync(target)) { console.log(`${path.relative(root, f)}: missing ${url}`); bad++; continue; }
    if (hash && target.endsWith('.md') && !anchorsOf(target).has(hash)) { console.log(`${path.relative(root, f)}: no anchor ${url}`); bad++; }
  }
}
console.log(`${files.length} files, ${total} links, ${bad} bad`);
process.exit(bad ? 1 : 0);
