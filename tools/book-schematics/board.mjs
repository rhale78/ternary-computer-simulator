// The board: chips and shared wires, read from module TERN1. Only the placement of the boxes is chosen here;
// every tap on a bus and every cell of the table is found in the netlist.
import { netsOf } from './verilog.mjs';
import { COLORS, document, text, line, rect, dot, textWidth } from './svg.mjs';

const NAMES = {
  u1: 'T18 processor', u2: 'System controller', u3: 'Memory controller', u4: 'RAM bank -', u5: 'RAM bank 0', u6: 'RAM bank +',
  u7: 'ROM', u8: 'Video', u9: 'Interrupt ctl', u10: 'Timer', u11: 'Keyboard, mouse', u12: 'Disk', u13: 'Host bridge',
  u14: 'Sound, system', u15: 'Serial port', u16: 'Network', u17: 'Counters', u18: 'Pins', u19: 'Block mover (DMA)',
  u20: 'Upper RAM bank -', u21: 'Upper RAM bank 0', u22: 'Upper RAM bank +', u23: 'Clock, calendar', u24: 'Interrupt ctl 2', u25: 'Math chip',
  j7: 'J7 network socket', j9: 'J9 serial socket', j10: 'J10 pin header',
};

const RAILS = [
  ['address_bus', 'A  address, 18 trits'],
  ['data_bus', 'D  data, 27 trits'],
  ['read_write', 'RW  + read, 0 idle, - write'],
  ['size', 'SIZE  tryte, word, three trytes'],
  ['space', 'SPACE  + memory, - ports'],
  ['ready', 'READY  + in the last cycle'],
];

function attachments(top) {
  const att = new Map();
  for (const inst of top.instances) {
    const set = new Set();
    for (const c of inst.conns) {
      for (const n of netsOf(c.expr)) {
        set.add(n.name);
      }
    }
    att.set(inst.name, { inst, nets: set });
  }
  return att;
}

