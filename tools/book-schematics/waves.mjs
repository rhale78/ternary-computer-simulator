// Waveforms and one register picture. Where the data is a rule (clock, bus transaction, serial character, video sync) it
// is computed here from the rule; where it was captured from the gate-level board (the hand-over of the bus) it is the
// table of docs/hardware/block-mover.md, and the caption says so.
import { COLORS, document, text, line, poly, rect, dot, textWidth } from './svg.mjs';

const X0 = 120;
const ROWH = 34;

/** A caption in lines of 10pt that fit a drawing of this width, with 14px margin on both sides. */
export function wrapCaption(words, width) {
  const lines = [''];
  for (const word of words.split(' ')) {
    const longer = lines.at(-1) === '' ? word : `${lines.at(-1)} ${word}`;
    if (lines.at(-1) === '' || textWidth(longer, 10) <= width - 28) {
      lines[lines.length - 1] = longer;
    } else {
      lines.push(word);
    }
  }
  return lines;
}

/**
 * rows: [{name, kind: 'trit'|'bit'|'bus', values: [per slot], labels?: [per slot]}], slot width in px.
 * A trit value is -1, 0 or 1 (a bit uses -1 and 1 as well). A bus slot is a string (null means "no change" with the previous).
 */
function waveform(rows, slots, slotW, opts = {}) {
  const { top = 54, ticks = null, notes = [] } = opts;
  const out = [];
  const W = Math.max(X0 + slots * slotW + 30, 820);
  if (ticks) {
    for (let i = 0; i < slots; i++) {
      out.push(text(X0 + i * slotW + slotW / 2, top - 12, ticks[i] ?? String(i + 1), { anchor: 'middle', size: 9, fill: COLORS.dim }));
    }
  }
  for (let i = 0; i <= slots; i++) {
    out.push(line(X0 + i * slotW, top - 6, X0 + i * slotW, top + rows.length * ROWH - 6, { color: '#e3e7ee', width: 1 }));
  }
  rows.forEach((row, r) => {
    const y0 = top + r * ROWH;
    out.push(text(row.kind === 'trit' ? X0 - 18 : X0 - 10, y0 + 14, row.name, { anchor: 'end', weight: 'bold' }));
    if (row.kind === 'bus') {
      let start = 0;
      for (let i = 1; i <= slots; i++) {
        if (i === slots || row.values[i] !== row.values[start]) {
          const x1 = X0 + start * slotW + 2;
          const x2 = X0 + i * slotW - 2;
          out.push(`<path d="M ${x1} ${y0 + 10} l 4 -9 H ${x2 - 4} l 4 9 l -4 9 H ${x1 + 4} z" fill="#f4f6fa" stroke="${COLORS.ink}" stroke-width="1"/>`);
          out.push(text((x1 + x2) / 2, y0 + 14, row.values[start], { anchor: 'middle', size: 10 }));
          start = i;
        }
      }
      return;
    }
    const yOf = (v) => (v === 1 ? y0 + 2 : v === 0 ? y0 + 12 : y0 + 22);
    const pts = [];
    row.values.forEach((v, i) => {
      const x1 = X0 + i * slotW;
      const x2 = x1 + slotW;
      if (pts.length > 0 && pts[pts.length - 1][1] !== yOf(v)) {
        pts.push([x1, yOf(v)]);
      } else if (pts.length === 0) {
        pts.push([x1, yOf(v)]);
      }
      pts.push([x2, yOf(v)]);
    });
    out.push(poly(pts, { color: COLORS.ink, width: 2 }));
    if (row.kind === 'trit') {
      out.push(text(X0 - 4, y0 + 5, '+', { anchor: 'end', size: 9, fill: COLORS.plus }));
      out.push(text(X0 - 4, y0 + 15, '0', { anchor: 'end', size: 9, fill: COLORS.zero }));
      out.push(text(X0 - 4, y0 + 25, '-', { anchor: 'end', size: 9, fill: COLORS.minus }));
    }
  });
  const H = top + rows.length * ROWH + 14 + notes.length * 14;
  notes.forEach((n, i) => out.push(text(14, top + rows.length * ROWH + 10 + i * 14, n, { size: 10, fill: COLORS.dim })));
  return { body: out.join('\n'), W, H };
}

