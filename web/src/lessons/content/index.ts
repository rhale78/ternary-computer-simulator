import type { Lesson, Track } from '../model';
import { ALARM } from './alarm';
import { BARE } from './bare';
import { BRIDGE } from './bridge';
import { CARRIERS } from './carriers';
import { CELL } from './cell';
import { COMPUTER } from './computer';
import { DEEPER } from './deeper';
import { DOTS } from './dots';
import { FIRST } from './first';
import { FLOATS } from './floats';
import { MOVER } from './mover';
import { OVERRUN } from './overrun';
import { PAGING } from './paging';
import { PINS } from './pins';
import { THREADS } from './threads';

export const TRACKS: Track[] = [
  { id: 'first', title: 'First steps', summary: 'From a single digit to a memory cell. No previous knowledge needed.' },
  { id: 'computer', title: 'How the computer works', summary: 'From the board to programs, processes and locks.' },
  { id: 'deeper', title: 'Going deeper', summary: 'What makes a processor fast, and what it costs.' },
];

export const LESSONS: Lesson[] = [
  ...FIRST,
  ...COMPUTER,
  ...OVERRUN,
  ...THREADS,
  ...ALARM,
  ...BRIDGE,
  ...PINS,
  ...BARE,
  ...MOVER,
  ...CARRIERS,
  // The question whether ternary is better comes last.
  ...DEEPER.slice(0, -1),
  ...CELL,
  ...DOTS,
  ...PAGING,
  ...FLOATS,
  ...DEEPER.slice(-1),
];
