// The forms of the writers (docs/simulator/book-format.md): from the plain blocks of a page to boxes, exercises with
// their answers, figures, slides, worksheets, quizzes, exams, rubrics and week plans.
import { inline, plain } from './markdown.mjs';

/** Pages on which somebody writes with a pencil. */
export const SHEETS = ['worksheet', 'exam', 'quiz'];
export const LEVELS = ['Start', 'School', 'College', 'Advanced', 'Research'];
export const KINDS = { slides: 'Slides', worksheet: 'Worksheet', quiz: 'Quiz', exam: 'Exam', rubric: 'Rubric', plan: 'Week plan', diploma: 'Diploma', key: 'Answer key' };

const HEAD = {
  __proto__: null,
  level: 'level', kind: 'kind', time: 'time', points: 'points', for: 'for',
  'you need': 'need', 'read it with': 'need', 'you will have': 'have', 'you will learn': 'learn',
};

/** The words at the beginning of a box, and the box they make. */
const BOXES = {
  __proto__: null,
  'try it': 'try',
  'compare with binary': 'binary',
  'binary comparison': 'binary',
  careful: 'careful',
  'for the curious': 'curious',
  exactly: 'curious',
  'look closer': 'curious',
  'for teachers': 'teachers',
  'stop here if you like': 'pause',
  'stop here': 'pause',
  notes: 'notes',
  'in words': 'words',
};

/** The levels a sentence names, as the first and the last of them; null when it names none. */
export function levelsOf(text) {
  const [sentence] = plain(inline(text)).split(/\.(?:\s|$)/);
  if (/^all\b/i.test(sentence)) {
    return [0, LEVELS.length - 1];
  }
  const named = LEVELS.map((level, i) => (new RegExp(`\\b${level}\\b`).test(sentence) ? i : -1)).filter((i) => i >= 0);
  return named.length === 0 ? null : [named[0], named.at(-1)];
}

const lead = (text) => /^\*\*([^*]+?)\*\*\s*/.exec(text);
const isWord = (block, word) => block?.type === 'para' && new RegExp(`^\\*\\*${word}\\.?\\*\\*$`, 'i').test(block.text);
const isAnswers = (block) => (block?.type === 'heading' && /^answers?$/i.test(block.text)) || isWord(block, 'answers?');
const isNext = (block) => block.type === 'para' && /^(\*\*)?Next\b/.test(block.text);

/**
 * @param {object[]} blocks from markdown.mjs
 * @param {{ complain?: (line: number, what: string) => void, teacher?: boolean }} options `teacher`: the page is for teachers only, so answers may stay
 */
export function readPage(blocks, { complain = () => {}, teacher = false } = {}) {
  const [first] = blocks;
  let title = 'Without a name';
  let number = null;
  let rest = blocks;
  if (first?.type === 'heading' && first.level === 1) {
    const parts = /^(\d+[a-z]?\d*)\.\s+(.*)$/.exec(first.text);
    title = parts ? parts[2] : first.text;
    number = parts ? parts[1] : null;
    rest = blocks.slice(1);
  } else {
    complain(first?.line ?? 1, 'a page begins with "# " and its name');
  }
  const { head, after } = readHead(rest, complain);
  const page = { title, number, head, secret: head.kind === 'key' && !teacher, blocks: [], slides: null };
  if (page.secret) {
    complain(first.line, 'an answer key belongs into teacher-keys/, it is left out');
    return page;
  }
  let body = after;
  if (head.kind === 'exam' && !teacher) {
    body = withoutAnswers(body, complain);
  }
  body = figures(boxes(body, head.kind, complain), complain);
  body = exercises(body, head, teacher, complain);
  if (head.kind === 'slides') {
    page.slides = slides(body);
  }
  if (SHEETS.includes(head.kind)) {
    const twice = body.find((one) => one.type === 'para' && /^Name:?\s*_{3}/.test(one.text));
    if (twice) {
      complain(twice.line, 'the page prints lines for the name and the date by itself, leave this one out');
    }
    body = rooms(body, complain);
  }
  if (head.kind === 'rubric' && !body.some((one) => one.type === 'table')) {
    complain(first.line, 'a rubric needs a table: what is looked at in the first column, then one column for each step');
  }
  if (head.kind === 'plan') {
    checkWeeks(body, first.line, complain);
  }
  if (head.kind === 'exam') {
    checkPoints(body, head, first.line, complain);
  }
  page.blocks = body;
  return page;
}