const rep = (v, n) => Array(n).fill(v);

export function wavePictures() {
  const pictures = [];

  // ---- the clock and the two latches of a flip-flop
  {
    const cycle = [-1, 0, 1, 0];
    const clk = [...cycle, ...cycle, ...cycle];
    const master = clk.map((v) => (v === -1 ? 1 : 0)); // open (1) while the clock is -
    const slave = clk.map((v) => (v === 1 ? 1 : 0)); // open while the clock is +
    // D is + during the first cycle's minus phase; Q follows on the way into +. D then falls to - in the third cycle.
    const d = [1, 1, 1, 1, 1, 1, 1, 1, -1, -1, -1, -1];
    const q = [0, 0, 1, 1, 1, 1, 1, 1, 1, 1, -1, -1];
    const { body, W, H } = waveform(
      [
        { name: 'CLK', kind: 'trit', values: clk },
        { name: 'master open', kind: 'bit', values: master.map((v) => (v ? 1 : -1)) },
        { name: 'slave open', kind: 'bit', values: slave.map((v) => (v ? 1 : -1)) },
        { name: 'D', kind: 'trit', values: d },
        { name: 'Q', kind: 'trit', values: q },
      ],
      12,
      44,
      { ticks: ['-', '0', '+', '0', '-', '0', '+', '0', '-', '0', '+', '0'], notes: ['One clock cycle is four phases: -, 0, +, 0. The master latch is open at -, the slave at +, and at 0 both are closed.', 'Q changes only on the way into + (the slave opens), and then holds what D was during the - phase.', 'Rule of docs/hardware/transistors.md; D and Q are an example.'] },
    );
    pictures.push(['wave-clock.svg', document(W, H + 30, 'The three-phase clock and a flip-flop', 'Waveforms of CLK over three cycles with the open phases of the master and slave latch, and a flip-flop that takes a plus and later a minus.', text(14, 20, 'The clock: -, 0, +, 0, and how a flip-flop uses it', { weight: 'bold', size: 13 }) + '\n' + body), 'clock and flip-flop waveforms, drawn from the rule of transistors.md']);
  }

  // ---- a bus transaction with W wait states (the rule of docs/spec/02-machine.md: 1 + W cycles, READY + in the last one)
  {
    const make = (W, rw, sizeV, label) => {
      const n = 1 + W;
      const ready = [...rep(-1, n - 1), 1];
      return { n, rows: [
        { name: 'RW', kind: 'trit', values: rep(rw, n) },
        { name: 'SIZE', kind: 'trit', values: rep(sizeV, n) },
        { name: 'SPACE', kind: 'trit', values: rep(1, n) },
        { name: 'A', kind: 'bus', values: rep('address', n) },
        // 2026-12-27: one label for the whole transaction, short where the box is one cycle wide. Two labels ran into each
        // other, and the capture in board.md shows the same data in every cycle of a read.
        { name: 'D', kind: 'bus', values: rep(rw !== 1 ? 'data from U1' : n >= 3 ? 'data from memory' : 'data', n) },
        { name: 'READY', kind: 'trit', values: ready },
      ], label };
    };
    const body = [text(14, 20, 'One bus transaction: 1 + W cycles, READY is + in the last one', { weight: 'bold', size: 13 })];
    let y = 36;
    let maxW = 0;
    for (const [W, rw, sz, label] of [[0, 1, 1, 'Read three trytes, W = 0 wait states'], [2, 1, 1, 'Read three trytes, W = 2 (the default)'], [2, -1, 0, 'Write one word, W = 2']]) {
      const t = make(W, rw, sz, label);
      const wf = waveform(t.rows, t.n, 54, { top: y + 24 });
      body.push(text(14, y + 10, label, { weight: 'bold' }));
      body.push(wf.body);
      y = y + 24 + t.rows.length * ROWH + 16;
      maxW = Math.max(maxW, wf.W);
    }
    // 2026-12-27: wrapped; one line was cut off at the right edge.
    const wide = Math.max(maxW, 640);
    const caption = wrapCaption('SIZE: - one tryte, 0 one word, + three trytes. RW: + read, 0 idle, - write. SPACE + is memory, - is ports. U1 holds A, RW, SIZE until READY. In a read the memory drives D.', wide);
    caption.forEach((one, i) => body.push(text(14, y + 4 + i * 14, one, { size: 10, fill: COLORS.dim })));
    pictures.push(['wave-bus-cycle.svg', document(wide, y + caption.length * 14, 'Bus transactions', 'Three bus transactions with their READY wire: a read without wait states, a read with two wait states and a write with two wait states.', body.join('\n')), 'bus transactions, drawn from the rule of 02-machine.md (1 + W cycles)']);
  }

  // ---- the character of the serial line (the rule of SerialCable.Frame)
  {
    const sumTrits = (trits) => trits.reduce((a, t) => { let s = a + t; if (s > 1) { s -= 3; } if (s < -1) { s += 3; } return s; }, 0);
    const tritsOf = (n) => { const t = []; let v = n; for (let i = 0; i < 9; i++) { let r = ((v % 3) + 3) % 3; if (r === 2) { r = -1; } t.push(r); v = (v - r) / 3; } return t; };
    const body = [text(14, 20, 'Serial characters: start +, nine data trits (lowest first), check, stop 0', { weight: 'bold', size: 13 })];
    let y = 34;
    let width = 0;
    for (const value of [5, -42]) {
      const data = tritsOf(value);
      const check = -sumTrits(data);
      const values = [1, ...data, check, 0];
      const ticks = ['start', 'd0', 'd1', 'd2', 'd3', 'd4', 'd5', 'd6', 'd7', 'd8', 'check', 'stop'];
      const wf = waveform([{ name: `tryte ${value}`, kind: 'trit', values }], 12, 46, { top: y + 24, ticks: ticks.map((t) => t) });
      body.push(wf.body);
      body.push(text(14, y + 24 + ROWH + 6, `data trits low to high: ${data.map((t) => (t === 1 ? '+' : t === -1 ? '-' : '0')).join(' ')}   sum of data = ${sumTrits(data)}   check = ${check === 1 ? '+' : check === -1 ? '-' : '0'}`, { size: 10, fill: COLORS.dim }));
      y += 24 + ROWH + 30;
      width = Math.max(width, wf.W);
    }
    const wide = Math.max(width, 700);
    const caption = wrapCaption('The check trit makes the sum of all ten trits 0 modulo 3. At rest the wire is 0, so a cut wire can never be read as a character (it begins with +).', wide);
    caption.forEach((one, i) => body.push(text(14, y + i * 14, one, { size: 10, fill: COLORS.dim })));
    pictures.push(['wave-serial-character.svg', document(wide, y + caption.length * 14, 'Serial line characters', 'Two characters of the serial line, tryte 5 and tryte minus 42, as the twelve levels of the wire.', body.join('\n')), 'serial characters computed from the rule of SerialCable.Frame']);
  }

  // ---- video sync (numbers of docs/spec/02-machine.md "Beam")
  {
    const body = [text(14, 20, 'The picture on the monitor wires (j5): 525 lines, 486 of them carry the picture', { weight: 'bold', size: 13 })];
    const lineW = 600;
    const lineCycles = 158.76;
    const active = 0.8;
    // one line: colour wires show the dot for 80 percent of the line, then SYNC is - for the rest (horizontal pulse)
    const x0 = 140;
    const y0 = 60;
    body.push(text(14, y0 + 14, 'one line', { weight: 'bold' }));
    body.push(text(14, y0 + 30, `${lineCycles} cycles`, { size: 10, fill: COLORS.dim }));
    body.push(rect(x0, y0 + 2, lineW * active, 22, { fill: '#e8f0e0', radius: 0 }));
    body.push(text(x0 + (lineW * active) / 2, y0 + 17, 'dots of the line (first 80 percent): RED GREEN BLUE', { anchor: 'middle', size: 10 }));
    body.push(rect(x0 + lineW * active, y0 + 2, lineW * (1 - active), 22, { fill: '#f6e4d9', radius: 0 }));
    body.push(text(x0 + lineW * (active + (1 - active) / 2), y0 + 17, 'pause: SYNC -', { anchor: 'middle', size: 10 }));
    body.push(text(x0, y0 + 42, 'SYNC 0 while the picture is drawn; colour wires -13 (black) in the pause', { size: 10, fill: COLORS.dim }));
    const y1 = 140;
    body.push(text(14, y1 + 14, 'one frame', { weight: 'bold' }));
    body.push(text(14, y1 + 30, '83,349 cycles', { size: 10, fill: COLORS.dim }));
    body.push(rect(x0, y1 + 2, lineW * (486 / 525), 22, { fill: '#e8f0e0', radius: 0 }));
    body.push(text(x0 + (lineW * (486 / 525)) / 2, y1 + 17, '486 lines with picture', { anchor: 'middle', size: 10 }));
    body.push(rect(x0 + lineW * (486 / 525), y1 + 2, lineW * (39 / 525), 22, { fill: '#f6e4d9', radius: 0 }));
    body.push(text(x0 + lineW * (486 / 525) + lineW * (39 / 525) / 2, y1 + 17, '39', { anchor: 'middle', size: 10 }));
    body.push(text(x0, y1 + 42, 'SYNC + in the pause at the end of the frame (vertical pulse).', { size: 10, fill: COLORS.dim }));
    body.push(text(x0, y1 + 56, '83,349 = 3 x 27,783 = 525 x 158.76 cycles; 5 MHz gives 59.99 frames a second.', { size: 10, fill: COLORS.dim }));
    pictures.push(['wave-video-frame.svg', document(780, 214, 'Video frame and line', 'A line has 80 percent picture and a pause with SYNC minus; a frame has 486 picture lines and 39 pause lines with SYNC plus.', body.join('\n')), 'video timing, numbers of 02-machine.md "Beam"']);
  }

  // ---- hand-over of the bus (captured: block-mover.md, gate-level board, two wait states)
  {
    const rows = [
      [36, '-', '-', '-', '-'], [37, '-', '-', '-', '-'], [38, '-', '-', '-', '-'], [39, '+', '+', '-', '0'], [40, '+', '+', '+', '0'], [41, '+', '+', '+', '+'], [42, '+', '+', '+', '+'],
      [43, '+', '+', '+', '+'], [44, '+', '+', '+', '-'], [45, '+', '+', '+', '-'], [46, '+', '+', '+', '-'], [47, '+', '+', '+', '+'], [48, '+', '+', '+', '+'], [49, '+', '+', '+', '+'],
      [50, '+', '+', '+', '-'], [51, '+', '+', '+', '-'], [52, '+', '+', '+', '-'], [59, '-', '-', '-', '+'],
    ];
    const v = (s) => (s === '+' ? 1 : s === '-' ? -1 : 0);
    const { body, W, H } = waveform(
      [
        { name: 'HOLD', kind: 'trit', values: rows.map((r) => v(r[1])) },
        { name: 'HLDA', kind: 'trit', values: rows.map((r) => v(r[2])) },
        { name: 'U19 OWNS', kind: 'trit', values: rows.map((r) => v(r[3])) },
        { name: 'RW', kind: 'trit', values: rows.map((r) => v(r[4])) },
      ],
      rows.length,
      40,
      { ticks: rows.map((r) => String(r[0])), notes: ['Captured on the gate-level board, two wait states, U19 copying seven trytes (docs/hardware/block-mover.md). Cycles 53 to 58 are left out (dotted).', 'Cycle 39: HLDA is +, OWNS still -: nobody drives A, RW, SIZE. Cycle 40: U19 drives. Two drivers never meet on a wire.'] },
    );
    pictures.push(['wave-bus-handover.svg', document(W, H + 30, 'Hand-over of the bus to U19', 'HOLD, HLDA, the ownership flip-flop of U19 and RW over cycles 36 to 52 and 59 of a block copy.', text(14, 20, 'The bus changes hands: HOLD, HLDA, OWNS', { weight: 'bold', size: 13 }) + '\n' + body), 'DMA hand-over, data captured by the author of block-mover.md']);
  }

  // ---- the check of the network (the register of NetworkPort.NextCheck)
  {
    const body = [text(14, 20, 'The check of a network frame: nine trits, remainder of a division by x^9 - x^4 + 1 modulo 3', { weight: 'bold', size: 13 })];
    const bx = 70;
    const by = 90;
    const w = 56;
    for (let i = 8; i >= 0; i--) {
      const x = bx + (8 - i) * (w + 14);
      body.push(rect(x, by, w, 30, { fill: COLORS.flop }));
      body.push(text(x + w / 2, by + 19, `x^${i}`, { anchor: 'middle', weight: 'bold' }));
      if (i > 0) {
        body.push(line(x + w, by + 15, x + w + 14, by + 15));
      }
    }
    const xTop = bx;
    const xFour = bx + (8 - 4) * (w + 14);
    const xZero = bx + 8 * (w + 14);
    // feedback: the top trit (x^8) leaves, is added to the incoming trit, and comes back at x^0 (negated) and x^4 (added)
    body.push(line(xTop + w / 2, by, xTop + w / 2, by - 36));
    body.push(poly([[xTop + w / 2, by - 36], [xTop + w / 2 + 120, by - 36]]));
    body.push(`<circle cx="${xTop + w / 2 + 150}" cy="${by - 36}" r="14" fill="#fff" stroke="${COLORS.ink}"/>`);
    body.push(text(xTop + w / 2 + 150, by - 32, '+', { anchor: 'middle', size: 14 }));
    body.push(line(xTop + w / 2 + 120, by - 36, xTop + w / 2 + 136, by - 36));
    body.push(text(xTop + w / 2 + 150, by - 56, 'trit from the wire', { anchor: 'middle', size: 10, fill: COLORS.dim }));
    body.push(line(xTop + w / 2 + 150, by - 52, xTop + w / 2 + 150, by - 50));
    body.push(poly([[xTop + w / 2 + 164, by - 36], [xFour + w / 2, by - 36], [xFour + w / 2, by - 8]], { width: 1.5 }));
    body.push(`<path d="M ${xFour + w / 2 - 4} ${by - 8} l 4 8 l 4 -8 z" fill="${COLORS.ink}"/>`);
    body.push(text(xFour + w / 2 + 6, by - 20, 'added at x^4', { size: 10 }));
    body.push(poly([[xFour + w / 2, by - 36], [xZero + w / 2, by - 36], [xZero + w / 2, by - 8]], { width: 1.5 }));
    body.push(`<path d="M ${xZero + w / 2 - 4} ${by - 8} l 4 8 l 4 -8 z" fill="${COLORS.ink}"/>`);
    body.push(text(xZero + w / 2 + 6, by - 20, 'subtracted at x^0', { size: 10 }));
    body.push(text(14, by + 64, 'Every clock cycle the trits move one place towards x^8; the register starts at 1 (not 0, so a dead wire of zeros is no frame).', { size: 10, fill: COLORS.dim }));
    body.push(text(14, by + 78, 'Because x^9 = x^4 - 1 in this ring, the trit that falls out of x^8 reappears at x^4 (added) and at x^0 (subtracted). After the frame the', { size: 10, fill: COLORS.dim }));
    body.push(text(14, by + 92, 'chip sends the register with signs turned round, last trit first; a receiver that runs the whole frame through the same register ends at 0.', { size: 10, fill: COLORS.dim }));
    body.push(text(14, by + 114, 'Structure from NetworkPort.NextCheck (src/TernarySim.Machine/Devices/NetworkPort.cs); drawn by hand from that function, not generated from the netlist.', { size: 10, fill: COLORS.dim }));
    pictures.push(['diagram-network-check.svg', document(Math.max(bx + 9 * (w + 14) + 20, 960), by + 130, 'Network frame check register', 'A shift register of nine trits with feedback from the top trit to positions 4 and 0, the check of the network frame.', body.join('\n')), 'network check register, hand-drawn from NetworkPort.NextCheck']);
  }
  return pictures;
}
