import { useEffect, useRef, useState } from 'react';
import { CheckCircleIcon } from '@phosphor-icons/react/dist/csr/CheckCircle';
import { CircleIcon } from '@phosphor-icons/react/dist/csr/Circle';
import { ListIcon } from '@phosphor-icons/react/dist/csr/List';
import { Button, classes } from '../design';
import { PaneActions } from '../app/Workspace';
import type { Action, Check, Lesson, Step } from './model';
import { Line, Prose } from './Prose';
import { closeLesson, finish, goTo, markSolved, taskKey, useLessons } from './progress';
import { perform } from './run';
import { useTask } from './useTask';
import { AdderRow } from './widgets/AdderRow';
import { GateBench } from './widgets/GateBench';
import { Quiz } from './widgets/Quiz';
import { TwoThreads } from './widgets/TwoThreads';
import { Weights } from './widgets/Weights';

export function LessonPage({ lesson, step: index }: { lesson: Lesson; step: number }) {
  const step = lesson.steps[index];
  const key = taskKey(lesson, index);
  const solved = useLessons((state) => state.solved.has(key));
  const top = useRef<HTMLHeadingElement>(null);
  const moved = useRef(false);
  useTask(step.task?.done, key);
  useEffect(() => {
    // Moving on puts the reader, and the screen reader, at the start of the new step.
    if (moved.current) {
      top.current?.focus();
      top.current?.closest('.lesson-scroll')?.scrollTo({ top: 0 });
    }
    moved.current = true;
  }, [index, lesson]);
  const last = index === lesson.steps.length - 1;
  const ready = !step.task || solved;
  return (
    <div className="lesson on-film">
      <PaneActions>
        <Button size="s" variant="quiet" icon={<ListIcon />} onClick={closeLesson}>
          All lessons
        </Button>
      </PaneActions>
      <div className="lesson-scroll">
        <article className="lesson-text" key={key}>
          <StepTrace lesson={lesson} at={index} />
          <h2 tabIndex={-1} ref={top}>
            {step.title}
          </h2>
          <Prose text={step.text} />
          <StepWidget step={step} onSolved={() => markSolved(key)} />
          {step.actions && (
            <div className="lesson-actions">
              {step.actions.map((action) => (
                <Button key={action.label} onClick={() => void perform(action.run)}>
                  {action.label}
                </Button>
              ))}
            </div>
          )}
          {step.task && <Task text={step.task.text} done={solved} help={step.task.help} check={step.task.done} />}
        </article>
      </div>
      <nav className="lesson-nav" aria-label="Steps">
        <Button variant="quiet" disabled={index === 0} onClick={() => goTo(index - 1)}>
          Back
        </Button>
        <span>
          Step {index + 1} of {lesson.steps.length}
        </span>
        <Button variant={ready ? 'main' : 'plain'} onClick={() => (last ? finish() : goTo(index + 1))}>
          {last ? 'Finish lesson' : 'Next step'}
        </Button>
      </nav>
    </div>
  );
}

/** The way through the lesson, drawn like a trace on the board: one pad per step. */
function StepTrace({ lesson, at }: { lesson: Lesson; at: number }) {
  return (
    <header className="step-trace">
      <p>{lesson.title}</p>
      <ol>
        {lesson.steps.map((step, i) => (
          <li key={step.title} className={classes(i < at && 'is-behind', i === at && 'is-here')}>
            <button type="button" aria-label={`Step ${i + 1}: ${step.title}`} data-tip={step.title} aria-current={i === at ? 'step' : undefined} onClick={() => goTo(i)} />
          </li>
        ))}
      </ol>
    </header>
  );
}

const LEADS_THERE: readonly Check['when'][] = ['view', 'circuit'];

function Task({ text, done, help, check }: { text: string; done: boolean; help?: Action[]; check: Check }) {
  const [busy, setBusy] = useState(false);
  const act = async (actions: Action[]): Promise<void> => {
    setBusy(true);
    try {
      await perform(actions);
    } finally {
      setBusy(false);
    }
  };
  return (
    <div className={classes('task', done && 'is-done')} role="status">
      {done ? <CheckCircleIcon size={22} weight="fill" /> : <CircleIcon size={22} />}
      <p>
        <Line text={text} />
      </p>
      {help && !done && (
        <Button size="s" disabled={busy} onClick={() => void act(help)}>
          {LEADS_THERE.includes(check.when) ? 'Take me there' : 'Do it for me'}
        </Button>
      )}
      {done && <span className="task-done">Done</span>}
    </div>
  );
}

function StepWidget({ step, onSolved }: { step: Step; onSolved: () => void }) {
  const widget = step.widget;
  switch (widget?.kind) {
    case 'weights':
      return <Weights trits={widget.trits} goal={widget.goal} onSolved={onSolved} />;
    case 'gates':
      return <GateBench names={widget.names} />;
    case 'adder':
      return <AdderRow trits={widget.trits} goal={widget.goal} onSolved={onSolved} />;
    case 'threads':
      return <TwoThreads program={widget.program} goal={widget.goal} onSolved={onSolved} />;
    case 'quiz':
      return <Quiz {...widget} onSolved={onSolved} />;
    default:
      return null;
  }
}
