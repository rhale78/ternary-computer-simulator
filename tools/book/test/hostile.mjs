// Every trick that somebody could try with a text, a drawing or a name.

/** Addresses that a browser cleans before it reads the scheme, and others that leave the book. */
export const ADDRESSES = [
  ' javascript:alert(1)', 'javascript:alert(1) ', 'java\nscript:alert(1)', 'java\tscript:alert(1)', 'java\rscript:alert(1)', '\x01javascript:alert(1)', '\x00javascript:alert(1)', '\x1fjavascript:alert(1)',
  '\u00a0javascript:alert(1)', '\ufeffjavascript:alert(1)', '\u200bjavascript:alert(1)', '\u202ejavascript:alert(1)', 'javascript:alert(1)', 'JaVaScRiPt:alert(1)', 'vbscript:x', 'data:text/html,x', 'data:image/svg+xml,x',
  'file:///C:/x', 'blob:x', 'view-source:x', 'ws://x.example', 'https:evil', 'http:/evil', '//evil.example/x', '/\\evil.example/x', '\\\\evil.example\\x', 'a\\b.md', '/api/files', 'a\u200b.md', '',
];

const drawn = (inside, more = '') => `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 2 3"${more}>${inside}</svg>`;
export const DRAWINGS = [
  ...['<script>x</script>', '<g onload="x"/>', '<g\nonclick="x"/>', '<g onclick=x />', '<foreignObject/>', '<image href="https://evil.example/a"/>', '<a href="javascript:x"/>', '<use href="#a"/>', '<style>@import url(//evil.example)</style>',
    '<rect style="fill:url(//evil.example/a)"/>', '<rect fill="url(https://evil.example)"/>', '<rect fill="url(#a) url(//evil.example)"/>', '<rect fill="u&#114;l(//evil.example)"/>', '<rect fill="\\75 rl(//evil.example)"/>',
    '<iframe/>', '<animate attributeName="href"/>', '<set attributeName="onclick"/>', '<svg:script>x</svg:script>', '<!-- x -->', '<![CDATA[<script>]]>', '<?php x ?>', '<text>&evil;</text>', '<text>&#60;script&#62;</text>', '<text>a \\ b</text>',
    '<text>\u0001</text>', '<text>\ufffd</text>', '<text>\u0085</text>', '<g><path d="M0 0"/>', '</g>', '<g></path>', 'words outside of a text', '<g xmlns="http://www.w3.org/1999/xhtml"/>', '<g fill="a" fill="b"/>', '<G/>', '< g/>', '<g/ >', '<g fill="a>b"/>',
    '<g id="a b"/>', '<svg/>', '<g xml:base="x"/>', '<text>a > b & c</text>'].map((inside) => drawn(inside)),
  drawn('', ' onload="x"'),
  `<!DOCTYPE svg [<!ENTITY x "y">]>${drawn('')}`,
  `<?xml-stylesheet href="//evil.example"?>${drawn('')}`,
  `<?xml version="1.0" encoding="UTF-7"?>${drawn('')}`,
  `${drawn('')}${drawn('')}`,
  `${drawn('')}<script>x</script>`,
  `x${drawn('')}`,
  `\ufeff${drawn('')}`,
  drawn('').replace(' viewBox="0 0 2 3"', ''),
  drawn('').replace('http://www.w3.org/2000/svg', 'http://www.w3.org/1999/xhtml'),
  '<html xmlns="http://www.w3.org/1999/xhtml"/>',
  '',
  Buffer.from(drawn('<text>x</text>'), 'utf16le'),
  Buffer.concat([Buffer.from(drawn('').slice(0, -6)), Buffer.from([0xc0, 0xbc]), Buffer.from('</svg>')]),
];

export const NAMES = [
  'javascript:x.md', 'a b.md', '.hidden.md', 'a"b.md', "a'b.md", 'a<b.md', 'a&b.md', 'a%2e.md', 'größe.md', 'a#b.md', 'a?b.md', 'a\u200b.md', '-->.md', 'a;b.md', 'a$b.md', '~a.md', 'javascript:x/a.md', 'a b/c.md', '.x/c.md',
];

