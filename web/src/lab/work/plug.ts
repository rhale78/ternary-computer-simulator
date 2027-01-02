import { LEVEL_PLUS, type Trit } from '../../net/protocol';
import { levelAt } from '../../pins/model';
import type { Circuit } from '../model/circuit';
import { BANK, PINS } from '../model/contacts';
import type { Bench } from './bench';

/** The part of the block 'devices' that matters here. */
export interface Outputs {
  /** outside: what is connected to each contact, null for nothing. */
  pins: { banks: readonly { levels: number }[]; outside: readonly (Trit | null)[] };
  counters: { list: readonly { out: Trit }[] };
}

/** Joins the circuit on the bench with the header J10: what the computer puts on its pins goes in, what the circuit answers goes out. */
/** So long a level may be on its way, in milliseconds. */
const ON_ITS_WAY = 400;

export class Plug {
  private outputs: Outputs | null = null;
  private seen: Circuit | null = null;
  private readonly wires = new Map<number, { level: Trit; sent: number }>();
  private readonly stop: () => void;

  constructor(
    private readonly bench: Bench,
    /** null takes the wire off this contact. */
    private readonly send: (contact: number, level: Trit | null) => void,
    private readonly clock = (): number => performance.now(),
  ) {
    this.stop = bench.onPaint(() => this.look());
  }

  /** The computer has shown its pins again. */
  read(outputs: Outputs): void {
    this.outputs = outputs;
    this.seen = this.bench.circuit;
    this.bench.setPins((contact) => this.level(contact));
    this.write();
  }

  /** Somebody has taken a wire off, perhaps another lab that was closed: it goes on again. A level that somebody else holds stays. */
  mend(): void {
    this.wires.forEach((wire, contact) => {
      if (this.outputs?.pins.outside[contact] === null && this.clock() - wire.sent > ON_ITS_WAY) {
        this.put(contact, wire.level);
      }
    });
  }

  /** Says everything once more, because the server may have started anew. */
  again(): void {
    this.wires.forEach((wire, contact) => this.put(contact, wire.level));
  }

  /** Takes all its wires off. */
  close(): void {
    this.stop();
    this.wires.forEach((_, contact) => this.send(contact, null));
    this.wires.clear();
  }

  private put(contact: number, level: Trit): void {
    this.wires.set(contact, { level, sent: this.clock() });
    this.send(contact, level);
  }

  private look(): void {
    if (!this.outputs) {
      return;
    }
    if (this.bench.circuit !== this.seen) {
      this.read(this.outputs);
    } else {
      this.write();
    }
  }

  private level(contact: number): Trit {
    const { outputs } = this;
    return contact < PINS ? levelAt(outputs?.pins.banks[Math.floor(contact / BANK)]?.levels ?? 0, contact % BANK) : (outputs?.counters.list[contact - PINS]?.out ?? 0);
  }

  private write(): void {
    const wanted = new Map<number, Trit | null>();
    for (const part of this.bench.circuit.parts) {
      if (part.type === 'topin') {
        const level = this.bench.sim.level({ part: part.id, pin: 'A' });
        if (level <= LEVEL_PLUS) {
          const contact = part.value ?? 0;
          const trit = (level - 1) as Trit;
          wanted.set(contact, wanted.has(contact) && wanted.get(contact) !== trit ? null : trit);
        }
      }
    }
    for (const contact of [...this.wires.keys()]) {
      if ((wanted.get(contact) ?? null) === null) {
        this.wires.delete(contact);
        this.send(contact, null);
      }
    }
    wanted.forEach((level, contact) => {
      if (level !== null && this.wires.get(contact)?.level !== level) {
        this.put(contact, level);
      }
    });
  }
}
