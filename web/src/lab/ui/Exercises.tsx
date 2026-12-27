import { CaretLeftIcon } from '@phosphor-icons/react/dist/csr/CaretLeft';
import { CheckCircleIcon } from '@phosphor-icons/react/dist/csr/CheckCircle';
import { CircleIcon } from '@phosphor-icons/react/dist/csr/Circle';
import { LightbulbIcon } from '@phosphor-icons/react/dist/csr/Lightbulb';
import { Button, classes } from '../../design';
import { shortName } from '../model/library';
import type { Bench } from '../work/bench';
import { check } from '../work/check';
import { EXERCISES, exerciseOf } from '../work/exercises';
import { markSolved, openExercise, useSession } from '../work/session';
import { useState } from 'react';

export function ExercisePanel({ bench }: { bench: Bench }) {
  const { solved, verdict, hints } = useSession();
  const [listed, setListed] = useState(false);
  const exercise = exerciseOf(bench.file.exercise);

  if (!exercise || listed) {
    return (
      <div className="lab-exercises">
        <p className="help">Each exercise lays switches and lamps on the bench. You build what belongs between them, and the check tries every case.</p>
        <ol>
          {EXERCISES.map((other) => {
            const done = solved.includes(other.id);
            return (
              <li key={other.id}>
                <button
                  type="button"
                  aria-current={other === exercise || undefined}
                  onClick={() => {
                    setListed(false);
                    if (other !== exercise) {
                      void openExercise(other);
                    }
                  }}
                >
                  {done ? <CheckCircleIcon size={18} weight="fill" aria-label="Solved" /> : <CircleIcon size={18} aria-label="Not solved yet" />}
                  <span>{other.title}</span>
                </button>
              </li>
            );
          })}
        </ol>
      </div>
    );
  }

  const run = (): void => {
    const result = check(bench.packed(), bench.library, exercise.rules);
    useSession.setState({ verdict: result });
    if (result.passed) {
      void markSolved(exercise.id);
    }
  };
  const next = EXERCISES[EXERCISES.indexOf(exercise) + 1];
  const { allowed } = exercise.rules;
  return (
    <div className="lab-exercise">
      <Button size="s" variant="quiet" icon={<CaretLeftIcon size={14} />} onClick={() => setListed(true)}>
        All exercises
      </Button>
      <h3>{exercise.title}</h3>
      <p>{exercise.task}</p>
      {allowed && (
        <p className="help">
          Parts you may use: {allowed.map(shortName).join(', ')}
          {exercise.id === 'sum' ? ', and constants' : ''}.
        </p>
      )}
      <div className="lab-exercise-actions">
        <Button variant="main" onClick={run}>
          Check
        </Button>
        {hints < exercise.hints.length && (
          <Button icon={<LightbulbIcon size={16} />} onClick={() => useSession.setState({ hints: hints + 1 })}>
            {hints === 0 ? 'Give me a hint' : 'Another hint'}
          </Button>
        )}
      </div>
      {verdict && (
        <div role="status" className={classes('lab-verdict', verdict.passed ? 'lab-verdict-good' : 'lab-verdict-bad')}>
          <strong>{verdict.passed ? 'Solved' : 'Not yet'}</strong>
          <p>{verdict.text}</p>
          {verdict.passed && <p>{exercise.learned}</p>}
          {!verdict.passed && verdict.inputs && (
            <Button size="s" onClick={() => bench.setInputs(verdict.inputs!)}>
              Set the switches to this case
            </Button>
          )}
          {verdict.passed && next && (
            <Button size="s" onClick={() => void openExercise(next)}>
              Next: {next.title.charAt(0).toLowerCase() + next.title.slice(1)}
            </Button>
          )}
        </div>
      )}
      {hints > 0 && (
        <ol className="lab-hints">
          {exercise.hints.slice(0, hints).map((hint) => (
            <li key={hint}>{hint}</li>
          ))}
        </ol>
      )}
      <Button size="s" variant="quiet" className="lab-afresh" onClick={() => void openExercise(exercise, true)}>
        Start over
      </Button>
    </div>
  );
}
