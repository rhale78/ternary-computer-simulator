// Block and gate diagrams of one module: a layered drawing from the left (inputs) to the right (outputs).
import { netsOf, cellTitle, firstSentence } from './verilog.mjs';
import { COLORS, document, text, line, poly, rect, dot, textWidth, LETTER } from './svg.mjs';

const ROW = 13;
const GAP_X = 46;
const GAP_Y = 16;
const PAD = 14;

function trits(bits) {
  return bits === 1 ? '' : ` [${bits / 2}]`;
}

/** Pins of a type: from its own module definition. */
function pinsOf(type, defs) {
  const def = defs.get(type);
  return def ? def.ports : null;
}

export function moduleDiagram(module, defs, options = {}) {
  const { title = module.name, maxLocalFanout = 3 } = options;
  const nodes = [];
  const byName = new Map();
  const add = (node) => {
    node.id = nodes.length;
    nodes.push(node);
    return node;
  };

  for (const p of module.ports.filter((x) => x.dir === 'input')) {
    byName.set('in:' + p.name, add({ kind: 'in', title: p.name, sub: '', ins: [], outs: [{ pin: p.name, net: p.name }], io: [], note: p.note }));
  }
  for (const p of module.ports.filter((x) => x.dir === 'inout')) {
    byName.set('io:' + p.name, add({ kind: 'io', title: p.name, sub: '', ins: [], outs: [], io: [{ pin: p.name, net: p.name }], note: p.note }));
  }
  // A chip that is code inside has no parts to show: it is one box with all its pins.
  const parts = module.instances.length > 0 ? module.instances
    : [{ name: title.replace(/\s*\(.*\)$/, ''), type: module.name, conns: module.ports.map((p) => ({ pin: p.name, expr: p.name })) }];
  for (const inst of parts) {
    const pins = pinsOf(inst.type, defs);
    const info = cellTitle(inst.type);
    const node = { kind: 'inst', title: info.cell ? info.title + (info.row > 1 ? ` x${info.row}` : '') : inst.name, sub: info.cell ? inst.name : inst.type, cell: info.cell, flop: /^(T3_)?DFF/.test(inst.type), macro: !info.cell && defs.get(inst.type)?.instances.length === 0, ins: [], outs: [], io: [] };
    for (const c of inst.conns) {
      const dir = pins?.find((p) => p.name === c.pin)?.dir ?? 'input';
      const nets = netsOf(c.expr);
      if (nets.length === 0) {
        continue;
      }
      const entry = { pin: c.pin, net: nets[0].name, all: nets, bits: pins?.find((p) => p.name === c.pin)?.bits ?? 2 };
      (dir === 'output' ? node.outs : dir === 'inout' ? node.io : node.ins).push(entry);
    }
    add(node);
  }
  for (const p of module.ports.filter((x) => x.dir === 'output')) {
    add({ kind: 'out', title: p.name, sub: '', ins: [{ pin: p.name, net: p.name, all: [{ name: p.name }] }], outs: [], io: [], note: p.note });
  }

  // Which node drives which net, which nodes read it.
  const drivers = new Map();
  const readers = new Map();
  const push = (map, key, value) => {
    if (!map.has(key)) {
      map.set(key, []);
    }
    map.get(key).push(value);
  };
  for (const n of nodes) {
    for (const o of n.outs) {
      push(drivers, o.net, { n, pin: o });
    }
    for (const i of n.ins) {
      for (const name of new Set((i.all ?? [{ name: i.net }]).map((one) => one.name))) {
        push(readers, name, { n, pin: i });
      }
    }
  }

  // Layers: longest path over the forward edges (loops through flip-flops are cut where the search finds them).
  const succ = nodes.map(() => new Set());
  for (const [net, ds] of drivers) {
    for (const d of ds) {
      for (const r of readers.get(net) ?? []) {
        if (r.n.id !== d.n.id) {
          succ[d.n.id].add(r.n.id);
        }
      }
    }
  }
  const state = new Array(nodes.length).fill(0);
  const back = new Set();
  const visit = (u) => {
    state[u] = 1;
    for (const v of succ[u]) {
      if (state[v] === 1) {
        back.add(u + ':' + v);
      } else if (state[v] === 0) {
        visit(v);
      }
    }
    state[u] = 2;
  };
  nodes.filter((n) => n.kind === 'in').forEach((n) => state[n.id] === 0 && visit(n.id));
  nodes.forEach((n) => state[n.id] === 0 && visit(n.id));
  const layer = new Array(nodes.length).fill(0);
  for (let pass = 0; pass < nodes.length; pass++) {
    let changed = false;
    for (let u = 0; u < nodes.length; u++) {
      for (const v of succ[u]) {
        if (!back.has(u + ':' + v) && layer[v] < layer[u] + 1) {
          layer[v] = layer[u] + 1;
          changed = true;
        }
      }
    }
    if (!changed) {
      break;
    }
  }
  const last = Math.max(0, ...nodes.filter((n) => n.kind === 'inst').map((n) => Math.max(layer[n.id], 1)));
  nodes.forEach((n) => {
    n.layer = n.kind === 'in' || n.kind === 'io' ? 0 : n.kind === 'out' ? last + 1 : layer[n.id];
    if (n.kind === 'inst' && n.layer === 0) {
      n.layer = 1;
    }
  });
  const maxLayer = Math.max(1, ...nodes.map((n) => n.layer));
  nodes.forEach((n) => {
    if (n.kind === 'out') {
      n.layer = maxLayer;
    }
  });

  // Geometry of each box.
  for (const n of nodes) {
    const leftNames = n.kind === 'inst' ? n.ins.map((p) => p.pin) : [];
    const rightNames = n.kind === 'inst' ? [...n.outs, ...n.io].map((p) => p.pin) : [];
    const leftW = Math.max(0, ...leftNames.map((s) => textWidth(s)));
    const rightW = Math.max(0, ...rightNames.map((s) => textWidth(s)));
    if (n.kind === 'inst') {
      const head = Math.max(textWidth(n.title, 12) + 12, textWidth(n.sub, 9) + 12);
      n.w = Math.max(head, leftW + rightW + 22, 54);
      n.rows = Math.max(n.ins.length, n.outs.length + n.io.length, 1);
      n.h = 26 + n.rows * ROW;
    } else {
      n.w = textWidth(n.title) + 16;
      n.rows = 1;
      n.h = 20;
    }
  }

  // Order inside a layer by the average height of the boxes they are fed from; a few sweeps.
  const layers = Array.from({ length: maxLayer + 1 }, () => []);
  nodes.forEach((n) => layers[n.layer].push(n));
  const rank = new Map();
  layers.forEach((col) => col.forEach((n, i) => rank.set(n.id, i)));
  const preds = nodes.map(() => []);
  succ.forEach((set, u) => set.forEach((v) => !back.has(u + ':' + v) && preds[v].push(u)));
  for (let sweep = 0; sweep < 4; sweep++) {
    for (let l = 1; l <= maxLayer; l++) {
      const score = (n) => {
        const ps = preds[n.id];
        return ps.length === 0 ? rank.get(n.id) : ps.reduce((a, p) => a + rank.get(p), 0) / ps.length;
      };
      layers[l].sort((a, b) => score(a) - score(b));
      layers[l].forEach((n, i) => rank.set(n.id, i));
    }
  }
  const colW = layers.map((col) => Math.max(0, ...col.map((n) => n.w)));
  const colX = [];
  let x = PAD + 70;
  layers.forEach((col, l) => {
    colX[l] = x + (l === 0 ? 0 : labelRoom(col));
    x = colX[l] + colW[l] + labelRoom(col) + GAP_X;
  });
  const width = x - GAP_X + PAD + 70;
  let height = 0;
  layers.forEach((col) => {
    let y = PAD + 22;
    col.forEach((n) => {
      n.x = colX[n.layer] + (colW[n.layer] - n.w) / 2;
      n.y = y;
      y += n.h + GAP_Y;
    });
    height = Math.max(height, y);
  });
  height += PAD;

  const pinY = (n, side, index) => n.y + (n.kind === 'inst' ? 26 + index * ROW + ROW / 2 : n.h / 2);
  const pinX = (n, side) => (side === 'left' ? n.x : n.x + n.w);
  const body = [];
  body.push(text(PAD, 16, title, { weight: 'bold', size: 13 }));
  body.push(text(width - PAD, 16, module.name === title ? '' : '(' + module.name + ')', { anchor: 'end', fill: COLORS.dim }));

  // Boxes and pins.
  const pinPos = new Map();
  for (const n of nodes) {
    if (n.kind === 'inst') {
      const fill = n.flop ? COLORS.flop : n.cell ? COLORS.gate : n.macro ? COLORS.macro : COLORS.box;
      body.push(rect(n.x, n.y, n.w, n.h, { fill }));
      body.push(text(n.x + n.w / 2, n.y + 12, n.title, { anchor: 'middle', weight: 'bold', size: 12 }));
      body.push(text(n.x + n.w / 2, n.y + 22, n.sub, { anchor: 'middle', size: 9, fill: COLORS.dim }));
      n.ins.forEach((p, i) => {
        const y = pinY(n, 'left', i);
        body.push(text(n.x + 4, y + 3.5, p.pin));
        pinPos.set(n.id + ':in:' + p.pin, { x: n.x, y, side: 'left', p });
      });
      [...n.outs, ...n.io].forEach((p, i) => {
        const y = pinY(n, 'right', i);
        body.push(text(n.x + n.w - 4, y + 3.5, p.pin, { anchor: 'end' }));
        pinPos.set(n.id + ':out:' + p.pin, { x: n.x + n.w, y, side: 'right', p, io: n.io.includes(p) });
      });
    } else {
      const left = n.kind === 'out';
      body.push(rect(n.x, n.y, n.w, n.h, { fill: COLORS.port, radius: 9 }));
      body.push(text(n.x + n.w / 2, n.y + 14, n.title, { anchor: 'middle', weight: 'bold' }));
      const key = n.kind === 'out' ? n.id + ':in:' + n.title : n.id + ':out:' + n.title;
      pinPos.set(key, { x: left ? n.x : n.x + n.w, y: n.y + n.h / 2, side: left ? 'left' : 'right', p: (n.ins[0] ?? n.outs[0] ?? n.io[0]), io: n.kind === 'io' });
    }
  }

  // Wires: a net between neighbouring layers with few readers is drawn; every other net is a stub with its name.
  const slotsPerGap = new Map();
  const drawn = [];
  const middles = [];
  const stubs = [];
  for (const [net, ds] of drivers) {
    const rs = (readers.get(net) ?? []).filter((r) => !ds.some((d) => d.n.id === r.n.id));
    const busy = module.buses.has(net);
    for (const d of ds) {
      const from = pinPos.get(d.n.id + ':out:' + d.pin.pin);
      if (!from) {
        continue;
      }
      const near = rs.filter((r) => !back.has(d.n.id + ':' + r.n.id) && r.n.layer === d.n.layer + 1);
      const far = rs.filter((r) => !near.includes(r));
      const local = ds.length === 1 && !busy && near.length > 0 && near.length <= maxLocalFanout && far.length === 0;
      const bits = module.wires.get(net) ?? d.pin.bits ?? 2;
      const wide = bits > 2;
      if (local) {
        for (const r of near) {
          const to = pinPos.get(r.n.id + ':in:' + r.pin.pin);
          if (!to) {
            continue;
          }
          const gap = r.n.layer;
          const slot = (slotsPerGap.get(gap) ?? 0) % 8;
          slotsPerGap.set(gap, (slotsPerGap.get(gap) ?? 0) + 1);
          // Left of the names that stand before the pins of this layer.
          const mid = colX[gap] - 4 - labelRoom(layers[gap]) - slot * 3.5;
          body.push(poly([[from.x, from.y], [Math.min(mid, from.x + 6), from.y], [mid, from.y], [mid, to.y], [to.x, to.y]].filter((p, i, a) => i === 0 || p[0] !== a[i - 1][0] || p[1] !== a[i - 1][1]), { color: wide ? COLORS.bus : COLORS.ink, width: wide ? 2 : 1 }));
          drawn.push(mid);
          if (near.length > 1) {
            body.push(dot(mid, from.y, 2));
          }
        }
        if (bits > 2) {
          const to0 = pinPos.get(near[0].n.id + ':in:' + near[0].pin.pin);
          if (to0) {
            // 2026-12-27: placed after all other names, so that it does not land on one of them.
            middles.push({ words: `${net}${trits(bits)}`, x: (from.x + to0.x) / 2, above: Math.min(from.y, to0.y) - 3, below: Math.max(from.y, to0.y) + 9 });
          }
        }
      } else {
        stubs.push({ at: from, net, bits });
        for (const r of rs) {
          const to = pinPos.get(r.n.id + ':in:' + r.pin.pin);
          if (to) {
            stubs.push({ at: to, net, bits: module.wires.get(net) ?? 2 });
          }
        }
      }
    }
  }
  // The shared wires have no driver of their own here, but a name at every pin.
  for (const n of nodes) {
    for (const p of n.io) {
      const at = pinPos.get(n.id + ':out:' + p.pin);
      if (at) {
        stubs.push({ at, net: p.net, bits: module.wires.get(p.net) ?? p.bits ?? portBits(module, p.net) });
      }
    }
    for (const p of n.kind === 'inst' ? n.ins : []) {
      for (const name of new Set(p.all.map((one) => one.name))) {
        if (!drivers.has(name)) {
          stubs.push({ at: pinPos.get(n.id + ':in:' + p.pin), net: name, bits: module.wires.get(name) ?? portBits(module, name) });
        }
      }
    }
  }
  for (const s of joined(stubs)) {
    const dx = s.at.side === 'left' ? -10 : 10;
    const label = s.label;
    body.push(line(s.at.x, s.at.y, s.at.x + dx, s.at.y, { color: s.bits > 2 ? COLORS.bus : COLORS.ink, width: s.bits > 2 ? 2 : 1 }));
    body.push(text(s.at.x + dx + (s.at.side === 'left' ? -2 : 2), s.at.y + 3.5, label, { anchor: s.at.side === 'left' ? 'end' : 'start', size: 9, fill: COLORS.dim }));
  }

  const taken = body.join('\n').matchAll(/<text x="([^"]*)" y="([^"]*)" text-anchor="([^"]*)"[^>]*>([^<]*)<\/text>/g);
  const names = [...taken].map(([, x, y, anchor, words]) => ({ words, x: +x, y: +y, anchor }));
  for (const middle of middles) {
    const { x, y } = placeName(middle, names);
    names.push({ words: middle.words, x, y, anchor: 'middle' });
    body.push(text(x, y, middle.words, { anchor: 'middle', size: 9, fill: COLORS.dim }));
  }

  const desc = firstSentence(module.doc) || `Module ${module.name}.`;
  return {
    svg: document(width, height, title, `${desc} Generated from the netlist of module ${module.name}: ${module.instances.length} parts.`, body.join('\n')),
    instances: module.instances.length,
  };
}

