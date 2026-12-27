// The small part of Mermaid that the books use, drawn without its library.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { diagram, readDiagram } from '../diagram.mjs';
import { Refusal } from '../refusal.mjs';

test('boxes, arrows and their words', () => {
  const { nodes, edges } = readDiagram('flowchart LR\n    A["one<br/>two"] -->|go| B{is it?}\n    B -- yes --> C[(disk)] --> D\n    B -. maybe .-> D\n    A <--> D\n    C -- by hand --- D\n    D -.guess.-> A\n    A -. never .- C');
  assert.deepEqual([...nodes.values()].map((one) => [one.id, one.shape, one.text]), [['A', 'box', 'one\ntwo'], ['B', 'choice', 'is it?'], ['C', 'store', 'disk'], ['D', 'box', 'D']]);
  assert.deepEqual(edges.map((one) => [one.from, one.to, one.text, one.dotted, one.tip, one.tail]), [
    ['A', 'B', 'go', false, true, false], ['B', 'C', 'yes', false, true, false], ['C', 'D', '', false, true, false], ['B', 'D', 'maybe', true, true, false],
    ['A', 'D', '', false, true, true], ['C', 'D', 'by hand', false, false, false], ['D', 'A', 'guess', true, true, false], ['A', 'C', 'never', true, false, false],
  ]);
});

test('one arrow to several boxes', () => {
  const { edges } = readDiagram('flowchart TD\n A["a & b"] --> B & C["c"]\n B & C --> D');
  assert.deepEqual(edges.map((one) => one.from + one.to), ['AB', 'AC', 'BD', 'CD']);
});

test('the words of the arrows do not lie on each other', () => {
  const svg = String(diagram('stateDiagram-v2\n [*] --> ready: spawn\n ready --> running: schedule()\n running --> ready: slice used up, or yield\n running --> sleeping: sleep_on / sleep_ticks\n sleeping --> ready: wakeup\n running --> waiting: dos_wait\n waiting --> ready: the child ends\n running --> ended: exit, killed, crash\n ended --> [*]: the parent has called dos_wait'));
  const labels = [...svg.matchAll(/<text class="label" x="([\d.]+)" y="([\d.]+)"[^>]*>(.*?)<\/text>/g)].map(([, x, y, inside]) => {
    const lines = [...inside.replace(/<\/tspan>/g, '\n').replace(/<[^>]+>/g, '').trim().split('\n')];
    return { x: Number(x), top: Number(y) - 14, bottom: Number(y) + (lines.length - 1) * 18, half: Math.max(...lines.map((line) => line.length)) * 3.6 };
  });
  assert.equal(labels.length, 9);
  labels.forEach((a, i) => labels.slice(i + 1).forEach((b) => assert.ok(Math.abs(a.x - b.x) >= a.half + b.half - 2 || a.bottom <= b.top + 5 || b.bottom <= a.top + 5, JSON.stringify([a, b]))));
});

test('groups', () => {
  const { groups, nodes } = readDiagram('flowchart TD\n subgraph S["The server"]\n  A --> B\n end\n subgraph Other\n  C\n end\n B --> C');
  assert.deepEqual(groups.map((one) => one.text), ['The server', 'Other']);
  assert.deepEqual([...nodes.values()].map((one) => one.group), [0, 0, 1]);
});

test('an arrow to a group is refused, because it would draw a box beside the group', () => {
  assert.throws(() => readDiagram('flowchart LR\n subgraph S[The server]\n  A\n end\n B --> S'), /group S/);
  assert.throws(() => readDiagram('flowchart LR\n B --> Shared\n subgraph Shared["All"]\n  A\n end'), /group Shared/);
});

test('states', () => {
  const { nodes, edges } = readDiagram('stateDiagram-v2\n    [*] --> ready: spawn\n    ready --> [*]: end, of it');
  assert.deepEqual([...nodes.values()].map((one) => one.shape), ['begin', 'state', 'end']);
  assert.deepEqual(edges.map((one) => one.text), ['spawn', 'end, of it']);
});

test('a drawing has every word, and its boxes do not lie on each other', () => {
  const svg = String(diagram('flowchart LR\n A[alpha] --> B[beta]\n A --> C[gamma]\n B --> D[delta]\n C --> D\n A --> D\n D --> A'));
  for (const word of ['alpha', 'beta', 'gamma', 'delta']) {
    assert.match(svg, new RegExp(`>${word}<`));
  }
  const boxes = [...svg.matchAll(/<rect class="node" x="([\d.-]+)" y="([\d.-]+)" width="([\d.]+)" height="([\d.]+)"/g)].map((match) => match.slice(1).map(Number));
  assert.equal(boxes.length, 4);
  for (const [i, a] of boxes.entries()) {
    for (const b of boxes.slice(i + 1)) {
      assert.ok(a[0] + a[2] <= b[0] || b[0] + b[2] <= a[0] || a[1] + a[3] <= b[1] || b[1] + b[3] <= a[1], 'two boxes overlap');
    }
  }
  assert.match(svg, /<li>alpha → beta<\/li>/);
});

test('who says what to whom', () => {
  const svg = String(diagram('sequenceDiagram\n participant A as client\n participant B as server\n A->>B: OPEN\n B-->>A: OPENED\n A-xB: lost\n Note over A,B: they wait'));
  for (const word of ['client', 'server', 'OPEN', 'OPENED', 'lost', 'they wait']) {
    assert.match(svg, new RegExp(`>${word}<`));
  }
  assert.match(svg, /<li>client → server: OPEN<\/li>/);
});

test('words of a drawing cannot become markup, and what is not known is refused', () => {
  const svg = String(diagram('flowchart LR\n A["<b onclick=x>\'"] -->|"</svg><script>"| B'));
  assert.doesNotMatch(svg, /<b |<script/);
  assert.throws(() => diagram('pie\n "a": 3'), Refusal);
  assert.throws(() => diagram('flowchart LR\n A ==o B'), Refusal);
  assert.throws(() => diagram('flowchart LR\n click A "javascript:alert(1)"'), Refusal);
});
