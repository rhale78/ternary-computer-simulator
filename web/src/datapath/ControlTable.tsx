import { classes } from '../design';
import { CONTROL_LINES, linesIn, type LineState } from './model/control';
import { occupied, STAGE_TITLES, textIn, type Moment, type Stage } from './model/moment';

const SHOWN = [1, 2, 3, 4] as const;
const LETTERS = 'FDEMW';

/** All control lines, and how far each one has come with its instruction. */
export function ControlTable({ now, before, colours }: { now: Moment; before: Moment | null; colours: readonly (number | null)[] }) {
  const states = new Map(SHOWN.map((stage) => [stage, new Map(linesIn(stage, now, before).map((state) => [state.line.name, state]))]));
  return (
    <div className="control-table" role="tabpanel" aria-label="Control lines">
      <table>
        <thead>
          <tr>
            <th scope="col">Line</th>
            <th scope="col">Decides</th>
            <th scope="col" data-tip="The stages that act on the line">Used in</th>
            {SHOWN.map((stage: Stage) => (
              <th key={stage} scope="col" className={classes('control-stage', colours[stage] !== null && `kind-${colours[stage]}`)}>
                {STAGE_TITLES[stage]} <span className="code">{textIn(now, stage)}</span>
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {CONTROL_LINES.map((line) => (
            <tr key={line.name}>
              <th scope="row">{line.name}</th>
              <td>{line.about}</td>
              <td>{line.used.map((stage) => LETTERS[stage]).join(' ')}</td>
              {SHOWN.map((stage) => (
                <Cell key={stage} state={states.get(stage)!.get(line.name)} stage={stage} filled={occupied(now, stage)} />
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function Cell({ state, stage, filled }: { state: LineState | undefined; stage: Stage; filled: boolean }) {
  if (!state) {
    return <td className="control-ended" />;
  }
  const { level, meaning, matters, changed, line } = state;
  const active = matters && filled;
  return (
    <td className={classes(!active && 'control-idle', line.used.includes(stage) && 'control-used', changed && 'control-changed')} data-tip={`${changed ? 'Changed with the last step. ' : ''}${line.used.includes(stage) ? 'This stage acts on it.' : 'Only passes through here.'}`}>
      <b>
        {[...level].map((sign, i) => (
          <span key={i} className={sign === '+' ? 'level-plus' : sign === '-' ? 'level-minus' : 'level-zero'}>{sign === '-' ? '−' : sign}</span>
        ))}
      </b>{' '}
      {!filled ? 'no instruction' : !matters && line.matters ? 'not looked at' : meaning}
    </td>
  );
}
