import ELK from 'elkjs/lib/elk-api';
import elkUrl from 'elkjs/lib/elk-worker.min.js?url';
import { cells } from '../../net/api';
import { Planner } from './planner';
import { Pool } from './pool';
import { IndexedStore } from './store';
import type { CellLayout } from './types';

export type LayoutRequest = { hash: string; name: string };
export type LayoutAnswer = { hash: string; name: string; layout: CellLayout | null; error: string | null };

let engines: InstanceType<typeof ELK>[] = [];
let planner: { hash: string; planner: Planner } | null = null;

function plannerFor(hash: string): Planner {
  if (planner?.hash !== hash) {
    cells.clear();
    engines.forEach((engine) => engine.terminateWorker());
    engines = Array.from({ length: Math.min(4, Math.max(1, (navigator.hardwareConcurrency || 2) - 2)) }, () => new ELK({ workerFactory: () => new Worker(elkUrl) }));
    planner = { hash, planner: new Planner((name) => cells.cell(name), new Pool(engines), new IndexedStore(hash)) };
  }
  return planner.planner;
}

self.onmessage = (message: MessageEvent<LayoutRequest>): void => {
  const { hash, name } = message.data;
  plannerFor(hash)
    .layout(name)
    .then(
      (layout) => post({ hash, name, layout, error: null }),
      (error: unknown) => post({ hash, name, layout: null, error: error instanceof Error ? error.message : String(error) }),
    );
};

const post = (answer: LayoutAnswer): void => self.postMessage(answer);
