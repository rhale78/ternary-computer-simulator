import { useEffect, useMemo, useRef, type KeyboardEvent } from 'react';
import { CopyIcon } from '@phosphor-icons/react/dist/csr/Copy';
import { DownloadSimpleIcon } from '@phosphor-icons/react/dist/csr/DownloadSimple';
import { Button, classes, Empty, toast, TritText } from '../../design';
import { partOf } from '../model/circuit';
import { INPUTS } from '../model/library';
import { pieceOf, presentRow, tableText, truthTable, valuesOf } from '../sim/table';
import { signOf } from '../sim/words';
import type { Bench } from '../work/bench';
import { download } from './files';

/** All input combinations of the circuit or of the selected piece. A click on a row sets the switches. */
export function TablePanel({ bench }: { bench: Bench }) {
  const { circuit, selection, sim } = bench;
  // With flip-flops the table depends on what they hold, so it follows the simulation.
  const moment = sim.remembers ? bench.version : 0;
  const { piece, table } = useMemo(() => {
    const cut = pieceOf(circuit, bench.library, selection.parts);
    return { piece: cut, table: truthTable(cut, bench.library, sim) };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [bench, circuit, selection.parts, moment]);
  const now = typeof table === 'string' ? -1 : presentRow(table, piece, sim);
  const row = useRef<HTMLTableRowElement>(null);
  useEffect(() => {
    // Braces matter: newer browsers return a promise here, which React would take for a clean-up function.
    void row.current?.scrollIntoView({ block: 'nearest' });
  }, [now]);

  if (typeof table === 'string') {
    return <Empty title="No table yet">{table}</Empty>;
  }
  const chosen = bench.chosen;
  const whole = piece.standsFor.size === 0;
  const title = whole ? bench.file.name : chosen ? chosen.name || bench.library.title(chosen.type) : `Selected parts of ${bench.file.name}`;
  const text = (): string => tableText(table, title);
  const columns = [...table.inputs, ...table.outputs];
  const set = (levels: Uint8Array): void => {
    bench.setInputs(valuesOf(table.inputs, levels));
  };
  const settable = table.inputs.every((column) => INPUTS.has(partOf(circuit, column.part)?.type ?? ''));
  /** The rows are one stop of the Tab key. The arrow keys go from row to row and set the switches on the way. */
  const walk = (event: KeyboardEvent<HTMLElement>, at: number): void => {
    const to = { ArrowUp: at - 1, ArrowDown: at + 1, Enter: at, ' ': at }[event.key];
    const levels = to === undefined ? undefined : table.rows[to];
    if (to === undefined || !levels) {
      return;
    }
    event.preventDefault();
    set(levels);
    (event.currentTarget.parentElement?.children[to] as HTMLElement | undefined)?.focus();
  };
  return (
    <div className="lab-table-panel">
      <div className="lab-table-head">
        <h3>{title}</h3>
        <Button size="s" icon={<CopyIcon size={14} />} onClick={() => void navigator.clipboard.writeText(text()).then(() => toast('The table is copied.'), () => toast({ text: 'The browser does not allow copying here. Use Save instead.', level: 'warning' }))}>
          Copy
        </Button>
        <Button size="s" icon={<DownloadSimpleIcon size={14} />} onClick={() => download(`${title}.txt`, text(), 'text/plain')}>
          Save
        </Button>
      </div>
      <p className="help">
        {table.rows.length} rows. {settable ? 'Click a row to set the switches.' : 'The gold row is what the bench shows now.'}
      </p>
      {table.note && <p className="lab-note">{table.note}</p>}
      <div className="lab-table-scroll">
        <table className="lab-table">
          <thead>
            <tr>
              {columns.map((column, i) => (
                <th key={i} className={classes(i === table.inputs.length && 'lab-table-out')}>
                  {column.label}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {table.rows.map((levels, r) => (
              <tr key={r} ref={r === now ? row : undefined} aria-current={r === now || undefined} className={classes(settable && 'lab-row-set')} {...(settable && { tabIndex: r === Math.max(0, now) ? 0 : -1, onClick: () => set(levels), onKeyDown: (event: KeyboardEvent<HTMLElement>) => walk(event, r) })}>
                {[...levels].map((level, i) => (
                  <td key={i} className={classes(i === table.inputs.length && 'lab-table-out')}>
                    <TritText value={signOf(level)} />
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}
