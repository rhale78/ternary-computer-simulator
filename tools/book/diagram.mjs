// Draws the part of Mermaid that the books use: flowcharts, states, and who says what to whom. The colours come from
// theme/book.css, so a drawing fits the light and the dark page. Below each one stands the same in words.
import { ownId } from './addresses.mjs';
import { tag } from './html.mjs';
import { Missing } from './refusal.mjs';

const LETTER = 7.3;
const LINE = 18;
const WIDEST = 26;

const cleaned = (text) => text.trim().replace(/^"([\s\S]*)"$/, '$1').replace(/<br\s*\/?>/gi, '\n').replace(/[ \t]+/g, ' ');

/** @param {number} number the drawings of a page are counted, so that each has its own tip for its arrows */
export function diagram(source, number = 1) {
  const tip = ownId(`tip-${number}`);
  return /^\s*sequenceDiagram\b/.test(source) ? conversation(source, tip) : graph(readDiagram(source), tip);
}

/** Nodes, arrows and groups of a flowchart or a diagram of states. */
export function readDiagram(source) {
  const [first, ...lines] = source.split('\n').map((line) => line.trim()).filter((line) => line !== '' && !line.startsWith('%%'));
  const flow = /^flowchart (LR|RL|TD|TB|BT)$/.exec(first ?? '');
  const states = /^stateDiagram(-v2)?$/.test(first ?? '');
  if (!flow && !states) {
    throw new Missing(`a drawing that begins with "${first}" is not known here`);
  }
  const made = { direction: flow ? flow[1] : 'TD', nodes: new Map(), edges: [], groups: [] };
  const inside = [];
  const node = (id, text, shape) => {
    const old = made.nodes.get(id);
    if (!old) {
      made.nodes.set(id, { id, text: text ?? id, shape: shape ?? (states ? 'state' : 'box'), group: inside.at(-1) ?? null });
    } else if (text !== undefined) {
      Object.assign(old, { text, shape });
    }
    return id;
  };
  for (const line of lines) {
    const group = /^subgraph\s+(?:(\w+)\s*\[(.+)\]|(.+))$/.exec(line);
    if (group) {
      made.groups.push({ id: group[1] ?? group[3].trim(), text: cleaned(group[2] ?? group[3]) });
      inside.push(made.groups.length - 1);
    } else if (line === 'end') {
      inside.pop();
    } else if (states) {
      const [, from, to, text = ''] = /^(\[\*\]|\w+)\s*-->\s*(\[\*\]|\w+)\s*(?::\s*(.*))?$/.exec(line) ?? refuse(line);
      const a = from === '[*]' ? node('[begin]', '', 'begin') : node(from);
      const b = to === '[*]' ? node('[end]', '', 'end') : node(to);
      made.edges.push({ from: a, to: b, text: cleaned(text), dotted: false, tip: true, tail: false });
    } else {
      readFlow(line, node, made.edges);
    }
  }
  const lost = made.groups.find((one) => made.nodes.has(one.id));
  if (lost) {
    throw new Missing(`an arrow leads to the group ${lost.id}: let it lead to a box in the group`);
  }
  return made;
}

function refuse(line) {
  throw new Missing(`this line of a drawing is not known here: ${line}`);
}

const SHAPES = [
  [/^\[\(([\s\S]*?)\)\]/, 'store'],
  [/^\(\[([\s\S]*?)\]\)/, 'state'],
  [/^\["([^"]*)"\]/, 'box'],
  [/^\[([^\]]*)\]/, 'box'],
  [/^\{"([^"]*)"\}/, 'choice'],
  [/^\{([^}]*)\}/, 'choice'],
  [/^\(([^)]*)\)/, 'state'],
];

