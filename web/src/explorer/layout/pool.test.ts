import type { ElkNode } from 'elkjs/lib/elk-api';
import { expect, it } from 'vitest';
import { Pool } from './pool';

it('keeps every engine busy and serves the latest request first', async () => {
  const started: string[] = [];
  const finish: (() => void)[] = [];
  const engine = {
    layout: (graph: ElkNode): Promise<ElkNode> => {
      started.push(graph.id);
      return new Promise((resolve) => finish.push(() => resolve(graph)));
    },
  };
  const pool = new Pool([engine, engine]);
  const answers = ['a', 'b', 'c', 'd'].map((id) => pool.layout({ id }));
  expect(started).toEqual(['a', 'b']);
  finish[0]!();
  await answers[0];
  await Promise.resolve();
  expect(started).toEqual(['a', 'b', 'd']);
  finish[1]!();
  finish[2]!();
  await answers[3];
  await new Promise((resolve) => setTimeout(resolve));
  expect(started).toEqual(['a', 'b', 'd', 'c']);
  finish[3]!();
  expect((await answers[2])!.id).toBe('c');
});
