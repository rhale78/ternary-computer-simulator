// The plain forms of the writers: what stands in the Markdown, and what the book makes of it.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { parse } from '../markdown.mjs';
import { levelsOf, readPage } from '../forms.mjs';

function page(text, more = {}) {
  const complaints = [];
  const say = (line, what) => complaints.push(`${line}: ${what}`);
  return { ...readPage(parse(text, say), { complain: say, ...more }), complaints };
}
const types = (blocks) => blocks.map((one) => (one.type === 'box' ? `box:${one.kind}` : one.type));

test('levels in a sentence', () => {
  assert.deepEqual(levelsOf('Start (age 8 to 11).'), [0, 0]);
  assert.deepEqual(levelsOf('Start for section 1, School to section 5, Advanced after that.'), [0, 3]);
  assert.deepEqual(levelsOf('School (12 to 17). The boxes are for College.'), [1, 1]);
  assert.deepEqual(levelsOf('College to Research'), [2, 4]);
  assert.deepEqual(levelsOf('all. Print it.'), [0, 4]);
  assert.equal(levelsOf('for everybody'), null);
});

test('what the head does not know stays as a text', () => {
  const { head, blocks, complaints } = page('# A\n\n**Level:** Start.\n**Where it is from.** A book,\nan old one.\n\nText.');
  assert.deepEqual(complaints, []);
  assert.equal(head.level, 'Start.');
  assert.deepEqual(blocks.map((one) => [one.text, one.line]), [['**Where it is from.** A book,\nan old one.', 4], ['Text.', 7]]);
  const odd = page('# A\n\n**Level:** Start.\n**Colour:** red.');
  assert.match(odd.complaints[0], /^4: "Colour" is not known in the head/);
  assert.equal(odd.blocks[0].text, '**Colour:** red.');
});

test('the head of a chapter', () => {
  const { title, number, head, blocks, complaints } = page(
    '# 9b. The balance scale\n\n**Level:** Start (age 8 to 11).\n**You need:** a pencil,\nand coins.\n**You will learn:**\n\n* to weigh\n* to write\n\n## First\n\nText.',
  );
  assert.deepEqual(complaints, []);
  assert.deepEqual([title, number], ['The balance scale', '9b']);
  assert.deepEqual(head.levels, [0, 0]);
  assert.equal(head.need, 'a pencil,\nand coins.');
  assert.deepEqual(head.learn, ['to weigh', 'to write']);
  assert.deepEqual(types(blocks), ['heading', 'para']);
});

test('a word in the head that is not known, and a level that is none, are reported', () => {
  assert.match(page('# A\n\n**Level:** Start\n**You ned:** b').complaints[0], /You ned/);
  assert.match(page('# A\n\n**Level:** Beginners').complaints[0], /Beginners/);
  assert.match(page('# A\n\n**Kind:** Slide').complaints[0], /Slide/);
  assert.match(page('no title').complaints[0], /begins with/);
});

test('boxes', () => {
  const text = '# A\n\n> **Try it.** Lift it.\n\n> **Compare with binary.** Two.\n\n> **Careful.** Hot.\n\n> **For the curious (College).** Why?\n>\n> * a\n\n> **For teachers.** Ask.\n\n'
    + '> **Stop here if you like.** You know it.\n\n> **Stop here** if you like: it is over.\n\n> **Exactly (Advanced).** So.\n\n> **Claim.** It holds.\n\n> a plain quote\n\nLook closer: the space.';
  const { blocks, complaints } = page(text);
  assert.deepEqual(complaints, []);
  assert.deepEqual(types(blocks), ['box:try', 'box:binary', 'box:careful', 'box:curious', 'box:teachers', 'box:pause', 'box:pause', 'box:curious', 'box:plain', 'quote', 'box:curious']);
  assert.deepEqual([blocks[3].title, blocks[3].levels, types(blocks[3].blocks)], ['For the curious', [2, 2], ['para', 'list']]);
  assert.equal(blocks[0].blocks[0].text, 'Lift it.');
  assert.equal(blocks[6].blocks[0].text, '**Stop here** if you like: it is over.');
  assert.deepEqual([blocks[8].title, blocks[10].title, blocks[10].blocks[0].text], ['Claim', 'Look closer', 'The space.']);
});