function readFlow(line, node, edges) {
  let rest = line;
  const readNode = () => {
    const id = /^\w+/.exec(rest)?.[0] ?? refuse(line);
    rest = rest.slice(id.length);
    const spaced = rest.trimStart();
    for (const [pattern, shape] of SHAPES) {
      const match = pattern.exec(spaced);
      if (match) {
        rest = spaced.slice(match[0].length);
        return node(id, cleaned(match[1]), shape);
      }
    }
    return node(id);
  };
  /** "A & B" */
  const readNodes = () => {
    const ids = [readNode()];
    for (let more = /^\s*&\s*/.exec(rest); more; more = /^\s*&\s*/.exec(rest)) {
      rest = rest.slice(more[0].length);
      ids.push(readNode());
    }
    return ids;
  };
  let from = readNodes();
  while (rest.trim() !== '') {
    rest = rest.trimStart();
    const words = /^(<?)(?:(--)\s+(.+?)\s+(-->|---)|(-\.)\s*(.+?)\s*(\.->|\.-))\s*/.exec(rest);
    const plain = /^(<?)(-->|---|-\.->|-\.-)\s*(?:\|([^|]*)\|)?\s*/.exec(rest);
    const arrow = plain ?? words ?? refuse(line);
    rest = rest.slice(arrow[0].length);
    const to = readNodes();
    const kind = {
      text: cleaned((plain ? plain[3] : (words[3] ?? words[6])) ?? ''), dotted: arrow[0].includes('-.'),
      tip: (plain ? plain[2] : (words[4] ?? words[7])).endsWith('>'), tail: arrow[1] === '<',
    };
    from.forEach((a) => to.forEach((b) => edges.push({ from: a, to: b, ...kind })));
    from = to;
  }
}

/** Breaks long lines, so that a box does not get wider than a hand. */
function wrapped(text, most = WIDEST) {
  return text.split('\n').flatMap((line) => {
    const lines = [''];
    for (const word of line.split(' ')) {
      if (lines.at(-1) !== '' && lines.at(-1).length + word.length + 1 > most) {
        lines.push('');
      }
      lines[lines.length - 1] += (lines.at(-1) === '' ? '' : ' ') + word;
    }
    return lines;
  });
}

const widthOf = (lines) => Math.max(...lines.map((line) => line.length)) * LETTER;

function graph(read, tip) {
  const across = read.direction === 'LR' || read.direction === 'RL';
  let best = clearest(read, across, tip);
  if (best.width > 760) {
    // A page is higher than wide, a telephone even more.
    const other = clearest(read, !across, tip);
    best = other.width < best.width ? other : best;
  }
  const said = read.edges.map((edge) => {
    const name = (id) => read.nodes.get(id).text.replace(/\n/g, ', ') || (id === '[begin]' ? 'begin' : 'end');
    return `${name(edge.from)} ${edge.tail ? '↔' : edge.tip ? '→' : 'and'} ${name(edge.to)}${edge.text === '' ? '' : `: ${edge.text.replace(/\n/g, ' ')}`}`;
  });
  return framed(best, said, tip);
}

/** Gives a drawing more room until no word lies on another one. */
function clearest(read, across, tip) {
  let best = null;
  for (const loose of [1, 1.35, 1.8, 2.4]) {
    const made = arranged(read, across, tip, loose);
    if (best === null || made.covered < best.covered) {
      best = made;
    }
    if (best.covered === 0) {
      break;
    }
  }
  return best;
}

function framed({ width, height, body }, said, tip) {
  const w = Math.ceil(width);
  const h = Math.ceil(height);
  const head = tag('marker', { id: tip, viewBox: '0 0 8 8', refX: 7.5, refY: 4, markerWidth: 8, markerHeight: 8, orient: 'auto-start-reverse' }, tag('path', { class: 'tip', d: 'M0 .5 8 4 0 7.5z' }));
  return tag('figure', { class: 'diagram' },
    tag('div', { class: 'scroll' }, tag('svg', { viewBox: `0 0 ${w} ${h}`, width: w, height: h, role: 'img', 'aria-label': 'Drawing with arrows. The same in words is below it.' }, tag('defs', {}, head), body)),
    tag('details', { class: 'words' }, tag('summary', {}, 'This drawing in words'), tag('ul', {}, said.map((one) => tag('li', {}, one)))));
}

