import { classes } from '../design';
import { useMachine } from '../net/stores';

/** The four quarters of a clock cycle, in the order of Status.phase. */
export const QUARTERS = [
  { level: '-', sign: '−', says: 'logic settles', more: 'The clock is at −. The registers hold still, and the new values run through the gates behind them until nothing changes any more.' },
  { level: '0', sign: '0', says: 'both closed', more: 'The clock passes 0 on its way up. Both halves of every register are closed, so a new value cannot slip through two registers at once.' },
  { level: '+', sign: '+', says: 'registers change', more: 'The clock is at +. Every register that is told to load shows its new value now. This is the moment between two cycles.' },
  { level: '0', sign: '0', says: 'both closed', more: 'The clock passes 0 on its way down. Both halves of every register are closed again.' },
] as const;

export function ClockStrip() {
  const phase = useMachine((state) => state.status?.phase ?? 0);
  const cycle = useMachine((state) => state.status?.cycles ?? 0);
  return (
    <div className="clock-strip" role="group" aria-label="The clock">
      <span className="clock-cycle" data-tip="Clock cycles since the reset">
        Cycle <span>{cycle.toLocaleString('en')}</span>
      </span>
      <ol>
        {QUARTERS.map((quarter, i) => (
          <li key={i} className={classes(phase === i && 'quarter-now')} aria-current={phase === i ? 'step' : undefined} data-tip={quarter.more}>
            <b className={quarter.level === '+' ? 'level-plus' : quarter.level === '-' ? 'level-minus' : 'level-zero'}>{quarter.sign}</b> <span>{quarter.says}</span>
          </li>
        ))}
      </ol>
    </div>
  );
}