function readHead(blocks, complain) {
  const head = {};
  const others = [];
  let at = 0;
  while (blocks[at]?.type === 'para' && HEAD[/^\*\*([^*:]+):\*\*/.exec(blocks[at].text)?.[1].toLowerCase()] !== undefined) {
    // Null: the line before was a text, not a part of the head.
    let key = null;
    blocks[at].text.split('\n').forEach((line, i) => {
      const [whole, word] = /^\*\*([^*:]+):\*\*\s*/.exec(line) ?? [];
      const known = HEAD[word?.toLowerCase()];
      if (known !== undefined) {
        key = known;
        head[key] = line.slice(whole.length);
      } else if (line.startsWith('**')) {
        if (whole !== undefined) {
          complain(blocks[at].line + i, `"${word}" is not known in the head of a page; known are Level, Kind, Time, Points, For, You need, You will have, You will learn`);
        }
        key = null;
        others.push({ type: 'para', text: line, line: blocks[at].line + i });
      } else if (key === null) {
        others.at(-1).text += `\n${line}`;
      } else {
        head[key] += `\n${line}`;
      }
    });
    at++;
    if (key === 'learn' && head.learn === '' && blocks[at]?.type === 'list') {
      head.learn = blocks[at++].items.map((item) => item.blocks[0]?.text ?? '');
    }
  }
  if (typeof head.learn === 'string') {
    head.learn = [head.learn];
  }
  const line = blocks[0]?.line ?? 1;
  if (head.level !== undefined) {
    head.levels = levelsOf(head.level);
    if (head.levels === null) {
      complain(line, `"${head.level}" names no level; levels are ${LEVELS.join(', ')} or "all"`);
    }
  }
  if (head.kind !== undefined) {
    const words = head.kind.replace(/\.$/, '');
    head.kind = Object.keys(KINDS).find((kind) => KINDS[kind].toLowerCase() === words.toLowerCase());
    if (head.kind === undefined) {
      complain(line, `"${words}" is not a kind of page; kinds are ${Object.values(KINDS).join(', ')}`);
    }
  }
  return { head, after: [...others, ...blocks.slice(at)] };
}

/** An exam in the public book keeps its questions only. */
function withoutAnswers(blocks, complain) {
  const kept = [];
  for (const block of blocks) {
    if (isAnswers(block) || (block.type === 'details' && /answer/i.test(block.summary))) {
      complain(block.line, 'the answers of an exam belong into teacher-keys/, they are left out here');
      if (isAnswers(block)) {
        break;
      }
    } else {
      kept.push(block);
    }
  }
  return kept;
}

function boxes(blocks, kind, complain) {
  return blocks.flatMap((block) => {
    if (block.type === 'list') {
      return [{ ...block, items: block.items.map((item) => ({ ...item, blocks: boxes(item.blocks, kind, complain) })) }];
    }
    if (block.type === 'para' && /^Look closer:\s/.test(block.text)) {
      const text = block.text.replace(/^Look closer:\s*/, '');
      return [{ type: 'box', kind: 'curious', title: 'Look closer', blocks: [{ ...block, text: text[0].toUpperCase() + text.slice(1) }], line: block.line }];
    }
    if (block.type !== 'quote') {
      return [block];
    }
    const [first, ...others] = block.blocks;
    const words = first?.type === 'para' ? lead(first.text) : null;
    if (!words) {
      return [block];
    }
    const [, name, level] = /^(.*?)(?:\s*\(([^)]*)\))?[.:]?$/.exec(words[1]);
    const box = BOXES[name.toLowerCase()] ?? 'plain';
    if (box === 'plain') {
      const meant = Object.keys(BOXES).find((known) => distance(known, name.toLowerCase()) <= 2);
      if (meant) {
        complain(block.line, `"${name}" is not known as a box; "${meant[0].toUpperCase()}${meant.slice(1)}" is`);
      }
    }
    if (box === 'notes' && kind !== 'slides') {
      complain(block.line, 'notes belong to slides; for a chapter there is the box "For teachers"');
    }
    const text = first.text.slice(words[0].length);
    // "Stop here if you like" is a part of its sentence and stays in it.
    const kept = box === 'pause' ? [first] : text === '' ? [] : [{ ...first, text }];
    return [{
      type: 'box', kind: box, title: box === 'pause' ? 'A good place to stop' : name,
      levels: level === undefined ? undefined : (levelsOf(level) ?? undefined), blocks: [...kept, ...boxes(others, kind, complain)], line: block.line,
    }];
  });
}