/** Puts the nodes into ranks along the arrows. `across`: the ranks go from left to right, otherwise from the top down. */
function arranged(read, across, tip, loose) {
  const cells = [...read.nodes.values()].map((node) => {
    const lines = wrapped(node.text);
    const dot = node.shape === 'begin' || node.shape === 'end';
    const more = node.shape === 'choice' ? 1.35 : 1;
    const width = dot ? 18 : Math.max(48, (widthOf(lines) + 24) * more);
    const height = dot ? 18 : (lines.length * LINE + 16) * (node.shape === 'choice' ? 1.5 : 1) + (node.shape === 'store' ? 10 : 0);
    return { ...node, lines, width, height, rank: 0, along: across ? width : height, over: across ? height : width };
  });
  const byId = new Map(cells.map((cell) => [cell.id, cell]));
  const links = read.edges.map((edge) => ({ edge, from: byId.get(edge.from), to: byId.get(edge.to) }));
  rank(cells, links);

  // An arrow over several ranks gets a small stop in each, so that it goes around the boxes in between.
  const stops = [];
  for (const link of links) {
    const [low, high] = link.from.rank <= link.to.rank ? [link.from, link.to] : [link.to, link.from];
    link.way = [low];
    for (let r = low.rank + 1; r < high.rank; r++) {
      const stop = { stop: true, rank: r, along: 0, over: 14, group: low.group === high.group ? low.group : null };
      stops.push(stop);
      link.way.push(stop);
    }
    link.way.push(high);
  }
  const all = [...cells, ...stops];
  const ranks = [];
  all.forEach((cell) => (ranks[cell.rank] ??= []).push(cell));
  const near = new Map(all.map((cell) => [cell, []]));
  links.forEach(({ way }) => way.slice(1).forEach((cell, i) => {
    near.get(cell).push(way[i]);
    near.get(way[i]).push(cell);
  }));

  // Every group has a lane for itself, so its frame holds nothing else.
  const lanes = [...new Set(all.map((cell) => cell.group))].sort((a, b) => laneRank(all, a) - laneRank(all, b));
  all.forEach((cell) => (cell.lane = lanes.indexOf(cell.group)));
  ranks.forEach((row) => row.forEach((cell, i) => (cell.at = i)));
  const mean = (list, value) => list.reduce((sum, one) => sum + value(one), 0) / list.length;
  for (let round = 0; round < 12; round++) {
    const order = round % 2 === 0 ? ranks : [...ranks].reverse();
    for (const row of order) {
      row.forEach((cell) => {
        const beside = near.get(cell).filter((one) => (round % 2 === 0 ? one.rank < cell.rank : one.rank > cell.rank));
        cell.wish = beside.length ? mean(beside, (one) => one.at) : cell.at;
      });
      row.sort((a, b) => a.lane - b.lane || a.wish - b.wish).forEach((cell, i) => (cell.at = i));
    }
  }

  const GAP = 26 * loose;
  ranks.forEach((row) => row.reduce((from, cell) => ((cell.mid = from + cell.over / 2), from + cell.over + GAP), 0));
  for (let round = 0; round < 40; round++) {
    for (const row of round % 2 === 0 ? ranks : [...ranks].reverse()) {
      row.forEach((cell) => (cell.wish = near.get(cell).length ? mean(near.get(cell), (one) => one.mid) : cell.mid));
      settle(row, GAP);
    }
  }
  spreadLanes(all, lanes.length, read.groups.length > 0);

  // How far the ranks are from each other: room for the words on the arrows
  const words = (link) => wrapped(link.edge.text, across ? 18 : 30);
  const gaps = ranks.map((_, r) => {
    const passing = links.filter((link) => link.way[0].rank === r && link.edge.text !== '');
    const room = passing.map((link) => (across ? widthOf(words(link)) + 34 : words(link).length * LINE + 34));
    return Math.max(read.groups.length ? 56 : 44, ...room) * loose;
  });
  let start = read.groups.length ? 40 : 6;
  ranks.forEach((row, r) => {
    const size = Math.max(...row.map((cell) => cell.along));
    row.forEach((cell) => (cell.main = start + size / 2));
    start += size + gaps[r];
  });
  const long = start - gaps.at(-1) + (read.groups.length ? 24 : 6);
  const wide = Math.max(...all.map((cell) => cell.mid + cell.over / 2)) + (read.groups.length ? 24 : 6);
  const flip = read.direction === 'BT' || (across && read.direction === 'RL');
  const place = (main, mid) => (across ? [flip ? long - main : main, mid] : [mid, flip ? long - main : main]);
  all.forEach((cell) => ([cell.x, cell.y] = place(cell.main, cell.mid)));

  const parts = [];
  const groupsRight = [];
  read.groups.forEach((group, i) => {
    const mine = cells.filter((cell) => cell.group === i);
    if (mine.length) {
      const [left, top] = [Math.min(...mine.map((cell) => cell.x - cell.width / 2)) - 16, Math.min(...mine.map((cell) => cell.y - cell.height / 2)) - 30];
      const right = Math.max(...mine.map((cell) => cell.x + cell.width / 2), left + group.text.length * LETTER + 8) + 16;
      const bottom = Math.max(...mine.map((cell) => cell.y + cell.height / 2)) + 14;
      parts.push(tag('rect', { class: 'group', ...box(left, top, right - left, bottom - top), rx: 6 }), tag('text', { class: 'group-name', x: num(left + 10), y: num(top + 18) }, group.text));
      groupsRight.push(right + 4);
    }
  });
  parts.push(...links.map((link) => arrow(link, links, across, flip, tip)));
  const covered = placeLabels(links.filter((link) => link.edge.text !== ''), cells, words);
  parts.push(...cells.map(drawnNode));
  parts.push(...links.map((link) => link.label));
  // Words beside the outermost arrow may reach over the edge.
  const labels = links.filter((link) => link.edge.text !== '').map((link) => [link.at[0] - widthOf(words(link)) / 2, link.at[0] + widthOf(words(link)) / 2]);
  const left = Math.min(0, ...labels.map(([a]) => a - 4));
  const right = Math.max(across ? long : wide, ...labels.map(([, b]) => b + 4), ...groupsRight);
  return { covered, width: right - left, height: across ? wide : long, body: tag('g', { transform: `translate(${num(-left)} 0)` }, parts) };
}

