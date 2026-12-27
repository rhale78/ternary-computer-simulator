import { connection } from '../../net/client';
import { asBytes, asFloat32 } from '../../net/frames';
import type { Sight } from '../draw/renderer';
import { followBlocks } from '../blocks/live';
import type { Part } from './part';

/** A part stays watched for a moment after it left the picture, so that panning back and forth is quiet. */
const LINGER = 1200;

interface Watched {
  part: Part;
  seen: number;
  stops: (() => void)[];
}

/** Asks the server for exactly the levels that can be seen, and hands them to the parts. */
export class LiveLevels {
  private readonly watched = new Map<Part, Watched>();

  constructor(private readonly changed: () => void) {}

  /** Call after every drawn frame with the insides that are on screen. */
  follow(sights: readonly Sight[], count: number, now: number): void {
    for (let i = 0; i < count; i++) {
      const { part } = sights[i]!;
      const watch = this.watched.get(part);
      if (watch) {
        watch.seen = now;
      } else {
        this.watched.set(part, { part, seen: now, stops: this.start(part) });
      }
    }
    for (const watch of this.watched.values()) {
      if (now - watch.seen > LINGER) {
        this.stop(watch);
      }
    }
  }

  close(): void {
    for (const watch of this.watched.values()) {
      this.stop(watch);
    }
  }

  private start(part: Part): (() => void)[] {
    if (part.kit.schematic) {
      return [
        connection.watch(part.path, 'fets', (block) => {
          part.setFets(asBytes(block), performance.now());
          this.changed();
        }),
      ];
    }
    if (part.kit.blocks) {
      return followBlocks(part, this.changed);
    }
    return [
      connection.watch(part.path, 'nets', (block) => {
        part.setLevels(asBytes(block), performance.now());
        this.changed();
      }),
      connection.watch(part.path, 'activity', (block) => {
        part.setActivity(asFloat32(block));
        this.changed();
      }),
    ];
  }

  private stop(watch: Watched): void {
    watch.stops.forEach((stop) => stop());
    this.watched.delete(watch.part);
    watch.part.forget();
  }
}
