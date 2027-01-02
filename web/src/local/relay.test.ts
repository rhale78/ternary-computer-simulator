import { expect, it, vi } from 'vitest';
import { answerWorker, askThroughPage } from './relay';

it('hands a question of a worker through the page, and leaves other messages alone', async () => {
  const asked: string[] = [];
  const ask = (url: string): Promise<Response> => {
    asked.push(url);
    return url.includes('bad') ? Promise.reject(new Error('It broke.')) : Promise.resolve(new Response('[1]', { status: 200 }));
  };
  vi.stubGlobal('self', { postMessage: (data: unknown, ports: MessagePort[]) => expect(answerWorker({ data, ports } as unknown as MessageEvent, ask)).toBe(true) });
  expect(await (await askThroughPage('/api/cells?names=SUM')).json()).toEqual([1]);
  const broken = await askThroughPage('/api/bad');
  expect([broken.status, await broken.json()]).toEqual([500, { error: 'Error: It broke.' }]);
  expect(asked).toEqual(['/api/cells?names=SUM', '/api/bad']);
  expect(answerWorker({ data: { hash: 'x' }, ports: [] } as unknown as MessageEvent, ask)).toBe(false);
  vi.unstubAllGlobals();
});