const laneRank = (all, group) => {
  const mine = all.filter((cell) => cell.group === group);
  return mine.reduce((sum, cell) => sum + cell.rank, 0) / mine.length;
};

/** The longest way decides. Arrows that close a circle count backwards. */
function rank(cells, links) {
  const state = new Map();
  const next = new Map(cells.map((cell) => [cell, []]));
  links.forEach((link) => next.get(link.from).push(link));
  const visit = (cell) => {
    state.set(cell, 'open');
    for (const link of next.get(cell)) {
      if (link.to === cell) {
        link.loop = true;
      } else if (state.get(link.to) === 'open') {
        link.back = true;
      } else if (!state.has(link.to)) {
        visit(link.to);
      }
    }
    state.set(cell, 'done');
  };
  cells.forEach((cell) => state.has(cell) || visit(cell));
  for (let round = 0; round < cells.length; round++) {
    for (const link of links) {
      if (!link.loop) {
        const [a, b] = link.back ? [link.to, link.from] : [link.from, link.to];
        b.rank = Math.max(b.rank, a.rank + 1);
      }
    }
  }
}

/** Moves the cells of a rank as near to their wishes as their order and the gaps allow. */
function settle(row, gap) {
  const need = (a, b) => (a.over + b.over) / 2 + (a.stop && b.stop ? 8 : gap);
  const forth = [];
  row.forEach((cell, i) => (forth[i] = i === 0 ? cell.wish : Math.max(cell.wish, forth[i - 1] + need(row[i - 1], cell))));
  const back = [];
  for (let i = row.length - 1; i >= 0; i--) {
    back[i] = i === row.length - 1 ? row[i].wish : Math.min(row[i].wish, back[i + 1] - need(row[i], row[i + 1]));
  }
  row.forEach((cell, i) => (cell.mid = (forth[i] + back[i]) / 2));
  for (let i = 1; i < row.length; i++) {
    row[i].mid = Math.max(row[i].mid, row[i - 1].mid + need(row[i - 1], row[i]));
  }
}

