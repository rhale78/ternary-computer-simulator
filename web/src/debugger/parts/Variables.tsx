import { useState } from 'react';
import { create } from 'zustand';
import { CaretDownIcon } from '@phosphor-icons/react/dist/csr/CaretDown';
import { CaretRightIcon } from '@phosphor-icons/react/dist/csr/CaretRight';
import { CaretUpIcon } from '@phosphor-icons/react/dist/csr/CaretUp';
import { useNavigation } from '../../app/navigation';
import { Button, classes, IconButton } from '../../design';
import { api } from '../../net/api';
import type { StackFrame } from '../../net/protocol';
import { isFast, useCalm } from '../calm';
import { useAtStops } from './useAtStops';
import { VariableRow } from './VariableRow';

/** The server sends the variables of so many calls. */
const MOST_FRAMES = 30;

/** Until the page is loaded again. */
const useOpen = create(() => ({ open: true }));

/** Beside or under the listing: parameters and local variables of the present function and of the functions that wait for it. */
export function Variables() {
  const open = useOpen((state) => state.open);
  return (
    <section className={classes('variables', !open && 'variables-folded')} aria-label="Variables">
      <header>
        <Button size="s" variant="quiet" icon={open ? <CaretDownIcon size={14} /> : <CaretUpIcon size={14} />} aria-expanded={open} onClick={() => useOpen.setState({ open: !open })}>
          Variables
        </Button>
        {open && <Moment />}
      </header>
      {open && <Frames />}
    </section>
  );
}

function Moment() {
  const fast = useCalm((state) => isFast(state.status));
  return fast && <span className="variables-moment">as they were at the last stop</span>;
}

function Frames() {
  const fast = useCalm((state) => isFast(state.status));
  const frames = useAtStops(() => api.get<StackFrame[]>('/stack'), 'variables', true);
  if (!frames || frames.length === 0) {
    return <p className="quiet-note">When the machine stops inside a function, its variables stand here.</p>;
  }
  return (
    <div className="variables-body">
      <table className={classes('variable-table', fast && 'variables-old')}>
        <colgroup>
          <col style={{ width: '28%' }} />
          <col style={{ width: '40%' }} />
          <col />
        </colgroup>
        {frames.map((frame, i) => (
          // Counted from the oldest call, so that a call keeps its rows when a newer one comes or goes.
          <Frame key={`${frames.length - i} ${frame.function}`} frame={frame} isNow={i === 0} isFar={i >= MOST_FRAMES} old={fast} />
        ))}
      </table>
    </div>
  );
}

function Frame({ frame, isNow, isFar, old }: { frame: StackFrame; isNow: boolean; isFar: boolean; old: boolean }) {
  const [chosen, setChosen] = useState<boolean | null>(null);
  const open = chosen ?? isNow;
  const { variables } = frame;
  return (
    <tbody>
      <tr className={classes('variable-frame', isNow && 'variable-frame-now')}>
        <th scope="rowgroup" colSpan={3}>
          <IconButton
            size="s"
            className="variable-caret"
            label={`${open ? 'Close' : 'Open'} the variables of ${frame.function}`}
            aria-expanded={open}
            icon={open ? <CaretDownIcon size={12} /> : <CaretRightIcon size={12} />}
            onClick={() => setChosen(!open)}
          />
          <button type="button" className="frame-name code" onClick={() => useNavigation.getState().showCode(isNow ? null : frame.address)}>
            {frame.function}
          </button>
          <span className="variable-type">
            {frame.file && `${frame.file} line ${frame.line}, `}
            {isNow ? 'runs now' : 'waits for the one above'}
          </span>
        </th>
      </tr>
      {open &&
        (variables && variables.length > 0 ? (
          variables.map((variable) => <VariableRow key={variable.name} variable={variable} old={old} />)
        ) : (
          <tr>
            <td colSpan={3} className="variable-none">
              {variables ? 'No variables on this line.' : isFar ? `Only the newest ${MOST_FRAMES} calls are read.` : 'This is assembly, or the program was built without variables in its symbols.'}
            </td>
          </tr>
        ))}
    </tbody>
  );
}