export const TEXTS = [
  ...ADDRESSES.filter((one) => !one.includes('\n')).flatMap((address) => [`[x](<${address}>)`, `[x](${address})`, `![x](${address})`, `<${address}>`]),
  '[x][y]\n\n[y]: javascript:alert(1)',
  '[![x](javascript:alert(1))](a.md)',
  '![" onerror="alert(1)](01-scale.md)',
  '![" onerror="alert(1)](scale.svg)',
  '[" onclick="alert(1)](01-scale.md)',
  '[x](01-scale.md "\' onclick=x")',
  '<script>alert(1)</script>', '<SCRIPT SRC=//x.example/a.js>', '</script>', '<iframe src="x"></iframe>', '<object data="x">', '<form action="x"><input>', '<img src=x onerror=alert(1)>', '<svg onload=alert(1)>', '<b onclick="x">b</b>',
  '<kbd onclick="alert(1)">x</kbd>', '<br onclick=x>', '<sub style="background:url(//evil.example)">x</sub>', '<a href="x">y</a>', '<style>x</style>', '<base href="//evil.example">', '<meta http-equiv="refresh" content="0;url=x">', '<x-y>', '<sup>a', '<!doctype x>',
  '<div onclick="x">\ny\n</div>', '<details open ontoggle=alert(1)>\n<summary>a</summary>\n</details>', '<details>\n<summary onclick="x">a</summary>\nb\n</details>', '<details>\n<summary><img src=x onerror=alert(1)></summary>\nb\n</details>',
  '<img src=x onerror=alert(1) b', '<!-- a --!><script>x</script> -->', '<!-- <!-- --> <script>x</script> -->', 'a <!-- b\n\n<script>x</script>',
  '`</code><script>alert(1)</script>`',
  '```c"onclick="x\nint a;\n```', '```"><script>\nx\n```', '```c file=A".C\nx\n```', '```text\n</code></pre><script>alert(1)</script>\n```', '```text\nC:\\>"><img src=x onerror=alert(1)>\n```', '```__proto__\nx\n```', '```constructor\nx\n```',
  '```mermaid\nflowchart LR\n A["<img src=x onerror=alert(1)>"] -->|"</svg><script>"| B\n```', '```mermaid\nflowchart LR\n click A "javascript:alert(1)"\n```', '```mermaid\nsequenceDiagram\n A->>B: <script>x</script>\n```',
  '## "><script>alert(1)</script>', '## `"><script>alert(1)</script>`', '## tern frame search', '## tern-frame-search', '## __proto__', '## constructor', '##  ', '## 🙂', '## größe\n\n## gr u f6 u df e',
  '> **Try it "\'>`<b>`.** x', '> **Claim `<script>`.** x', '> **For the curious ("><script>).** x',
  '| `<script>` | " onclick=x |\n|---|---|\n| `</td><script>` | \' |',
  '## Exercises\n\n1. `</li><script>`\n   - a) `"><script>`\n   - b) x\n\n## Answers\n\n1. a. `</details><script>`',
  '&lt;script&gt;alert(1)&lt;/script&gt;', '&#60;script&#62;', '&NewLine;', '\\<script\\>alert(1)\\</script\\>',
  '\u2028\u2029 `</script>` \u0000 \u0001', '<https://example.org/"onclick="x>', '<https://example.org/a\'b>', '[x](https://example.org/"onmouseover="alert(1))',
  '**Level:** "><script>', '![x](../../../teacher-keys/courses/first/exam-1-key.md)', '[x](../../../teacher-keys/courses/first/exam-1-key.md)', '[x](../../../.git/config)', '[x](../../../../../../../etc/passwd)', '[x](%2e%2e/%2e%2e/%2e%2e/%2e%2e/x)',
];