function spreadLanes(all, count, framed) {
  let start = framed ? 24 : 6;
  for (let lane = 0; lane < count; lane++) {
    const mine = all.filter((cell) => cell.lane === lane);
    const low = Math.min(...mine.map((cell) => cell.mid - cell.over / 2));
    const high = Math.max(...mine.map((cell) => cell.mid + cell.over / 2));
    const move = start + (framed ? 14 : 0) - low;
    mine.forEach((cell) => (cell.mid += move));
    start = high + move + (framed ? 48 : 26);
  }
}

const num = (value) => String(Math.round(value * 10) / 10);
const box = (x, y, width, height) => ({ x: num(x), y: num(y), width: num(width), height: num(height) });

const writing = (lines, x, y, name) => {
  const top = y - ((lines.length - 1) * LINE) / 2 + 5;
  return tag('text', { class: name, x: num(x), y: num(top), 'text-anchor': 'middle' }, lines.length === 1 ? lines : lines.map((line, i) => tag('tspan', { x: num(x), y: num(top + i * LINE) }, line)));
};

function drawnNode(cell) {
  const { x, y, width, height, lines, shape } = cell;
  const [left, top] = [x - width / 2, y - height / 2];
  if (shape === 'begin' || shape === 'end') {
    return tag('circle', { class: shape, cx: num(x), cy: num(y), r: 8 });
  }
  if (shape === 'choice') {
    return [tag('path', { class: 'node', d: `M${num(x)} ${num(top)} ${num(left + width)} ${num(y)} ${num(x)} ${num(top + height)} ${num(left)} ${num(y)}z` }), writing(lines, x, y, 'word')];
  }
  if (shape === 'store') {
    const curve = `${num(width / 2)} 7 0 0`;
    return [
      tag('path', { class: 'node', d: `M${num(left)} ${num(top + 7)}a${curve} 1 ${num(width)} 0v${num(height - 14)}a${curve} 1 ${num(-width)} 0z` }),
      tag('path', { class: 'rim', d: `M${num(left)} ${num(top + 7)}a${curve} 0 ${num(width)} 0` }), writing(lines, x, y + 5, 'word'),
    ];
  }
  return [tag('rect', { class: 'node', ...box(left, top, width, height), rx: shape === 'state' ? num(height / 2) : 4 }), writing(lines, x, y, 'word')];
}

/**
 * Puts the words of every arrow on its line, where they cover the least of other words and of boxes, as near to the middle as that allows.
 * @returns {number} how much is still covered
 */
function placeLabels(links, cells, words) {
  const taken = cells.map((cell) => ({ x: cell.x, y: cell.y, width: cell.width, height: cell.height }));
  const over = (a, b) => Math.max(0, (a.width + b.width) / 2 - Math.abs(a.x - b.x)) * Math.max(0, (a.height + b.height) / 2 - Math.abs(a.y - b.y));
  let covered = 0;
  for (const link of [...links].sort((a, b) => a.curve.length - b.curve.length)) {
    const lines = words(link);
    const size = { width: widthOf(lines) + 6, height: lines.length * LINE };
    let best = null;
    for (let step = 0; step <= 40; step++) {
      // 0, then a little to both sides of the middle
      const share = 0.5 + (step % 2 ? 1 : -1) * Math.ceil(step / 2) * 0.0225;
      const along = share * link.curve.length;
      const piece = Math.min(link.curve.length - 1, Math.floor(along));
      const [x, y] = link.curve[piece](along - piece);
      const spot = { x, y, ...size };
      const hidden = taken.reduce((sum, one) => sum + over(spot, one), 0);
      if (best === null || hidden < best.hidden - 1) {
        best = { spot, hidden };
      }
    }
    taken.push(best.spot);
    covered += best.hidden;
    link.at = [best.spot.x, best.spot.y];
    link.label = writing(lines, ...link.at, 'label');
  }
  return covered;
}

