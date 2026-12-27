import { decimalRoom, Slot, WORD_TRITS } from '../design';
import type { DevicesBlock, Trit } from '../net/protocol';
import { Lamp } from './Bank';
import { COUNTERS, counterName, countsWhat, inOverTime, onForShare, outInWords, outOverTime, periodInCycles, PINS, type Run, type Counter, type Outside, type Sample } from './model';
import { Switch } from './Switch';

const NOTHING: Counter = { count: 0, reload: 0, compare: 0, mode: 0, out: 0, in: 0 };
const ROOM = decimalRoom(WORD_TRITS);
const Y = { 1: 3, 0: 15, [-1]: 27 } as const;
const COLOUR = { 1: 'is-plus', 0: 'is-zero', [-1]: 'is-minus' } as const;
const WIDTH = 1000;
/** More periods than this in a strip, and its lines run together. */
const MOST_PERIODS = 80;

interface StripProps {
  name: string;
  runs: readonly Run[];
  /** The latest look, in cycles. */
  to: number;
  span: number;
  /** The pulses are too fast to be drawn: OUT is + for this part of the time. */
  blurred: number | null;
}

/** One wire over time. Time ends at the right with the latest look at the machine. */
function Strip({ name, runs, to, span, blurred }: StripProps) {
  const x = (cycles: number): number => WIDTH - ((to - cycles) / span) * WIDTH;
  const middle = blurred === null ? 0 : Y[-1] + (Y[1] - Y[-1]) * blurred;
  return (
    <svg className="pin-strip" viewBox={`0 0 ${WIDTH} 30`} preserveAspectRatio="none" role="img" aria-label={`${name} over time`}>
      <line className="pin-strip-zero" x1="0" x2={WIDTH} y1={Y[0]} y2={Y[0]} />
      {blurred !== null && (
        <>
          <rect className="pin-strip-blur" x="0" width={WIDTH} y={Y[1]} height={Y[-1] - Y[1]} />
          <line className="pin-strip-mean" x1="0" x2={WIDTH} y1={middle} y2={middle} />
        </>
      )}
      {runs.slice(1).map((run, i) => (
        <line key={`e${run.from}`} className="pin-strip-edge" x1={x(run.from)} x2={x(run.from)} y1={Y[runs[i].level]} y2={Y[run.level]} />
      ))}
      {runs.map((run) => (
        <line key={run.from} className={COLOUR[run.level]} x1={x(run.from)} x2={x(run.to)} y1={Y[run.level]} y2={Y[run.level]} />
      ))}
    </svg>
  );
}

interface CountersProps {
  registers: DevicesBlock['counters'] | undefined;
  outside: Outside | undefined;
  samples: readonly Sample[];
  /** Cycles from the left end of the strips to the right. */
  span: number;
  springs: boolean;
  disabled: boolean;
  onMove: (contact: number, level: Trit | null) => void;
}

export function Counters({ registers, outside, samples, span, springs, disabled, onMove }: CountersProps) {
  const list = registers?.list ?? [NOTHING, NOTHING, NOTHING];
  const to = samples[samples.length - 1]?.cycles ?? 0;
  return (
    <ol className="pin-counters">
      {COUNTERS.map((number, i) => {
        const counter = list[i];
        const share = onForShare(counter);
        const period = periodInCycles(list, i);
        const tooFast = share !== null && period !== null && period * MOST_PERIODS < span;
        const name = counterName(number);
        return (
          <li key={number}>
            <div className="pin-counter-words">
              <h3>Counter {name}</h3>
              <p>{countsWhat(number, counter.mode, counter.reload)}</p>
              <dl>
                <dt>Count</dt>
                <dd>
                  <Slot ch={ROOM} align="end">
                    {counter.count.toLocaleString('en-US')}
                  </Slot>
                </dd>
                <dt>Period</dt>
                <dd>
                  <Slot ch={ROOM} align="end">
                    {counter.reload.toLocaleString('en-US')}
                  </Slot>
                </dd>
                <dt>Compare</dt>
                <dd>
                  <Slot ch={ROOM} align="end">
                    {counter.compare.toLocaleString('en-US')}
                  </Slot>
                </dd>
              </dl>
            </div>
            <div className="pin-counter-wires">
              <span className="pin-contact" aria-hidden />
              <strong>OUT</strong>
              <Lamp level={counter.out} lit name={`OUT of counter ${name}`} />
              <Strip name={`OUT of counter ${name}`} runs={tooFast ? [] : outOverTime(samples, i, to - span)} to={to} span={span} blurred={tooFast ? share : null} />
              <span className="pin-contact" aria-hidden />
              <strong>IN</strong>
              <Lamp level={counter.in} lit={false} name={`IN of counter ${name}`} />
              <Strip name={`IN of counter ${name}`} runs={inOverTime(samples, i, to - span)} to={to} span={span} blurred={null} />
              <p>{outInWords(share, tooFast)}</p>
              <Switch name={`IN of counter ${name}`} level={outside?.[PINS + i] ?? null} springs={springs} disabled={disabled} onMove={(level) => onMove(PINS + i, level)} />
            </div>
          </li>
        );
      })}
    </ol>
  );
}