/** How many letters have to be changed to make one word of the other. */
function distance(a, b) {
  let row = Array.from({ length: b.length + 1 }, (_, i) => i);
  for (let i = 1; i <= a.length; i++) {
    const next = [i];
    for (let j = 1; j <= b.length; j++) {
      next.push(Math.min(row[j] + 1, next[j - 1] + 1, row[j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1)));
    }
    row = next;
  }
  return row[b.length];
}

function figures(blocks, complain) {
  const made = [];
  for (let at = 0; at < blocks.length; at++) {
    const block = blocks[at];
    if (block.type === 'list') {
      made.push({ ...block, items: block.items.map((item) => ({ ...item, blocks: figures(item.blocks, complain) })) });
      continue;
    }
    if (block.type === 'box') {
      made.push({ ...block, blocks: figures(block.blocks, complain) });
      continue;
    }
    const nodes = block.type === 'para' ? inline(block.text) : [];
    const images = nodes.filter((node) => node.type === 'image');
    if (images.length === 0 || nodes.some((node) => node.type !== 'image' && !(node.type === 'text' && node.value.trim() === ''))) {
      made.push(block);
      continue;
    }
    if (images.some((image) => image.alt.trim() === '')) {
      complain(block.line, 'this picture has no words for people who cannot see it: ![what it shows](file)');
    }
    const caption = blocks[at + 1]?.type === 'para' ? /^\*(Figure\b[^:]*:[\s\S]+)\*$/.exec(blocks[at + 1].text)?.[1] : undefined;
    at += caption === undefined ? 0 : 1;
    const next = blocks[at + 1];
    const words = next?.type === 'box' && next.kind === 'words' ? next.blocks : undefined;
    at += words === undefined ? 0 : 1;
    made.push({ type: 'figure', images, caption: caption?.replace(/^Figure:\s*/, ''), words, line: block.line });
  }
  return made;
}

/** "- a) text" */
function choicesOf(blocks) {
  const at = blocks.findIndex((one) => one.type === 'list' && !one.ordered && one.items.every((item) => /^[a-h]\)\s/.test(item.blocks[0]?.text ?? '')));
  if (at < 0) {
    return { blocks };
  }
  return {
    blocks: blocks.filter((_, i) => i !== at),
    choices: blocks[at].items.map((item) => ({ letter: item.blocks[0].text[0], text: item.blocks[0].text.slice(2).trim() })),
  };
}

function question(item) {
  const { blocks, choices } = choicesOf(item.blocks);
  const made = { ...item, blocks };
  if (choices) {
    made.choices = choices;
  }
  const [first, ...others] = blocks;
  if (first?.type === 'para') {
    const level = /^\*?\((Start|School|College|Advanced|Research)\)\*?\s*/.exec(first.text);
    if (level) {
      made.levels = levelsOf(level[1]);
      made.blocks = [{ ...first, text: first.text.slice(level[0].length) }, ...others];
    }
  }
  const points = made.blocks.map((one) => (one.type === 'para' ? /\((\d+) points?\)\s*$/.exec(one.text)?.[1] : undefined)).find(Boolean);
  if (points) {
    made.points = Number(points);
  }
  return made;
}

/** The answers by their numbers, and what stands between and behind them. */
function answersIn(blocks) {
  const answers = new Map();
  const others = [];
  let open = null;
  for (const block of blocks) {
    const bold = block.type === 'para' ? /^\*\*(\d+)\.\*\*\s*/.exec(block.text) : null;
    if (bold) {
      open = [];
      answers.set(Number(bold[1]), { blocks: open, line: block.line });
      const text = block.text.slice(bold[0].length);
      if (text !== '') {
        open.push({ ...block, text });
      }
    } else if (open !== null && !isNext(block)) {
      open.push(block);
    } else if (block.type === 'list' && block.ordered) {
      block.items.forEach((item) => answers.set(item.number, { blocks: item.blocks, line: item.line }));
    } else {
      open = null;
      others.push(block);
    }
  }
  return { answers, others };
}