/** A soft line through the stops. Several arrows at one side of a box are spread over it. */
function arrow(link, links, across, flip, tip) {
  const { edge, way } = link;
  const sign = flip ? -1 : 1;
  const main = across ? 'x' : 'y';
  const other = across ? 'y' : 'x';
  const size = across ? 'width' : 'height';
  if (link.loop) {
    const cell = link.from;
    link.curve = [() => [cell.x + cell.width / 2 + 24, cell.y - cell.height / 2 - 14]];
    return tag('path', { class: 'arrow', d: `M${num(cell.x + cell.width / 2 - 10)} ${num(cell.y - cell.height / 2)}c0 -26 34 -26 10 ${num(cell.height / 2 - 4)}`, 'marker-end': `url(#${tip})` });
  }
  const port = (cell, neighbour, leaves) => {
    const beside = links
      .filter((one) => !one.loop)
      .flatMap((one) => (leaves ? (one.way[0] === cell ? [{ one, to: one.way[1] }] : []) : one.way.at(-1) === cell ? [{ one, to: one.way.at(-2) }] : []))
      .sort((a, b) => a.to[other] - b.to[other] || links.indexOf(a.one) - links.indexOf(b.one));
    const i = beside.findIndex((entry) => entry.one === link);
    const room = Math.min((cell.shape === 'choice' ? 0.3 : 0.7) * (across ? cell.height : cell.width), 46 * (beside.length - 1));
    const shift = beside.length < 2 ? 0 : (i / (beside.length - 1) - 0.5) * room;
    const point = { [main]: cell[main] + ((leaves ? sign : -sign) * cell[size]) / 2, [other]: cell[other] + shift };
    if (cell.shape === 'choice') {
      point[main] -= (leaves ? sign : -sign) * (Math.abs(shift) / ((across ? cell.height : cell.width) / 2)) * (cell[size] / 2);
    }
    return point;
  };
  const points = [port(way[0], way[1], true), ...way.slice(1, -1), port(way.at(-1), way.at(-2), false)];
  link.curve = [];
  let path = `M${num(points[0].x)} ${num(points[0].y)}`;
  for (let i = 1; i < points.length; i++) {
    const [a, b] = [points[i - 1], points[i]];
    const half = (b[main] - a[main]) / 2;
    const one = { [main]: a[main] + half, [other]: a[other] };
    const two = { [main]: b[main] - half, [other]: b[other] };
    link.curve.push((t) => ['x', 'y'].map((axis) => (1 - t) ** 3 * a[axis] + 3 * (1 - t) ** 2 * t * one[axis] + 3 * (1 - t) * t ** 2 * two[axis] + t ** 3 * b[axis]));
    path += `C${num(one.x)} ${num(one.y)} ${num(two.x)} ${num(two.y)} ${num(b.x)} ${num(b.y)}`;
  }
  const forward = way[0] === link.from;
  return tag('path', {
    class: edge.dotted ? 'arrow dotted' : 'arrow', d: path,
    'marker-end': (forward ? edge.tip : edge.tail) && `url(#${tip})`, 'marker-start': (forward ? edge.tail : edge.tip) && `url(#${tip})`,
  });
}

