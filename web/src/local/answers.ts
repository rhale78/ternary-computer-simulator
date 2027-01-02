import type { Keep } from './keep';
import { answerMoments, Refused, type MomentMachine } from './moments';
import { keepReport } from './reports';

export interface Machine extends MomentMachine {
  ask(method: string, address: string, body: string): Promise<{ status: number; body: unknown }>;
  download(path: string, form: string): Promise<{ trits: boolean; bytes: ArrayBuffer }>;
}

/** The names under which the page keeps what the server has in its database. */
const KEPT = /^\/(settings\/[A-Za-z0-9._-]{1,100}|lab|progress)$/;

const json = (status: number, body: unknown): Response => new Response(status === 204 ? null : JSON.stringify(body ?? null), { status, headers: { 'Content-Type': 'application/json' } });

export function toBase64(bytes: Uint8Array): string {
  let text = '';
  for (let i = 0; i < bytes.length; i += 0x8000) {
    text += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
  }
  return btoa(text);
}

/** Answers a request as the server would: from what this browser keeps, or from the machine in the worker. */
export async function answer(url: string, init: RequestInit | undefined, machine: Machine, keep: Keep): Promise<Response> {
  const method = init?.method ?? 'GET';
  const address = url.replace(/^\/api/, '');
  const path = address.split('?')[0]!;
  const body = typeof init?.body === 'string' ? init.body : '';
  if (KEPT.test(path)) {
    if (method === 'GET') {
      return json(200, (await keep.get(path)) ?? (path === '/progress' ? {} : null));
    }
    await keep.put(path, JSON.parse(body));
    return json(204, null);
  }
  if (path === '/diagnostics') {
    await keepReport(JSON.parse(body) as object, keep);
    return json(204, null);
  }
  if (/^\/snapshots(\/\d+(\/load)?)?$/.test(path)) {
    try {
      const given = await answerMoments(method, path, body, machine, keep);
      return json(given === null ? 204 : 200, given);
    } catch (error) {
      return json(error instanceof Refused ? error.status : 409, { error: error instanceof Error ? error.message : String(error) });
    }
  }
  const query = new URLSearchParams(address.split('?')[1] ?? '');
  if (path === '/file' && query.get('download')) {
    try {
      const file = await machine.download(query.get('path') ?? '', query.get('form') ?? '');
      return new Response(file.bytes, { headers: { 'Content-Type': 'application/octet-stream', 'X-File-Form': file.trits ? 'trits' : 'bytes' } });
    } catch (error) {
      return json(422, { error: error instanceof Error ? error.message : String(error) });
    }
  }
  if (path === '/file' && method === 'PUT' && init?.body instanceof Blob) {
    const given = await machine.ask(method, address, JSON.stringify({ base64: toBase64(new Uint8Array(await init.body.arrayBuffer())) }));
    return json(given.status, given.body);
  }
  const given = await machine.ask(method, address, body);
  return json(given.status, given.body);
}