const portBits = (module, name) => module.ports.find((one) => one.name === name)?.bits ?? 2;

/** The names at one pin: the first, and how many more wires come together there. */
function nameOf(names) {
  return names.length === 1 ? names[0] : `${names[0]} and ${names.length - 1} more`;
}

/** One stub for each pin, however many wires come together there. */
function joined(stubs) {
  const pins = new Map();
  for (const { at, net, bits } of stubs) {
    const here = pins.get(at) ?? pins.set(at, { at, nets: new Map() }).get(at);
    here.nets.set(net, bits);
  }
  return [...pins.values()].map(({ at, nets }) => {
    const names = [...nets.keys()];
    return { at, bits: Math.max(...nets.values()), label: names.length === 1 ? names[0] + trits(nets.get(names[0])) : nameOf(names) };
  });
}

/** Where a wire name goes: above its wire, or below it when another name is already above. */
export function placeName({ words, x, above, below }, taken) {
  const span = (w, at, anchor) => {
    const wide = textWidth(w, 9);
    const left = anchor === 'end' ? at - wide : anchor === 'middle' ? at - wide / 2 : at;
    return [left, left + wide];
  };
  const [left, right] = span(words, x, 'middle');
  const free = (y) => taken.every((other) => {
    const [from, to] = span(other.words, other.x, other.anchor);
    return to <= left || from >= right || Math.abs(other.y - y) >= 9;
  });
  return { x, y: !free(above) && free(below) ? below : above };
}

/** Room that the stub labels of the layer take on its sides. */
function labelRoom(col) {
  let room = 0;
  for (const n of col) {
    const names = [...n.ins, ...n.outs, ...n.io].map((p) => nameOf([...new Set((p.all ?? [{ name: p.net }]).map((one) => one.name))]));
    room = Math.max(room, Math.min(110, Math.max(0, ...names.map((s) => textWidth(s + ' [27]', 9)))));
  }
  return room;
}
