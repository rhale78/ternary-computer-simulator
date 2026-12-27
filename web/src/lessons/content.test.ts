import { describe, expect, it } from 'vitest';
import { LESSONS, TRACKS } from './content';
import { PROGRAMS } from './content/programs';
import { parse, paragraphs } from './markup';

const steps = LESSONS.flatMap((lesson) => lesson.steps.map((step) => ({ lesson, step })));

describe('the lessons', () => {
  it('have ids of their own and belong to a track', () => {
    expect(new Set(LESSONS.map((lesson) => lesson.id)).size).toBe(LESSONS.length);
    for (const lesson of LESSONS) {
      expect(TRACKS.map((track) => track.id), lesson.id).toContain(lesson.track);
      expect(lesson.steps.length, lesson.id).toBeGreaterThanOrEqual(3);
    }
  });

  it('keep every step short enough to read beside the machine', () => {
    for (const { lesson, step } of steps) {
      const words = paragraphs(step.text).join(' ').split(/\s+/).length;
      expect(words, `${lesson.id}: ${step.title}`).toBeLessThanOrEqual(130);
      expect(words, `${lesson.id}: ${step.title}`).toBeGreaterThanOrEqual(12);
    }
  });

  it('give every task a way to see it done', () => {
    for (const { lesson, step } of steps) {
      if (step.task && step.task.done.when !== 'solved') {
        expect(step.task.help?.length, `${lesson.id}: ${step.title}`).toBeGreaterThan(0);
      }
      if (step.task?.done.when === 'solved') {
        expect(step.widget, `${lesson.id}: ${step.title}`).toBeDefined();
      }
    }
  });

  it('ask for no switch that already stands as it should', () => {
    for (const lesson of LESSONS) {
      // As the computer starts: everything on.
      const features: Record<string, unknown> = { pipeline: true, forwarding: true, prediction: true, icache: true, dcache: true, fastAdder: true, guard: true, everyGate: false, mathChip: true };
      for (const step of lesson.steps) {
        const { done, help = [] } = step.task ?? {};
        if (done?.when === 'feature') {
          expect(features[done.name], `${lesson.id}: ${step.title}`).toBe(!done.is);
        }
        for (const action of [...help, ...(step.actions ?? []).flatMap((offer) => offer.run)]) {
          Object.assign(features, action.do === 'features' ? action.change : {});
          if (action.do === 'circuit' && action.deeper !== undefined) {
            expect(features.everyGate, `${lesson.id}: ${step.title} goes to a part that only the board with every gate has`).toBe(true);
          }
        }
      }
      expect(features.fastAdder, `${lesson.id} leaves the faster adder in place`).toBe(true);
      expect(features.guard, `${lesson.id} leaves the page guard on`).toBe(true);
      expect(features.everyGate, `${lesson.id} leaves the quick video chip`).toBe(false);
      expect(features.mathChip, `${lesson.id} leaves the math chip in its socket`).toBe(true);
    }
  });

  it('bring TernDOS back when they have put it aside', () => {
    for (const lesson of LESSONS) {
      let aside = false;
      for (const step of lesson.steps) {
        for (const action of [...(step.actions ?? []).flatMap((offer) => offer.run), ...(step.task?.help ?? [])]) {
          aside = action.do === 'bare' ? action.sample !== null : aside;
        }
      }
      expect(aside, lesson.id).toBe(false);
    }
  });

  it('name only bare programs that exist, in os/bare or here', () => {
    const samples = Object.keys(import.meta.glob('../../../os/bare/*.ASM')).map((name) => name.split('/').pop());
    for (const { lesson, step } of steps) {
      for (const action of [...(step.actions ?? []).flatMap((offer) => offer.run), ...(step.task?.help ?? [])]) {
        if (action.do === 'bare' && action.sample !== null) {
          expect([...samples, ...Object.keys(PROGRAMS)], `${lesson.id}: ${step.title}`).toContain(action.sample);
        }
      }
    }
    expect(Object.keys(PROGRAMS).filter((name) => samples.includes(name))).toEqual([]);
  });

  it('explain the newer parts of the machine, each with a way into the book', () => {
    for (const id of ['alarm', 'bridge', 'carriers', 'paging', 'cell', 'dots', 'overrun', 'floats']) {
      const lesson = LESSONS.find((candidate) => candidate.id === id);
      expect(lesson, id).toBeDefined();
      expect(lesson!.steps.length, id).toBeGreaterThanOrEqual(5);
      expect(lesson!.steps.length, id).toBeLessThanOrEqual(9);
      const pieces = lesson!.steps.flatMap((step) => paragraphs(step.text)).flatMap(parse);
      expect(pieces.some((piece) => piece.kind === 'book'), `${id} links to the book`).toBe(true);
      expect(lesson!.steps.filter((step) => step.task).length, `${id} has something to do`).toBeGreaterThanOrEqual(4);
    }
  });

  it('find the full adder in both adders', () => {
    const step = LESSONS.find((lesson) => lesson.id === 'adding')!.steps.find((other) => other.task?.done.when === 'circuit')!;
    const paths = { path: 'u1/core/execute/alu/adder/block0/fa0', simple: 'u1/core/execute/alu/adder/fa0' };
    expect(step.task!.done).toMatchObject(paths);
    expect(step.task!.help).toContainEqual({ do: 'circuit', ...paths });
  });

  it('have quizzes with exactly one right answer and a reason for each', () => {
    for (const { lesson, step } of steps) {
      if (step.widget?.kind === 'quiz') {
        expect(step.widget.answers.filter((answer) => answer.right).length, `${lesson.id}: ${step.title}`).toBe(1);
        expect(step.widget.answers.every((answer) => answer.why.length > 0)).toBe(true);
      }
    }
  });

  it('link only to chapters that the book has', () => {
    const chapters = new Set(Object.keys(import.meta.glob('../../../docs/book/**/*.md')).map((name) => name.replace('../../../docs/book/', '').replace(/README\.md$/, 'index').replace(/\.md$/, '')));
    expect(chapters.has('1-counting/01-the-balance-scale')).toBe(true);
    for (const { lesson, step } of steps) {
      for (const piece of paragraphs(step.text).flatMap(parse)) {
        if (piece.kind === 'book' && piece.path !== '') {
          expect(chapters.has(piece.path.split('#')[0] ?? ''), `${lesson.id}: ${piece.path}`).toBe(true);
        }
      }
    }
  });

  it('use only closed markup', () => {
    for (const { lesson, step } of steps) {
      const plain = paragraphs(step.text).flatMap(parse).filter((piece) => piece.kind === 'text').map((piece) => piece.text).join('');
      expect(plain, `${lesson.id}: ${step.title}`).not.toMatch(/\*\*|[<>]|\[\[|\]\]|[{}]/);
    }
  });
});