function exercises(blocks, head, teacher, complain) {
  const wholePage = ['quiz', 'worksheet', 'exam'].includes(head.kind);
  const made = [];
  let begin = 0;
  const asExercises = (from) => {
    for (let i = from; i < made.length; i++) {
      if (made[i].type === 'list' && made[i].ordered) {
        made[i] = { type: 'exercises', items: made[i].items.map(question), line: made[i].line };
      }
    }
    return made.slice(from).filter((one) => one.type === 'exercises').flatMap((one) => one.items);
  };
  for (let at = 0; at < blocks.length; at++) {
    const block = blocks[at];
    if (!isAnswers(block)) {
      if (block.type === 'heading' && !wholePage) {
        begin = made.length;
      }
      made.push(block);
      continue;
    }
    const items = asExercises(begin);
    const level = block.type === 'heading' ? block.level : 0;
    let end = at + 1;
    while (end < blocks.length && !(blocks[end].type === 'heading' && (level === 0 || blocks[end].level <= level))) {
      end++;
    }
    const { answers, others } = answersIn(blocks.slice(at + 1, end));
    const lost = [];
    for (const [number, answer] of answers) {
      const item = items.find((one) => one.number === number && one.answer === undefined);
      if (!item) {
        complain(answer.line, `answer ${number} has no exercise with this number above it`);
        lost.push({ type: 'list', ordered: true, items: [{ number, blocks: answer.blocks, line: answer.line }], line: answer.line });
        continue;
      }
      item.answer = answer.blocks;
      if (item.choices) {
        takeLetter(item, complain);
      }
    }
    if (block.type === 'heading') {
      made.push(block);
    }
    made.push({ type: 'answers', count: answers.size - lost.length, blocks: [...lost, ...others.filter((one) => !isNext(one))], line: block.line });
    made.push(...others.filter(isNext));
    begin = made.length;
    at = end - 1;
  }
  if (wholePage) {
    const items = asExercises(begin).concat(made.filter((one) => one.type === 'exercises').flatMap((one) => one.items));
    if (head.kind === 'quiz') {
      items.filter((item) => item.answer === undefined).forEach((item) => complain(item.line, `question ${item.number} has no answer under ## Answers`));
    }
  }
  return made;
}

/** An answer to a question with choices begins with its letter: "b. Because ..." */
function takeLetter(item, complain) {
  const [first, ...others] = item.answer;
  const letter = first?.type === 'para' ? /^\**([a-h])[.)]\**(?:\s+|$)/.exec(first.text) : null;
  if (!letter || !item.choices.some((choice) => choice.letter === letter[1])) {
    complain(first?.line ?? item.line, `the answer to question ${item.number} has to begin with the letter of one of its choices, for example "a. Because ..."`);
    return;
  }
  item.right = letter[1];
  const text = first.text.slice(letter[0].length);
  item.answer = text === '' ? others : [{ ...first, text }, ...others];
}

function slides(blocks) {
  const made = [{ title: null, blocks: [], notes: [] }];
  for (const block of blocks) {
    if (block.type === 'heading' && block.level === 2) {
      made.push({ title: block.text, id: block.id, blocks: [], notes: [], line: block.line });
    } else if (block.type === 'box' && block.kind === 'notes') {
      made.at(-1).notes.push(...block.blocks);
    } else if (block.type !== 'rule') {
      made.at(-1).blocks.push(block);
    }
  }
  return made;
}

/** "*Room to draw: 6 cm*" */
function rooms(blocks, complain) {
  return blocks.map((block) => {
    if (block.type === 'exercises') {
      return { ...block, items: block.items.map((item) => ({ ...item, blocks: rooms(item.blocks, complain) })) };
    }
    const size = block.type === 'para' ? /^\*Room to draw: (\d+) cm\*$/.exec(block.text)?.[1] : undefined;
    if (size === undefined) {
      return block;
    }
    const cm = Math.min(Number(size), 25);
    if (Number(size) > 25 || cm === 0) {
      complain(block.line, 'room to draw goes from 1 to 25 cm');
    }
    return { type: 'room', cm, line: block.line };
  });
}

function checkPoints(blocks, head, line, complain) {
  const items = blocks.filter((one) => one.type === 'exercises').flatMap((one) => one.items);
  const sum = items.reduce((all, item) => all + (item.points ?? 0), 0);
  items.filter((item) => item.points === undefined).forEach((item) => complain(item.line, `question ${item.number} says no points; end it with (2 points)`));
  if (head.points !== undefined && parseInt(head.points, 10) !== sum) {
    complain(line, `the questions have ${sum} points together, the head says ${head.points}`);
  }
}

function checkWeeks(blocks, line, complain) {
  const table = blocks.find((one) => one.type === 'table' && /^weeks?$/i.test(one.head[0]));
  if (!table) {
    complain(line, 'a week plan needs a table with "Week" as its first column');
    return;
  }
  let wanted = 1;
  for (const [cell] of table.rows) {
    const weeks = [...cell.matchAll(/\d+/g)].map((match) => Number(match[0]));
    if (weeks[0] !== wanted) {
      complain(table.line, `week ${wanted} is missing or not in its place`);
      return;
    }
    wanted = weeks.at(-1) + 1;
  }
}
