// A reader for the structural Verilog that `tern export verilog` writes. It knows only what that exporter writes:
// modules with ports, wire declarations and instances whose pins are connected by name.

/** Splits the text of one or more files into modules. */
export function parseModules(text) {
  const modules = new Map();
  const parts = text.split(/\bendmodule\b/);
  for (const part of parts) {
    const at = part.search(/^module\s+\w+\s*\(/m);
    if (at < 0) {
      continue;
    }
    const doc = part
      .slice(0, at)
      .split('\n')
      .map((l) => l.trim())
      .filter((l) => l.startsWith('//'))
      .map((l) => l.replace(/^\/\/ ?/, ''))
      .join('\n')
      .trim();
    const body = part.slice(at);
    const header = /^module\s+(\w+)\s*\(([\s\S]*?)\);/m.exec(body);
    const name = header[1];
    const ports = [];
    for (const line of header[2].split('\n')) {
      const m = /(input|output|inout)\s+(?:wire|reg)\s*(?:\[(\d+):0\])?\s*(\w+)\s*,?\s*(?:\/\/\s*(.*))?/.exec(line);
      if (m) {
        ports.push({ name: m[3], dir: m[1], bits: m[2] === undefined ? 1 : Number(m[2]) + 1, note: m[4] ?? '' });
      }
    }
    const rest = body.slice(header[0].length);
    const passives = [];
    const stripped = rest
      .split('\n')
      .map((l) => {
        const p = /^\s*\/\/ (\w+): (.*), no logic$/.exec(l);
        if (p) {
          passives.push({ ref: p[1], what: p[2] });
        }
        return l.replace(/\/\/.*$/, '');
      })
      .filter((l) => !l.trim().startsWith('`'))
      .join('\n');
    const wires = new Map();
    const buses = new Set();
    const instances = [];
    for (const raw of stripped.split(';')) {
      const s = raw.trim();
      if (s === '') {
        continue;
      }
      const decl = /^(wire|tri0)\s*(?:\[(\d+):0\])?\s*(\w+)$/.exec(s);
      if (decl) {
        wires.set(decl[3], decl[2] === undefined ? 1 : Number(decl[2]) + 1);
        if (decl[1] === 'tri0') {
          buses.add(decl[3]);
        }
        continue;
      }
      if (/^assign\b/.test(s)) {
        continue;
      }
      const inst = /^(\w+)\s+(\w+)\s*\(([\s\S]*)\)$/.exec(s);
      if (inst) {
        const conns = [];
        for (const c of inst[3].matchAll(/\.(\w+)\s*\(([^()]*)\)/g)) {
          conns.push({ pin: c[1], expr: c[2].trim() });
        }
        instances.push({ type: inst[1], name: inst[2], conns });
      }
    }
    for (const p of ports) {
      wires.set(p.name, p.bits);
    }
    modules.set(name, { name, doc, ports, wires, buses, instances, passives });
  }
  return modules;
}

/** The names of the nets that a connection expression mentions, with the width in bits where it is the whole net. */
export function netsOf(expr) {
  const names = [];
  for (const m of expr.matchAll(/(?<![\w'])([A-Za-z_]\w*)(\s*\[(\d+)(?::(\d+))?\])?/g)) {
    let bits = null;
    if (m[3] !== undefined) {
      bits = m[4] === undefined ? 1 : Number(m[3]) - Number(m[4]) + 1;
    }
    names.push({ name: m[1], bits });
  }
  return names;
}

/** `GATE0x18_EN` is a row of 18 GATE0 cells; the name of a gate cell has T3_ in front. */
export function cellTitle(type) {
  const gate = /^T3_(\w+)$/.exec(type);
  if (gate) {
    return { title: gate[1], row: 1, cell: true };
  }
  const row = /^([A-Z0-9]+)x(\d+)(?:_\w+)?$/.exec(type);
  if (row) {
    return { title: row[1], row: Number(row[2]), cell: true };
  }
  return { title: type, row: 1, cell: false };
}

export function firstSentence(doc) {
  const flat = doc.replace(/\s+/g, ' ');
  const m = /^(.*?[.!?])(\s|$)/.exec(flat);
  return m ? m[1] : flat;
}