export function boardPictures(defs) {
  const top = defs.get('TERN1');
  const att = attachments(top);
  const pictures = [];

  // ---- board.svg: chips on the shared wires
  const W = 1557;
  const railY = (i) => 300 + i * 26;
  const body = [];
  body.push(text(14, 18, 'TERN-1 board: chips and the shared wires', { weight: 'bold', size: 14 }));
  body.push(text(14, 34, 'Boxes are placed by hand; every tap (dot) is a pin that the netlist of module TERN1 connects to that wire.', { fill: COLORS.dim, size: 10 }));

  const box = (ref, x, y, w, h, fill = COLORS.box) => {
    body.push(rect(x, y, w, h, { fill }));
    body.push(text(x + w / 2, y + 16, ref.toUpperCase(), { anchor: 'middle', weight: 'bold', size: 12 }));
    body.push(text(x + w / 2, y + 30, NAMES[ref] ?? ref, { anchor: 'middle', size: 9, fill: COLORS.dim }));
  };
  const tapsOf = (ref) => RAILS.map(([net], i) => [net, i]).filter(([net]) => att.get(ref)?.nets.has(net));

  // rails
  RAILS.forEach(([net, label], i) => {
    const wide = i < 2;
    body.push(line(20, railY(i), W - 20, railY(i), { color: COLORS.bus, width: wide ? 4 : 2 }));
    body.push(text(W - 14, railY(i) + 3, label, { size: 10, fill: COLORS.bus }));
  });

  const above = [['u2', 20], ['u1', 190], ['u19', 360], ['u3', 560]];
  const aboveY = 196;
  const mem = ['u4', 'u5', 'u6', 'u20', 'u21', 'u22', 'u7', 'u8'].map((ref, i) => [ref, 250 + i * 130]);
  for (const [ref, x] of mem) {
    box(ref, x, 70, 112, 40, COLORS.macro);
  }
  const u3 = { x: 560, w: 150 };
  body.push(line(u3.x + u3.w / 2, aboveY, u3.x + u3.w / 2, 140, { color: COLORS.ink, width: 1.5 }));
  body.push(line(mem[0][1] + 56, 140, mem.at(-1)[1] + 56, 140, { color: COLORS.ink, width: 1.5 }));
  for (const [, x] of mem) {
    body.push(line(x + 56, 140, x + 56, 110));
    body.push(dot(x + 56, 140));
  }
  body.push(text(14, 154, 'memory wires of U3 (row, select, read, write, data to and from the banks)', { size: 9, fill: COLORS.dim }));

  const place = (ref, x, y, w, h, below) => {
    box(ref, x, y, w, h, COLORS.box);
    tapsOf(ref).forEach(([, i], k) => {
      const tx = x + 12 + k * 11;
      const y1 = below ? y : y + h;
      body.push(line(tx, y1, tx, railY(i), { width: 1.5 }));
      body.push(dot(tx, railY(i)));
    });
  };
  for (const [ref, x] of above) {
    place(ref, x, aboveY, ref === 'u3' ? 150 : 150, 46, false);
  }
  const below = ['u9', 'u10', 'u11', 'u12', 'u13', 'u14', 'u15', 'u16', 'u17', 'u18', 'u23', 'u24', 'u25'];
  below.forEach((ref, i) => place(ref, 20 + i * 117, 470, 108, 46, true));
  // sockets
  for (const [ref, owner, label] of [['j9', 'u15', 'TX RX SENSE'], ['j7', 'u16', 'TX RX carriers station']]) {
    const idx = below.indexOf(owner);
    const x = 20 + idx * 117;
    box(ref, x, 560, 108, 40, COLORS.port);
    body.push(line(x + 59, 516, x + 59, 560));
    body.push(text(x + 59, 613, label, { anchor: 'middle', size: 9, fill: COLORS.dim }));
  }
  {
    const x = 20 + below.indexOf('u18') * 117;
    box('j10', x, 560, 108, 40, COLORS.port);
    body.push(line(x + 59, 516, x + 59, 560));
    body.push(text(x + 59, 613, 'pins A, B (18 each)', { anchor: 'middle', size: 9, fill: COLORS.dim }));
    body.push(line(20 + below.indexOf('u17') * 117 + 59, 516, 20 + below.indexOf('u17') * 117 + 59, 540));
    body.push(line(20 + below.indexOf('u17') * 117 + 59, 540, x + 40, 540));
    body.push(line(x + 40, 540, x + 40, 560));
    body.push(text(20 + below.indexOf('u17') * 128 + 64, 534, 'OUT, IN', { size: 9, fill: COLORS.dim }));
  }
  body.push(text(14, 650, 'Also shared but not drawn as rails: CLK and RST from U2 to every clocked chip, SEL_* from U2 to each device, REG (two address trits), nine interrupt lines to U9, three more to U24 behind it, IRQ and VEC to U1, FLUSH wires to U2,', { size: 9, fill: COLORS.dim }));
  body.push(text(14, 662, 'and HOLD / HLDA, from J2 through U12, U16 and U19 to U1. The coloured chips above are code in the quick build, or gates (Video: every gate). See board-wires.svg for the whole list, read from the netlist.', { size: 9, fill: COLORS.dim }));
  pictures.push(['board.svg', document(W + 190, 676, 'TERN-1 board', 'The chips of the board and the six shared wires, with a tap wherever the netlist connects a chip to a wire.', body.join('\n')), 'Board overview with buses; taps from the netlist of TERN1, boxes placed by hand']);

  // ---- board-wires.svg: which chip touches which net
  const chips = top.instances.filter((i) => /^[uj]\d+$/.test(i.name));
  const nets = new Map();
  for (const c of chips) {
    for (const n of att.get(c.name).nets) {
      if (!nets.has(n)) {
        nets.set(n, new Set());
      }
      nets.get(n).add(c.name);
    }
  }
  const shared = [...nets.entries()].filter(([, s]) => s.size >= 2).sort((a, b) => b[1].size - a[1].size || a[0].localeCompare(b[0]));
  const cw = 34;
  const rh = 15;
  const left = 190;
  const h2 = 80 + shared.length * rh;
  const b2 = [];
  b2.push(text(14, 18, `Wires of the board that join two or more chips (${shared.length}), read from module TERN1`, { weight: 'bold', size: 13 }));
  chips.forEach((c, i) => {
    b2.push(`<text transform="translate(${left + i * cw + 12},70) rotate(-60)" font-size="11" font-weight="bold" fill="${COLORS.ink}" stroke="none">${c.name.toUpperCase()}</text>`);
  });
  shared.forEach(([net, set], r) => {
    const y = 80 + r * rh;
    if (r % 2 === 0) {
      b2.push(rect(10, y - 11, left + chips.length * cw - 4, rh, { fill: '#f4f6fa', stroke: 'none', radius: 0 }));
    }
    b2.push(text(14, y, `${net} [${(defs.get('TERN1').wires.get(net) ?? 2) / 2}]`, { size: 10 }));
    chips.forEach((c, i) => {
      if (set.has(c.name)) {
        b2.push(dot(left + i * cw + 8, y - 4, 4, COLORS.bus));
      }
    });
  });
  pictures.push(['board-wires.svg', document(left + chips.length * cw + 20, h2 + 10, 'Wires of the board', 'A table of the named wires of module TERN1 that touch at least two chips, one dot for each chip pin on the wire.', b2.join('\n')), `Wire table of the board: ${shared.length} shared wires`]);
  return pictures;
}
