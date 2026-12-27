import { useEffect, useRef, useState } from 'react';
import { connection } from '../../net/client';
import { asBytes } from '../../net/frames';
import { cells } from '../../net/api';
import { LEVEL_FLOATING, LEVEL_MINUS, LEVEL_PLUS, LEVEL_ZERO, type CpuBlock, type OsBlock, type RegisterName, type Status, type TransistorDto } from '../../net/protocol';
import { useMachine } from '../../net/stores';
import { channelsOf, type Channel } from '../../explorer/draw/conduct';
import { locate, type Probe, type Target } from '../gateProbe';
import { changedRegister, isCalm } from '../machineBand';
import { useNavigation } from '../navigation';
import { pickOf, shownPath } from '../railTarget';

/** Four changes per second is about as fast as a line of text can still be read. */
const CALM = 250;

export interface Snapshot {
  status: Status;
  cpu: CpuBlock | null;
  os: OsBlock | null;
}

/** Status and registers of one moment. While the machine runs they change at most four times per second. */
export function useSnapshot(): Snapshot | null {
  const take = (): Snapshot | null => {
    const { status, cpu, os } = useMachine.getState();
    return status && { status, cpu, os };
  };
  const [snapshot, setSnapshot] = useState(take);
  const last = useRef(0);
  useEffect(() => {
    let timer = 0;
    const update = (): void => {
      clearTimeout(timer);
      const wait = useMachine.getState().status?.running ? last.current + CALM - performance.now() : 0;
      if (wait > 0) {
        timer = window.setTimeout(update, wait);
      } else {
        last.current = performance.now();
        setSnapshot(take());
      }
    };
    update();
    const stop = useMachine.subscribe((state, before) => {
      if (state.status !== before.status || state.cpu !== before.cpu || state.os !== before.os) {
        update();
      }
    });
    return () => {
      clearTimeout(timer);
      stop();
    };
  }, []);
  return snapshot;
}

/** The register the machine band shows. `followed`: it is there because the last step changed it. */
export function useRegister(snapshot: Snapshot | null): { name: RegisterName; followed: boolean } {
  const [shown, setShown] = useState<{ name: RegisterName; followed: boolean }>({ name: 'A', followed: false });
  const last = useRef<{ registers: CpuBlock['registers']; calm: boolean } | null>(null);
  const registers = snapshot?.cpu?.registers ?? null;
  const calm = snapshot !== null && isCalm(snapshot.status);
  useEffect(() => {
    const before = last.current;
    last.current = registers && { registers, calm };
    if (!calm) {
      setShown((now) => (now.name === 'A' && !now.followed ? now : { name: 'A', followed: false }));
    } else if (before?.calm && registers) {
      // Between two pictures of a fast machine lie thousands of instructions, so only calm pictures are compared.
      const name = changedRegister(before.registers, registers);
      if (name) {
        setShown({ name, followed: true });
      }
    }
  }, [registers, calm]);
  // In the very picture in which the machine gets fast the old name would still stand there.
  return calm ? shown : { name: 'A', followed: false };
}

/** Which part the three lowest bands speak of. `choice` is what the user picked in the circuit, also when it was put aside. */
export function useShown(unit: string | null): { path: string | null; mine: boolean; choice: string | null; release: () => void; take: () => void } {
  const pick = useNavigation(pickOf);
  const follow = useNavigation((state) => state.follow);
  const [released, setReleased] = useState<string | null>(null);
  const units = useRef<string[]>([]);
  if (unit !== null && units.current.at(-1) !== unit) {
    units.current = [...units.current, unit].slice(-4);
  }
  useEffect(() => {
    if (pick !== released) {
      setReleased(null);
    }
  }, [pick, released]);
  return { ...shownPath({ pick, unit, released, follow, units: units.current }), choice: pick, release: () => setReleased(pick), take: () => setReleased(null) };
}

/** What a part is and which gate stands for it. Null until that is known; meanwhile the part before stays on show under its own name. */
export function useTarget(path: string | null, designHash: string | null, enabled: boolean): Target | null {
  const [target, setTarget] = useState<Target | null>(null);
  useEffect(() => {
    if (path === null || designHash === null || !enabled) {
      setTarget(null);
      return undefined;
    }
    let ended = false;
    const find = async (): Promise<void> => {
      const design = await cells.design();
      const look = (wanted: string): Promise<Target | null> => locate(design.top, wanted, (name) => cells.cell(name));
      // The blocks of the second view of a circuit are not parts of it. The circuit around them stands for them.
      const found = (await look(path)) ?? (path.includes('/') ? await look(path.slice(0, path.lastIndexOf('/'))) : null);
      if (!ended) {
        setTarget(found);
      }
    };
    // While the circuit is built again there is nothing to say about it.
    find().catch(() => ended || setTarget(null));
    return () => {
      ended = true;
    };
  }, [path, designHash, enabled]);
  return target;
}

export interface GateState {
  path: string;
  inputs: { name: string; level: string }[];
  output: { name: string; level: string };
  /** One entry per transistor. */
  channels: Channel[];
}

/** The pins of a gate, known before their levels are. */
const pinsOf = (inside: TransistorDto, bytes: Uint8Array | null): Pick<GateState, 'inputs' | 'output'> => {
  const pins = inside.nodes.map(({ name, kind }, i) => ({ name, kind, level: bytes ? signOf(bytes[i]!) : '' }));
  const only = (wanted: string) => pins.filter(({ kind }) => kind === wanted).map(({ name, level }) => ({ name, level }));
  return { inputs: only('input'), output: only('output')[0] ?? { name: '', level: '' } };
};

const SIGNS: Record<number, string> = { [LEVEL_MINUS]: '-', [LEVEL_ZERO]: '0', [LEVEL_PLUS]: '+', [LEVEL_FLOATING]: '~' };
const signOf = (level: number): string => SIGNS[level] ?? '!';

/** The live levels in one gate, down to its transistors. Null while none have come. */
export function useGate(probe: Probe | null, enabled: boolean): GateState | null {
  const [state, setState] = useState<GateState | null>(null);
  const path = probe?.path ?? null;
  const cell = probe?.cell ?? null;
  useEffect(() => {
    if (path === null || cell === null || !enabled) {
      // An old picture of a gate would look like a live one.
      setState(null);
      return undefined;
    }
    let ended = false;
    let stop = (): void => undefined;
    const follow = async (): Promise<void> => {
      const inside: TransistorDto = await cells.transistors(cell);
      if (ended) {
        return;
      }
      let shown = 0;
      let timer = 0;
      const unwatch = connection.watch(path, 'fets', (block) => {
        const bytes = asBytes(block);
        const show = (): void => {
          shown = performance.now();
          setState({ path, ...pinsOf(inside, bytes), channels: channelsOf(inside.devices, inside.nodes.length, bytes) });
        };
        clearTimeout(timer);
        timer = window.setTimeout(show, useMachine.getState().status?.running ? Math.max(0, shown + CALM - performance.now()) : 0);
      });
      stop = () => {
        clearTimeout(timer);
        unwatch();
      };
    };
    // A circuit that is not ready yet leaves the two bands without live lines.
    follow().catch(() => ended || setState(null));
    return () => {
      ended = true;
      stop();
    };
  }, [path, cell, enabled]);
  return state?.path === path ? state : null;
}
