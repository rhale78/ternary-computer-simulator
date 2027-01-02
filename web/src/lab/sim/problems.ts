import { LEVEL_CONFLICT, LEVEL_FLOATING, LEVEL_PLUS, LEVEL_ZERO } from '../../net/protocol';
import { JOINT, partOf, type End, type Part } from '../model/circuit';
import { contactCall, isContact } from '../model/contacts';
import { shortName } from '../model/library';
import type { NetPin } from '../model/nets';
import type { Simulator } from './simulator';
import { list, signOf } from './words';

export interface Problem {
  /** Stays the same while the problem lasts. */
  key: string;
  kind: 'floating' | 'conflict' | 'binary' | 'unstable' | 'released' | 'shared';
  /** A fault is shown at its place at once; a remark only when the user asks about the wire. */
  weight: 'fault' | 'remark';
  net: number;
  /** The pin where it is best shown, when it is not the wire itself. */
  at: End | null;
  title: string;
  text: string;
}

export const noun = (type: string): string => (type === 'TBUF' || type.startsWith('DFF') ? shortName(type).toLowerCase() : shortName(type));

/** What a user calls a part: its name, or what it is. */
export const callPart = (part: Part): string => (part.name !== '' && part.type !== 'text' ? part.name : `the ${isContact(part.type) ? contactCall(part.value ?? 0) : noun(part.type)}`);

const NUMBERS = ['', '', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine'];

/** The same for several parts. Nameless ones of one kind are counted, because "the driver and the driver" helps nobody. */
export function callParts(parts: readonly Part[]): string {
  const calls = parts.map(callPart);
  return list(
    [...new Set(calls)].map((call) => {
      const count = calls.filter((other) => other === call).length;
      const { type } = parts[calls.indexOf(call)]!;
      return count === 1 || !call.startsWith('the ') ? call : `${NUMBERS[count] ?? count} ${noun(type)}${noun(type) === shortName(type) ? ' gates' : 's'}`;
    }),
  );
}

/** Says in words what is wrong with a circuit, once per cause. */
export function findProblems(sim: Simulator): Problem[] {
  const { circuit, netlist, library } = sim;
  const problems: Problem[] = [];
  const part = (pin: NetPin): Part => partOf(circuit, pin.end.part)!;
  netlist.nets.forEach((net, index) => {
    if (net.wires.length === 0) {
      return;
    }
    const level = sim.levels[index]!;
    const drivers = net.pins.filter(({ pin }) => pin.direction === 'out');
    const readers = net.pins.filter(({ pin, end }) => pin.direction === 'in' && partOf(circuit, end.part)!.type !== JOINT);
    const add = (problem: Omit<Problem, 'key' | 'net' | 'at'> & { at?: End }): void => {
      problems.push({ at: null, ...problem, key: `${problem.kind}:${net.wires[0]}`, net: index });
    };
    if (sim.unstable.has(index)) {
      add({
        kind: 'unstable',
        weight: 'fault',
        title: 'This never comes to rest',
        text: 'The output travels round the loop and changes its own input, again and again. A flip-flop in the loop makes it wait for the clock.',
      });
    } else if (drivers.length === 0) {
      add({
        kind: 'floating',
        weight: 'fault',
        title: 'Nobody drives this wire',
        text: `It joins only inputs. A real wire would drift to any level; here ${readers.length === 1 ? 'the input reads' : 'the inputs read'} it as 0. Connect an output or a switch.`,
      });
    } else if (level === LEVEL_CONFLICT) {
      const fighting = drivers.filter(({ pin, end }) => !pin.tristate || sim.level({ part: end.part, pin: 'EN' }) === LEVEL_PLUS);
      add({
        kind: 'conflict',
        weight: 'fault',
        title: `${capital(NUMBERS[fighting.length] || String(fighting.length))} outputs fight here`,
        text: `${capital(callParts(fighting.map(part)))} pull this wire to different levels, so a large current would flow ${fighting.length === 2 ? 'from one to the other' : 'between them'}. Let only one of them drive it.`,
      });
    } else if (level === LEVEL_FLOATING) {
      add({
        kind: 'released',
        weight: 'remark',
        title: 'The bus is free',
        text: 'Every driver has let go of this wire. Resistors pull a real bus to 0, so readers see 0.',
      });
    } else if (drivers.length > 1 && drivers.some(({ pin }) => !pin.tristate)) {
      add({
        kind: 'shared',
        weight: 'remark',
        title: `${drivers.length} outputs share this wire`,
        text: `They agree on ${signOf(level)} now. As soon as they differ, they fight.`,
      });
    }
  });

  // A binary gate that gets 0. Gates that only pass a wrong level on are not to blame.
  for (const reader of circuit.parts) {
    const cell = library.cell(reader.type);
    if (!cell) {
      continue;
    }
    const { pins } = library.shape(reader);
    const plainBinary = cell.kind === 'gate' && cell.ports.every((port) => port.binary);
    const wired = (name: string): boolean => netlist.nets[netlist.at({ part: reader.id, pin: name })]!.wires.length > 0;
    // Somebody reads its output, so an input that was left open is a mistake and not just work in progress.
    const inUse = plainBinary && pins.some((pin) => pin.direction === 'out' && wired(pin.name));
    for (const pin of pins) {
      const end = { part: reader.id, pin: pin.name };
      const net = netlist.at(end);
      if (!pin.binary || pin.direction !== 'in' || sim.unstable.has(net)) {
        continue;
      }
      const name = callPart(reader);
      if (!wired(pin.name)) {
        if (inUse && pins.some((other) => other.direction === 'in' && wired(other.name))) {
          problems.push({
            key: `binary:${reader.id}.${pin.name}`,
            kind: 'binary',
            weight: 'fault',
            net,
            at: end,
            title: `Input ${pin.name} is open`,
            text: `Nothing is connected to input ${pin.name} of ${name}, so it reads 0. A binary gate knows only - and +, so its output means nothing.`,
          });
        }
        continue;
      }
      const driver = netlist.nets[net]!.pins.find((other) => other.pin.direction === 'out');
      // A wire that all have let go of is read as 0 too. One without any driver has a note of its own.
      if (sim.levels[net] !== LEVEL_ZERO && !(sim.levels[net] === LEVEL_FLOATING && driver)) {
        continue;
      }
      if (driver?.pin.binary && library.cell(part(driver).type)) {
        continue;
      }
      problems.push({
        key: `binary:${reader.id}.${pin.name}`,
        kind: 'binary',
        weight: 'fault',
        net,
        at: end,
        title: `Input ${pin.name} gets 0`,
        text:
          plainBinary
            ? `${capital(name)} is a binary gate. It knows only - and +; at 0 both of its transistors conduct a little and the output means nothing.`
            : `Input ${pin.name} of ${name} is a two-level control. It has to be - or +; 0 does not count as on.`,
      });
    }
  }
  return problems;
}

const capital = (text: string): string => text.charAt(0).toUpperCase() + text.slice(1);
