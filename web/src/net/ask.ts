import { IN_PAGE } from '../local/mode';
import { askThroughPage } from '../local/relay';

/** Every request to the server goes through here. In the page that has the machine in itself the worker answers. */
export async function ask(url: string, init?: RequestInit): Promise<Response> {
  if (!IN_PAGE) {
    return fetch(url, init);
  }
  return typeof document === 'undefined' ? askThroughPage(url) : (await import('../local/machine')).askMachine(url, init);
}
