// node --test tools/book-schematics/schematics.test.mjs
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseModules } from './verilog.mjs';
import { moduleDiagram, placeName } from './modules.mjs';
import { wrapCaption } from './waves.mjs';
import { textWidth } from './svg.mjs';

const CELLS = `
module T3_OR2 (
    input wire [1:0] A, // 1 trit
    input wire [1:0] B, // 1 trit
    output wire [1:0] Y // 1 trit
);
endmodule
module T3_DFFRN (
    input wire [1:0] D, // 1 trit
    input wire [1:0] RST, // 1 trit
    input wire [1:0] CLK, // 1 trit
    output reg [1:0] Q // 1 trit
);
endmodule
module Keeper (
    input wire [1:0] LINE, // 1 trit
    input wire [1:0] SET, // 1 trit
    input wire [1:0] RST, // 1 trit
    input wire [1:0] CLK, // 1 trit
    output wire [1:0] PENDING, // 1 trit
    output wire [1:0] ACTIVE // 1 trit
);
    wire [1:0] first;
    wire [1:0] next;
    T3_OR2 a (.A(SET), .B(PENDING), .Y(first));
    T3_OR2 b (.A(LINE), .B(first), .Y(next));
    T3_DFFRN pending (.D(next), .RST(RST), .CLK(CLK), .Q(PENDING));
    T3_OR2 c (.A(PENDING), .B(LINE), .Y(ACTIVE));
    T3_DFFRN other (.D(LINE), .RST(RST), .CLK(CLK), .Q());
endmodule
`;
const defs = parseModules(CELLS);
const { svg } = moduleDiagram(new Map(defs).get('Keeper'), new Map(defs));
const texts = [...svg.matchAll(/<text([^>]*)>([^<]*)<\/text>/g)].map(([, a, words]) => ({ words, x: +/ x="([^"]*)"/.exec(a)[1], y: +/ y="([^"]*)"/.exec(a)[1], end: a.includes('"end"'), start: !/text-anchor/.test(a), size: +(/font-size="([^"]*)"/.exec(a)?.[1] ?? 11) }));

test('the output of a flip-flop is an output, although Verilog calls it reg', () => {
  assert.equal(new Map(defs).get('T3_DFFRN').ports.find((one) => one.name === 'Q')?.dir, 'output');
  assert.ok(texts.some((one) => one.words === 'Q' && one.end), 'Q stands on the right side of its box');
  assert.ok(texts.filter((one) => one.words.startsWith('PENDING')).length >= 3, 'the wire back has its name at both ends');
});

test('no wire runs through the name of another wire', () => {
  const ways = [...svg.matchAll(/<(?:polyline|path)[^>]*(?:points|d)="([^"]*)"/g)].map(([, way]) => [...way.matchAll(/(-?[\d.]+)[ ,]+(-?[\d.]+)/g)].map(([, x, y]) => [+x, +y]));
  assert.ok(ways.length > 0);
  const hit = [];
  for (const one of texts.filter((t) => t.size === 9 && / \[1\]$/.test(t.words))) {
    const wide = one.words.length * 5;
    const [left, right] = one.end ? [one.x - wide, one.x] : [one.x, one.x + wide];
    for (const way of ways) {
      for (let i = 1; i < way.length; i++) {
        const [[ax, ay], [bx, by]] = [way[i - 1], way[i]];
        if (Math.max(ax, bx) > left && Math.min(ax, bx) < right && Math.max(ay, by) > one.y - 7 && Math.min(ay, by) < one.y) {
          hit.push(one.words);
        }
      }
    }
  }
  assert.deepEqual(hit, []);
});

// Added 2026-12-27: bus names sat on top of other names (memoryWriteback_LOADED on ..._RESULT in the core drawing).
test('a wire name in the middle of a wire moves away from a name that is already there', () => {
  const taken = [{ words: 'result [18]', x: 100, y: 50, anchor: 'start' }];
  const free = placeName({ words: 'loaded [18]', x: 120, above: 50, below: 62 }, taken);
  assert.equal(free.y, 62);
  assert.equal(placeName({ words: 'loaded [18]', x: 120, above: 90, below: 102 }, taken).y, 90);
});

// Added 2026-12-27: the caption under the bus transactions was cut off at the right edge.
test('a long caption is broken into lines that fit the drawing', () => {
  const words = 'SIZE: one tryte, one word. '.repeat(12).trim();
  const lines = wrapCaption(words, 820);
  assert.ok(lines.length > 1);
  assert.ok(lines.every((one) => textWidth(one, 10) <= 820 - 28));
  assert.equal(lines.join(' '), words);
});

const namesOf = (drawing) => [...drawing.matchAll(/<text x="([^"]*)" y="([^"]*)"[^>]*>([^<]*)<\/text>/g)].map(([, x, y, words]) => ({ at: `${x},${y}`, words }));

test('several wires at one pin have one name between them, and one wire is drawn once', () => {
  const more = new Map(parseModules(`${CELLS}
module Joined (
    input wire [1:0] ONE, // 1 trit
    input wire [1:0] TWO, // 1 trit
    input wire [1:0] THREE, // 1 trit
    inout wire [1:0] D, // 1 trit
    output wire [1:0] OUT // 1 trit
);
    wire [1:0] first;
    Keeper a (.LINE({ONE, TWO, THREE}), .SET(ONE), .RST(TWO), .CLK(D), .PENDING(first));
    Keeper b (.LINE({first, first}), .SET(ONE), .RST(TWO), .CLK(THREE), .PENDING(OUT));
endmodule
`));
  const drawn = moduleDiagram(more.get('Joined'), more).svg;
  const names = namesOf(drawn);
  assert.equal(new Set(names.map((one) => one.at)).size, names.length, 'two names on one spot');
  assert.ok(names.some((one) => /ONE.*2 more/.test(one.words)), names.map((one) => one.words).join(' | '));
  assert.ok(names.filter((one) => one.words === 'D [1]').length >= 1, 'the shared wire has its name at its pin');
  const ways = [...drawn.matchAll(/points="([^"]*)"/g)].map(([, way]) => way.split(' ').at(-1) + way.split(' ')[0]);
  assert.equal(new Set(ways).size, ways.length);
});

test('a chip without inner parts is a box with its pins', () => {
  const some = new Map(parseModules('module Bank (\n    input wire [1:0] ROW, // 1 trit\n    output reg [1:0] Q // 1 trit\n);\nendmodule\n'));
  const { svg: drawn, instances } = moduleDiagram(some.get('Bank'), some, { title: 'A bank' });
  assert.equal(instances, 0);
  assert.ok(namesOf(drawn).filter((one) => one.words === 'ROW').length === 2 && namesOf(drawn).filter((one) => one.words === 'Q').length === 2, 'each pin stands at the box, too');
});
