import { LEVEL_CONFLICT, LEVEL_FLOATING, LEVEL_PLUS } from '../../net/protocol';
import type { Circuit } from '../model/circuit';
import type { PartLibrary } from '../model/library';
import { Simulator } from '../sim/simulator';
import { list, signOf } from '../sim/words';

export type Trit = -1 | 0 | 1;

export type Goal =
  /** For every combination of inputs, the outputs in the order of their names. */
  | { kind: 'table'; inputs: readonly string[]; outputs: readonly string[]; expected: (...inputs: Trit[]) => readonly number[] }
  /** What the output has to show one clock cycle after it showed something. */
  | { kind: 'sequence'; output: string; cycles: number; next: (now: Trit) => Trit };

export interface Rules {
  goal: Goal;
  /** Types the learner may add. Null allows everything. */
  allowed: readonly string[] | null;
}

export type Verdict =
  | { passed: true; text: string }
  | {
      passed: false;
      text: string;
      /** Switch positions that show the fault, by name. */
      inputs?: Record<string, number>;
    };

const sign = (trit: number): string => signOf(trit + 1);

/**
 * Tries the circuit of a learner on a copy, so that the bench stays as it is.
 * @param circuit With the present positions of its switches.
 */
export function check(circuit: Circuit, library: PartLibrary, rules: Rules): Verdict {
  const { goal, allowed } = rules;
  const foreign = allowed && circuit.parts.find((part) => library.cell(part.type) && !allowed.includes(part.type));
  if (foreign) {
    return { passed: false, text: `${library.title(foreign.type)} is not among the parts for this exercise.` };
  }
  const ids = new Map<string, number>();
  const wanted = goal.kind === 'table' ? [...goal.inputs.map((name) => [name, 'switch'] as const), ...goal.outputs.map((name) => [name, 'lamp'] as const)] : [[goal.output, 'lamp'] as const];
  const missing: { name: string; what: string }[] = [];
  for (const [name, type] of wanted) {
    const found = circuit.parts.filter((part) => part.type === type && part.name === name);
    const what = library.title(type).toLowerCase();
    if (found.length > 1) {
      return { passed: false, text: `${found.length === 2 ? 'Two' : 'Several'} ${what}${what.endsWith('ch') ? 'es' : 's'} are called ${name}. Rename or delete the one that does not belong to the answer.` };
    }
    if (found.length === 0) {
      missing.push({ name, what });
    } else {
      ids.set(name, found[0]!.id);
    }
  }
  if (missing.length > 0) {
    const calls = missing.map(({ name, what }) => `a ${what} called ${name}`);
    return { passed: false, text: `The check looks for ${list(calls)}, but there is none.` };
  }
  // Switches that are not asked for may serve as constants, so they stay as the learner has set them.
  const sim = new Simulator(circuit, library);
  sim.settle();
  const read = (name: string): number => sim.level({ part: ids.get(name)!, pin: 'A' });
  const open = (goal.kind === 'table' ? goal.outputs : [goal.output]).filter((name) => {
    const net = sim.netlist.nets[sim.netlist.at({ part: ids.get(name)!, pin: 'A' })]!;
    return !net.pins.some(({ pin }) => pin.direction === 'out');
  });
  if (open.length > 0) {
    return { passed: false, text: `${list(open)} ${open.length === 1 ? 'is' : 'are'} not driven by any output yet.` };
  }
  return goal.kind === 'table' ? checkTable(goal, sim, (name) => ids.get(name)!, read) : checkSequence(goal, sim, read);
}

function checkTable(goal: Goal & { kind: 'table' }, sim: Simulator, id: (name: string) => number, read: (name: string) => number): Verdict {
  const count = 3 ** goal.inputs.length;
  for (let index = 0; index < count; index++) {
    const trits = goal.inputs.map((_, i) => ((Math.floor(index / 3 ** (goal.inputs.length - 1 - i)) % 3) - 1) as Trit);
    goal.inputs.forEach((name, i) => sim.setInput(id(name), trits[i]!));
    sim.settle();
    const inputs = Object.fromEntries(goal.inputs.map((name, i) => [name, trits[i]!]));
    const when = `With ${list(goal.inputs.map((name, i) => `${name} at ${sign(trits[i]!)}`))}`;
    if (sim.unstable.size > 0) {
      return { passed: false, text: `${when} the circuit never comes to rest.`, inputs };
    }
    const expected = goal.expected(...trits);
    for (let i = 0; i < goal.outputs.length; i++) {
      const level = read(goal.outputs[i]!);
      if (level !== expected[i]! + 1) {
        return { passed: false, text: `${when}, ${goal.outputs[i]} ${shows(level)}. It should show ${sign(expected[i]!)}.`, inputs };
      }
    }
  }
  return { passed: true, text: `All ${count} combinations are right.` };
}

function checkSequence(goal: Goal & { kind: 'sequence' }, sim: Simulator, read: (name: string) => number): Verdict {
  if (!sim.hasClock) {
    return { passed: false, text: 'There is no clock on the bench, so nothing moves.' };
  }
  let before = read(goal.output);
  if (before > LEVEL_PLUS) {
    return { passed: false, text: `Before the first clock cycle, ${goal.output} ${shows(before)}.` };
  }
  for (let cycle = 1; cycle <= goal.cycles; cycle++) {
    sim.cycle();
    const now = read(goal.output);
    if (sim.unstable.size > 0) {
      return { passed: false, text: `In clock cycle ${cycle} the circuit never comes to rest. The loop has to pass through the flip-flop.` };
    }
    if (now > LEVEL_PLUS) {
      return { passed: false, text: `After clock cycle ${cycle}, ${goal.output} ${shows(now)}.` };
    }
    const expected = goal.next((before - 1) as Trit);
    if (now !== expected + 1) {
      return { passed: false, text: `In clock cycle ${cycle}, ${goal.output} went from ${signOf(before)} to ${signOf(now)}. After ${signOf(before)} it should show ${sign(expected)}.` };
    }
    before = now;
  }
  return { passed: true, text: `${goal.cycles} clock cycles are right.` };
}

const shows = (level: number): string => (level === LEVEL_CONFLICT ? 'gets two different levels at once' : level === LEVEL_FLOATING ? 'gets no level' : `shows ${signOf(level)}`);