test('a box with a typing mistake in its name is reported', () => {
  assert.match(page('# A\n\n> **Carefull.** Hot.').complaints[0], /Careful/);
});

test('answers go under their exercises', () => {
  const { blocks, complaints } = page('# A\n\n## Exercises\n\n1. One?\n2. (College) Two?\n3. *(School)* Three?\n\n## Answers\n\n1. Yes.\n2. No.\n\n   Because.\n\nRace: 38.\n\nNext: [B](b.md).');
  assert.deepEqual(complaints, []);
  assert.deepEqual(types(blocks), ['heading', 'exercises', 'heading', 'answers', 'para']);
  const { items } = blocks[1];
  assert.deepEqual(items.map((one) => one.answer?.length), [1, 2, undefined]);
  assert.deepEqual(items.map((one) => one.levels), [undefined, [2, 2], [1, 1]]);
  assert.equal(items[1].blocks[0].text, 'Two?');
  assert.equal(blocks[3].blocks[0].text, 'Race: 38.');
});

test('answers with a bold number and code, under a bold word instead of a heading', () => {
  const { blocks, complaints } = page('# A\n\n## Exercises\n\n1. One?\n2. Two?\n\n**Answers**\n\n**1.**\n\n```c\nx\n```\n\n**2.** Two.\n\nMore.\n\n## After\n\nEnd');
  assert.deepEqual(complaints, []);
  assert.deepEqual(blocks[1].items.map((one) => types(one.answer)), [['code'], ['para', 'para']]);
  assert.deepEqual(types(blocks), ['heading', 'exercises', 'answers', 'heading', 'para']);
});

test('an answer without an exercise is reported and not lost', () => {
  const { blocks, complaints } = page('# A\n\n## Exercises\n\n1. One?\n\n## Answers\n\n1. a\n2. b');
  assert.match(complaints[0], /answer 2/);
  assert.equal(blocks.at(-1).blocks[0].items[0].number, 2);
});

test('questions with choices', () => {
  const quiz = '# Q\n\n**Kind:** Quiz\n\n1. Which?\n   - a) this\n   - b) that\n2. Free?\n\n## Answers\n\n1. b. Because.\n2. So.';
  const { blocks, complaints } = page(quiz);
  assert.deepEqual(complaints, []);
  const [one, two] = blocks[0].items;
  assert.deepEqual(one.choices.map((choice) => choice.letter), ['a', 'b']);
  assert.deepEqual([one.right, one.answer[0].text, two.choices], ['b', 'Because.', undefined]);
  assert.match(page(quiz.replace('1. b.', '1. c.')).complaints[0], /question 1/);
  assert.match(page(quiz.replace('2. So.', '')).complaints[0], /question 2 has no answer/);
});

test('a figure with its text, and the picture in words', () => {
  const { blocks, complaints } = page('# A\n\n![A scale](s.svg)\n\n*Figure 2: A scale at **rest**.*\n\n> **In words.** Left is up.\n\n![Alone](t.svg)\n\n![](u.svg)');
  assert.deepEqual(types(blocks), ['figure', 'figure', 'figure']);
  assert.deepEqual([blocks[0].caption, blocks[0].words[0].text], ['Figure 2: A scale at **rest**.', 'Left is up.']);
  assert.match(complaints[0], /17?.*cannot see/);
});