function conversation(source, tip) {
  const names = new Map();
  const rows = [];
  const who = (id) => {
    if (!names.has(id)) {
      names.set(id, id);
    }
    return id;
  };
  for (const line of source.split('\n').map((one) => one.trim()).filter((one) => one !== '' && !one.startsWith('%%')).slice(1)) {
    const person = /^participant\s+(\w+)(?:\s+as\s+(.+))?$/.exec(line);
    const note = /^Note over\s+(\w+)(?:\s*,\s*(\w+))?\s*:\s*(.+)$/.exec(line);
    const said = /^(\w+)\s*(-->>|->>|--x|-x)\s*(\w+)\s*:\s*(.+)$/.exec(line);
    if (person) {
      names.set(person[1], cleaned(person[2] ?? person[1]));
    } else if (note) {
      rows.push({ note: true, from: who(note[1]), to: who(note[2] ?? note[1]), text: cleaned(note[3]) });
    } else if (said) {
      rows.push({ from: who(said[1]), to: who(said[3]), dotted: said[2].startsWith('--'), lost: said[2].endsWith('x'), text: cleaned(said[4]) });
    } else {
      refuse(line);
    }
  }
  const ids = [...names.keys()];
  const apart = Math.max(190, Math.min(300, 620 / Math.max(1, ids.length - 1)));
  const letters = Math.floor((apart - 24) / LETTER);
  const heads = ids.map((id) => wrapped(names.get(id), 20));
  const edge = Math.max(widthOf(heads[0]), widthOf(heads.at(-1)), apart * 0.7) / 2 + 16;
  const at = new Map(ids.map((id, i) => [id, edge + i * apart]));
  const tall = Math.max(...heads.map((lines) => lines.length)) * LINE + 16;
  const parts = [];
  let y = tall + 14;
  for (const row of rows) {
    const [a, b] = [at.get(row.from), at.get(row.to)];
    const span = Math.max(1, Math.abs(ids.indexOf(row.from) - ids.indexOf(row.to)));
    const lines = wrapped(row.text, letters * span + (row.note ? 0 : -2));
    const high = lines.length * LINE;
    if (row.note) {
      const width = Math.max(Math.abs(a - b) + 40, widthOf(lines) + 20);
      parts.push(tag('rect', { class: 'note', ...box((a + b) / 2 - width / 2, y, width, high + 10), rx: 3 }), writing(lines, (a + b) / 2, y + high / 2 + 4, 'word'));
      y += high + 24;
    } else {
      y += high + 6;
      const end = row.lost ? b + Math.sign(a - b) * 26 : b;
      parts.push(tag('path', { class: row.dotted ? 'arrow dotted' : 'arrow', d: `M${num(a)} ${num(y)}H${num(end)}`, 'marker-end': !row.lost && `url(#${tip})` }));
      if (row.lost) {
        parts.push(tag('path', { class: 'arrow', d: `M${num(end - 5)} ${num(y - 5)}l10 10m0 -10l-10 10` }));
      }
      parts.push(writing(lines, (a + b) / 2, y - high / 2 - 3, 'label'));
      y += 16;
    }
  }
  const width = edge * 2 + apart * (ids.length - 1);
  const lives = ids.map((id, i) => [
    tag('path', { class: 'life', d: `M${num(at.get(id))} ${num(tall)}V${num(y)}` }),
    tag('rect', { class: 'node', ...box(at.get(id) - widthOf(heads[i]) / 2 - 12, 4, widthOf(heads[i]) + 24, tall - 4), rx: 4 }), writing(heads[i], at.get(id), tall / 2 + 2, 'word'),
  ]);
  const said = rows.map((row) => (row.note ? `${names.get(row.from)}${row.to === row.from ? '' : ` and ${names.get(row.to)}`}: ${row.text}` : `${names.get(row.from)} → ${names.get(row.to)}: ${row.text}${row.lost ? ' (does not arrive)' : ''}`));
  return framed({ width, height: y + 6, body: [lives, parts] }, said, tip);
}
