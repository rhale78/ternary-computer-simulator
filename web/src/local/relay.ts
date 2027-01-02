/** Other workers of the page have no machine of their own. They ask the page, which asks the one with the machine. */
interface Relayed {
  relay: string;
}

const isRelayed = (data: unknown): data is Relayed => typeof data === 'object' && data !== null && 'relay' in data;

/** In a worker: what the page gets at this address. Only for reading. */
export function askThroughPage(url: string): Promise<Response> {
  return new Promise((resolve) => {
    const { port1, port2 } = new MessageChannel();
    port1.onmessage = ({ data }: MessageEvent<{ status: number; body: string }>) => {
      port1.close();
      resolve(new Response(data.body, { status: data.status, headers: { 'Content-Type': 'application/json' } }));
    };
    (self as unknown as DedicatedWorkerGlobalScope).postMessage({ relay: url } satisfies Relayed, [port2]);
  });
}

/** In the page: answers a message of a worker, if it is such a question. */
export function answerWorker(event: MessageEvent<unknown>, ask: (url: string) => Promise<Response>): boolean {
  if (!isRelayed(event.data)) {
    return false;
  }
  const port = event.ports[0]!;
  ask(event.data.relay)
    .then(async (response) => port.postMessage({ status: response.status, body: await response.text() }))
    .catch((error: unknown) => port.postMessage({ status: 500, body: JSON.stringify({ error: String(error) }) }));
  return true;
}