test('slides: each heading begins one, notes are for the teacher', () => {
  const { slides, head, complaints } = page('# Lesson 1\n\n**Kind:** Slides\n**Time:** 20 minutes\n\nWelcome.\n\n## One\n\n* a\n\n> **Notes.** Say it.\n\n---\n\n## Two\n\ntext');
  assert.deepEqual(complaints, []);
  assert.equal(head.kind, 'slides');
  assert.deepEqual(slides.map((one) => [one.title, types(one.blocks), one.notes.length]), [[null, ['para'], 0], ['One', ['list'], 1], ['Two', ['para'], 0]]);
});

test('notes outside of slides are reported', () => {
  assert.match(page('# A\n\n> **Notes.** x').complaints[0], /slides/);
});

test('a worksheet with room to write', () => {
  const { blocks, complaints } = page('# W\n\n**Kind:** Worksheet\n\n1. Write 5.\n\n   ____\n\n   ____\n\n2. Draw.\n\n   *Room to draw: 6 cm*\n\n## Answers\n\n1. `1TT`\n2. A scale.');
  assert.deepEqual(complaints, []);
  assert.deepEqual(types(blocks[0].items[0].blocks), ['para', 'rule', 'rule']);
  assert.deepEqual(blocks[0].items[1].blocks[1], { type: 'room', cm: 6, line: 13 });
  assert.match(page('# W\n\n**Kind:** Worksheet\n\n*Room to draw: 60 cm*').complaints[0], /25/);
});

test('a line for the name is there already, a second one is reported', () => {
  assert.match(page('# W\n\n**Kind:** Worksheet\n\nName ______ Date ______\n\n1. Write 5.').complaints[0], /name/);
  assert.deepEqual(page('# D\n\n**Kind:** Diploma\n\nName: ______').complaints, []);
});

test('exams and quizzes have room to draw, too', () => {
  assert.equal(page('# E\n\n**Kind:** Exam\n**Points:** 2\n\n1. Draw. (2 points)\n\n   *Room to draw: 6 cm*').blocks[0].items[0].blocks[1].type, 'room');
  assert.equal(page('# Q\n\n**Kind:** Quiz\n\n1. Draw.\n\n   *Room to draw: 6 cm*').blocks[0].items[0].blocks[1].type, 'room');
});

test('an exam counts its points, and its answers stay out of the book', () => {
  const exam = '# E\n\n**Kind:** Exam\n**Time:** 45 minutes\n**Points:** 5\n\n## Part A\n\n1. One? (2 points)\n\n## Part B\n\n2. Two? (3 points)\n';
  assert.deepEqual(page(exam).complaints, []);
  assert.deepEqual(page(exam).blocks.filter((one) => one.type === 'exercises').map((one) => one.items[0].points), [2, 3]);
  assert.match(page(exam.replace('**Points:** 5', '**Points:** 6')).complaints[0], /5 points.*6/);
  const leaked = page(`${exam}\n## Answers\n\n1. Secret.\n`);
  assert.match(leaked.complaints[0], /teacher-keys/);
  assert.doesNotMatch(JSON.stringify([leaked.blocks, leaked.head]), /Secret/);
  assert.match(JSON.stringify(page(`${exam}\n## Answers\n\n1. Secret.\n`, { teacher: true }).blocks), /Secret/);
});

test('an answer key does not get into the public book at all', () => {
  const key = '# K\n\n**Kind:** Answer key\n\n1. Secret.';
  assert.equal(page(key).secret, true);
  assert.doesNotMatch(JSON.stringify(page(key).blocks), /Secret/);
  assert.equal(page(key, { teacher: true }).secret, false);
});

test('a rubric needs a table, a week plan weeks in order', () => {
  assert.match(page('# R\n\n**Kind:** Rubric\n\ntext').complaints[0], /table/);
  assert.deepEqual(page('# P\n\n**Kind:** Week plan\n\n| Week | Do |\n|---|---|\n| 1 | a |\n| 2 and 3 | b |\n| 4 | c |').complaints, []);
  assert.match(page('# P\n\n**Kind:** Week plan\n\n| Week | Do |\n|---|---|\n| 1 | a |\n| 3 | b |').complaints[0], /week 2/);
});
