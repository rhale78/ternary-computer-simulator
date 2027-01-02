import { ask } from './ask';
import type { CellDto, DesignDto, TransistorDto } from './protocol';

export class ApiError extends Error {
  constructor(
    readonly status: number,
    message: string,
  ) {
    super(message);
  }
}

async function request<T>(method: string, path: string, body?: unknown, signal?: AbortSignal): Promise<T> {
  const response = await ask(`/api${path}`, {
    method,
    signal,
    headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (!response.ok) {
    const problem = (await response.json().catch(() => null)) as { error?: string } | null;
    throw new ApiError(response.status, problem?.error ?? `The server answered ${response.status}.`);
  }
  return (response.status === 204 ? undefined : await response.json()) as T;
}

export const api = {
  get: <T>(path: string): Promise<T> => request<T>('GET', path),
  post: <T>(path: string, body: unknown = {}, signal?: AbortSignal): Promise<T> => request<T>('POST', path, body, signal),
  put: <T>(path: string, body: unknown): Promise<T> => request<T>('PUT', path, body),
  delete: <T>(path: string): Promise<T> => request<T>('DELETE', path),
};

/** Circuit definitions never change for one design, so each is fetched once. Requests in the same tick share a call. */
class CellCache {
  private readonly cells = new Map<string, Promise<CellDto>>();
  private readonly insides = new Map<string, Promise<TransistorDto>>();
  private waiting: { name: string; resolve: (cell: CellDto) => void; reject: (error: unknown) => void }[] = [];

  design(): Promise<DesignDto> {
    return api.get<DesignDto>('/design');
  }

  cell(name: string): Promise<CellDto> {
    let cell = this.cells.get(name);
    if (!cell) {
      cell = new Promise<CellDto>((resolve, reject) => {
        this.waiting.push({ name, resolve, reject });
        if (this.waiting.length === 1) {
          queueMicrotask(() => void this.fetchWaiting());
        }
      });
      this.cells.set(name, cell);
    }
    return cell;
  }

  transistors(name: string): Promise<TransistorDto> {
    let inside = this.insides.get(name);
    if (!inside) {
      inside = api.get<TransistorDto>(`/cells/${encodeURIComponent(name)}/transistors`);
      this.insides.set(name, inside);
    }
    return inside;
  }

  /** Call when the design hash changes. */
  clear(): void {
    this.cells.clear();
    this.insides.clear();
  }

  private async fetchWaiting(): Promise<void> {
    const batch = this.waiting;
    this.waiting = [];
    try {
      const cells = await api.get<CellDto[]>(`/cells?names=${batch.map((item) => encodeURIComponent(item.name)).join(',')}`);
      const byName = new Map(cells.map((cell) => [cell.name, cell]));
      for (const item of batch) {
        const cell = byName.get(item.name);
        if (cell) {
          item.resolve(cell);
        } else {
          this.cells.delete(item.name);
          item.reject(new Error(`The design has no part called ${item.name}.`));
        }
      }
    } catch (error) {
      for (const item of batch) {
        this.cells.delete(item.name);
        item.reject(error);
      }
    }
  }
}

export const cells = new CellCache();
