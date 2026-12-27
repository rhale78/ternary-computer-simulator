import { useState } from 'react';
import { Button, classes, Slot } from '../../design';
import { BEGIN, mayGoOn, next, outcome, PROGRAMS, type Moment, type Outcome, type Who } from './turns';

export interface TwoThreadsProps {
  program: keyof typeof PROGRAMS;
  /** What the learner should bring about. */
  goal: Exclude<Outcome, 'running'>;
  onSolved: () => void;
}

const THREADS: Who[] = [0, 1];

const RESULTS: Record<keyof typeof PROGRAMS, Partial<Record<Outcome, string>>> = {
  counter: {
    lost: 'Both have added 1, and the counter says 1. One addition is lost.',
    correct: 'Both have added 1, and the counter says 2. This time it went well. Try another order.',
  },
  mutex: { correct: 'Both have added 1, and the counter says 2. It is so in any order.' },
  two: {
    stuck: 'Each has one mutex and waits for the other one. Neither can ever go on.',
    correct: 'Both are done. This time it went well. Try another order.',
  },
};

/** The learner is the timer: each click lets one of the two threads go on by one instruction. */
export function TwoThreads({ program: name, goal, onSolved }: TwoThreadsProps) {
  const [moment, setMoment] = useState<Moment>(BEGIN);
  const program = PROGRAMS[name];
  const result = outcome(program, moment);
  const go = (who: Who): void => {
    const after = next(program, moment, who);
    setMoment(after);
    if (outcome(program, after) === goal) {
      onSolved();
    }
  };
  const mutexes = [...new Set(program.flat().flatMap((instruction) => ('mutex' in instruction ? [instruction.mutex] : [])))];
  const counts = program.flat().some((instruction) => instruction.do === 'load');
  const state = (who: Who): string => (moment.waits[who] !== null ? `waits for ${moment.waits[who]}` : moment.at[who] === program[who].length ? 'is done' : 'can go on');
  return (
    <div className="widget two-threads">
      {THREADS.map((who) => (
        <section key={who} aria-label={`Thread ${who + 1}`}>
          <h3>
            Thread {who + 1} <Slot ch={15}>{state(who)}</Slot>
          </h3>
          <ol>
            {program[who].map((instruction, i) => (
              <li key={i} className={classes(i < moment.at[who] && 'is-past', i === moment.at[who] && 'is-next')} aria-current={i === moment.at[who] ? 'step' : undefined}>
                {instruction.text}
              </li>
            ))}
          </ol>
          {counts && (
            <p>
              Register B: <Slot ch={3}>{moment.registers[who] ?? '?'}</Slot>
            </p>
          )}
          <Button size="s" disabled={!mayGoOn(program, moment, who)} onClick={() => go(who)}>
            Thread {who + 1} goes on
          </Button>
        </section>
      ))}
      <div className="two-threads-memory">
        <span>In memory, for both:</span>
        {counts && (
          <span>
            counter = <Slot ch={3}>{moment.counter}</Slot>
          </span>
        )}
        {mutexes.map((mutex) => (
          <span key={mutex}>
            {mutex}: <Slot ch={13}>{moment.holders[mutex] === undefined ? 'free' : `thread ${moment.holders[mutex] + 1} has it`}</Slot>
          </span>
        ))}
      </div>
      <p className="two-threads-result" role="status">
        {RESULTS[name][result] ?? 'You are the timer. Decide after each instruction who goes on.'}
      </p>
      <Button size="s" disabled={moment === BEGIN} onClick={() => setMoment(BEGIN)}>
        Start again
      </Button>
    </div>
  );
}
