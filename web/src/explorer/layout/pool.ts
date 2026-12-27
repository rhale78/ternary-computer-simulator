import type { ElkNode } from 'elkjs/lib/elk-api';
import type { LayoutEngine } from './arrange';

/**
 * Shares the work among several engines. The latest request goes first: it is what the user is looking at, while older
 * ones may only be there to save time later.
 */
export class Pool implements LayoutEngine {
  private readonly waiting: (() => void)[] = [];
  private readonly idle: LayoutEngine[];

  constructor(engines: readonly LayoutEngine[]) {
    this.idle = [...engines];
  }

  layout(graph: ElkNode): Promise<ElkNode> {
    return new Promise((resolve, reject) => {
      this.waiting.push(() => {
        const engine = this.idle.pop()!;
        engine
          .layout(graph)
          .then(resolve, reject)
          .finally(() => {
            this.idle.push(engine);
            this.next();
          });
      });
      this.next();
    });
  }

  private next(): void {
    if (this.idle.length > 0) {
      this.waiting.pop()?.();
    }
  }
}
