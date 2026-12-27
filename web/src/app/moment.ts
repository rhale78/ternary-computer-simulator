import { formatHz } from '../design/clock';
import type { OsBlock, Status, Where } from '../net/protocol';

/** The present moment in words, one line per level. The depth rail shows it. */
export interface Moment {
  screen: string;
  c: { code: string; place: string };
  assembly: { code: string; place: string };
  board: string;
  cpu: string;
}

export function placeOf(where: Where): string {
  if (where.symbol === null) {
    return `at ${where.address}`;
  }
  return where.offset === 0 ? where.symbol : `${where.symbol}+${where.offset}`;
}

const NO_POWER = 'No power';

/** Why the two deepest bands have no gate to show, or null when they can have one. */
export function gateNote(status: Status | null): string | null {
  if (!status) {
    return 'No signal';
  }
  if (!status.powered) {
    return NO_POWER;
  }
  return status.engine === 'fast' ? 'The fast engine computes no gates' : null;
}

/** Why the machine stands still, when nobody asked for it: a breakpoint, a trap, a missing system. */
export function stopReason(status: Status): string | null {
  return status.stop && status.stop.kind !== 'pause' && status.stop.kind !== 'step' ? status.stop.text : null;
}

/** What the visible console shows. The process that has the CPU may belong to another console, so ask the system first. */
export function programOnScreen(status: Status, os: OsBlock | null | undefined): { name: string; console: number } | null {
  const visible = os?.ready ? os.consoles.find((console) => console.visible) : undefined;
  const front = os?.processes.find((process) => process.pid === visible?.foreground);
  return visible && front ? { name: front.name, console: visible.index } : status.program;
}

function screenLine(status: Status, os: OsBlock | null | undefined): string {
  if (!status.powered) {
    return 'Switched off';
  }
  if (status.bare) {
    return `${status.bare.name}, without TernDOS`;
  }
  const program = programOnScreen(status, os);
  return program ? `${program.name} on console ${program.console + 1}` : 'Starting up';
}

export function momentOf(status: Status, os?: OsBlock | null): Moment {
  const { where } = status;
  if (!status.powered) {
    const dark = { code: '', place: NO_POWER };
    return { screen: 'Switched off', c: dark, assembly: dark, board: NO_POWER, cpu: NO_POWER };
  }
  const isC = where.file !== null && where.source !== null && !/\.asm$/i.test(where.file);
  return {
    screen: screenLine(status, os),
    c: isC
      ? { code: where.source?.trim() ?? '', place: `${where.file} ${where.line ?? ''}`.trim() }
      : { code: '', place: where.file ? 'Written in assembly, no C here' : 'No source is known here' },
    assembly: { code: where.text, place: placeOf(where) },
    board: busLine(status),
    // Asleep the server says so itself, and in the cycle in which an interrupt wakes the CPU it says that.
    cpu: status.halted ? sentence(where.unitText || 'waiting for an interrupt') : `${where.stage ? `${sentence(where.stage)}: ` : ''}${where.stage ? where.unitText : sentence(where.unitText || 'Nothing to compute')}`,
  };
}

function busLine({ halted, where }: Status): string {
  if (!halted && where.busText) {
    return `CPU ${where.busText}`;
  }
  return !halted && where.busNote ? `The bus is quiet: ${where.busNote}` : 'The bus is quiet';
}

const withStop = (text: string): string => (/[.!?]$/.test(text) ? text : `${text}.`);
const sentence = (text: string): string => text.charAt(0).toUpperCase() + text.slice(1);

/** From the key interrupt to the letter on the screen, measured with the command line. */
const CYCLES_PER_KEY = 5000;

/** A slow clock is the best way to see something, and a trap for whoever goes on typing. */
function typingNote(hz: number): string {
  const seconds = Math.round(CYCLES_PER_KEY / hz);
  if (!(hz > 0) || seconds < 2) {
    return '';
  }
  const time = seconds < 90 ? `${seconds} seconds` : seconds < 5400 ? `${Math.round(seconds / 60)} minutes` : `${Math.round(seconds / 3600)} hours`;
  return ` TernDOS needs about ${count(CYCLES_PER_KEY)} cycles for one key press, which takes ${time} now.`;
}

const count = (value: number): string => Math.round(value).toLocaleString('en');

/** Says which engine computed what is on the screen, and how much of it. Never claims more than the server reported. */
export function honestLine(status: Status | null, connected: boolean): string {
  if (!connected) {
    return `No connection to the simulator.${status ? ' What you see is the last picture it sent.' : ''}`;
  }
  if (!status) {
    return 'Waiting for the first picture from the simulator.';
  }
  if (!status.powered) {
    return withStop(stopReason(status) ?? 'The computer is off');
  }
  const circuits = status.engineNow === 'gates' ? 'gate by gate' : status.engineNow === 'transistors' ? 'transistor by transistor' : null;
  if (!status.running) {
    const how = circuits
      ? `Every circuit you see was computed ${circuits}.`
      : status.engineNow === 'mixed'
        ? 'The circuits on show were computed gate by gate for this moment.'
        : 'The fast engine got here; circuit views show the last state they computed.';
    const reason = stopReason(status);
    return `${withStop(`Stopped at cycle ${count(status.cycles)}${reason ? `: ${reason}` : ''}`)} ${how}`;
  }
  const speed = formatHz(status.actualHz);
  if (circuits) {
    return `Every cycle is computed ${circuits}, at ${speed}.${status.bare ? '' : typingNote(status.actualHz)}`;
  }
  const full = status.clockHz === 0;
  const main = `${status.bare?.name ?? 'TernDOS'} runs at ${speed} on the fast engine${full ? ', as fast as this computer can' : ''}`;
  const shown =
    status.circuitShare === 0
      ? '. No circuit is being computed right now.'
      : `${full ? '.' : ';'} ${count(status.actualHz * status.circuitShare)} cycles per second are computed gate by gate and shown here.`;
  // At the end, because it comes and goes with the load of the computer.
  const limit = !full && status.actualHz < status.clockHz * 0.9 ? ` ${formatHz(status.clockHz)} is more than this computer can do.` : '';
  return `${main}${shown}${limit}`;
}

/** Takes a line apart into words and numbers. `room` is the width in digits that a number keeps while it changes, 0 for words. */
export function inSlots(line: string): { text: string; room: number }[] {
  return line
    .split(/(\d[\d.]* [kMG]?Hz(?! is more)|(?<=at cycle )\d[\d,]*|\d[\d,]*(?= cycles per second))/)
    .map((text, i, all) => ({ text, room: i % 2 === 0 ? 0 : text.endsWith('Hz') ? 7.5 : all[i - 1]!.endsWith('at cycle ') ? text.length - text.split(',').length / 2 + 0.5 : Math.max(7, text.length) }))
    .filter(({ text }) => text !== '');
}
