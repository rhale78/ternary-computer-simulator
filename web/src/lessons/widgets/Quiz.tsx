import { useId, useState } from 'react';
import { classes } from '../../design';
import { Line } from '../Prose';
import type { Widget } from '../model';

type QuizProps = Extract<Widget, { kind: 'quiz' }> & { onSolved: () => void };

/** One question. Every answer explains itself, the wrong ones too. */
export function Quiz({ question, answers, onSolved }: QuizProps) {
  const name = useId();
  const [chosen, setChosen] = useState<number | null>(null);
  return (
    <fieldset className="widget quiz">
      <legend>
        <Line text={question} />
      </legend>
      {answers.map((answer, i) => {
        const open = chosen === i;
        return (
          <label key={i} className={classes('quiz-answer', open && (answer.right ? 'is-right' : 'is-wrong'))}>
            <input
              type="radio"
              name={name}
              checked={open}
              onChange={() => {
                setChosen(i);
                if (answer.right) {
                  onSolved();
                }
              }}
            />
            <span>
              <Line text={answer.text} />
              {open && (
                <span className="quiz-why" role="status">
                  <strong>{answer.right ? 'Right. ' : 'Not quite. '}</strong>
                  <Line text={answer.why} />
                </span>
              )}
            </span>
          </label>
        );
      })}
    </fieldset>
  );
}
