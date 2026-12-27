import { useNavigation } from '../app/navigation';
import { LESSONS } from '../lessons/content';
import { goTo, openLesson } from '../lessons/progress';
import type { Counters, Features } from '../net/protocol';
import { causeRows, GROUPS, groupOf, type Cause } from './model/causes';

/** Opens an example beside the figures: the step of a lesson, or the pipeline itself. */
function showExample({ lesson }: Cause): void {
  const found = lesson && LESSONS.find(({ id }) => id === lesson.id);
  if (found) {
    openLesson(found);
    goTo(found.steps.findIndex(({ title }) => title === lesson.step));
  }
  useNavigation.getState().setPanes(['performance', found ? 'lessons' : 'pipeline']);
}

export const Swatch = ({ color }: { color: string }) => <i className="swatch" style={{ background: color }} />;

/** The names of the colours, in the order of the stack. */
export function Legend({ groups }: { groups: boolean[] }) {
  return (
    <ul className="legend">
      {GROUPS.map(
        ({ id, name, color }, i) =>
          groups[i] && (
            <li key={id}>
              <Swatch color={color} />
              {name}
            </li>
          ),
      )}
    </ul>
  );
}

/** Every cause that cost something, with what the hardware did and what would help. */
export function CauseTable({ counters, features, caption }: { counters: Counters; features: Features; caption: string }) {
  const { rows, none } = causeRows(counters);
  if (rows.length === 0) {
    return null;
  }
  return (
    <>
      <table className="cause-table">
        <caption>{caption}</caption>
        <thead>
          <tr>
            <th scope="col">Cause</th>
            <th scope="col">Cycles</th>
            <th scope="col">Share</th>
          </tr>
        </thead>
        <tbody>
          {rows.map(({ cause, cycles, share }) => (
            <tr key={cause.id}>
              <th scope="row">
                <button type="button" data-tip={cause.lesson ? `Show an example: the lesson step "${cause.lesson.step}"` : 'Show an example in the pipeline'} onClick={() => showExample(cause)}>
                  <Swatch color={groupOf(cause.id).color} />
                  {cause.name}
                </button>
                <span>
                  {cause.happens} {cause.helps(features)}
                </span>
              </th>
              <td>{cycles.toLocaleString('en')}</td>
              <td>{share < 0.001 ? 'under 0.1 %' : `${(share * 100).toFixed(1)} %`}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {none.length > 0 && <p className="perf-help">No cycle went to: {none.map(({ name }) => name.toLowerCase()).join(', ')}.</p>}
    </>
  );
}
