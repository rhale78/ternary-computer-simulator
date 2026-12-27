import { useEffect } from 'react';
import { useNavigation } from '../app/navigation';
import { Button, formatHz } from '../design';
import type { Counters } from '../net/protocol';
import { useBlocks, useMachine } from '../net/stores';
import { useCalm } from '../debugger/calm';
import { Compare } from './Compare';
import { CauseTable, Legend } from './Causes';
import { StackChart } from './StackChart';
import { GROUPS, groupCycles, perInstruction, total as sumOf } from './model/causes';
import { combine, NO_COUNTERS, rate, topMix } from './model/figures';
import { CAPACITY, SAMPLE_MS, startSampling, useHistory } from './useHistory';
import './performance.css';

const MIX_ROWS = 10;
/** Samples that the figures beside the chart are taken from: about the last five seconds. */
const RECENT = 10;

const percent = (value: number | null): string => (value === null ? 'not yet' : `${(value * 100).toFixed(1)} %`);
const whole = (value: number): string => value.toLocaleString('en');

/** How well the processor is doing, and why. */
export default function PerformanceView() {
  useBlocks(['status', 'stats'], 4);
  useEffect(startSampling, []);
  return (
    <div className="on-film perf-view">
      <Now />
      <Mix />
      <Engines />
      <Compare />
    </div>
  );
}

function Now() {
  const samples = useHistory((state) => state.samples);
  const total = useCalm((state) => state.stats?.total, 1) ?? NO_COUNTERS;
  const features = useCalm((state) => state.status?.features, 1);
  const recent = samples.slice(-RECENT).reduce<Counters>((sum, sample) => (sample ? combine(sum, sample, (a, b) => a + b) : sum), NO_COUNTERS);
  const running = useCalm((state) => state.status?.running ?? false, 2);
  const stack = perInstruction(recent);
  const stacks = samples.map((sample) => sample && perInstruction(sample));
  const slept = rate(groupCycles(recent)[GROUPS.length - 1], recent.cycles) ?? 0;
  const figures: { name: string; off: boolean; value: number | null; help: string; ever: number | null }[] = [
    {
      name: 'Branches guessed right',
      off: features?.prediction === false,
      value: rate(recent.branches - recent.mispredicted, recent.branches),
      help: `${whole(recent.mispredicted)} of ${whole(recent.branches)} guesses in the last seconds were wrong. Each costs two cycles.`,
      ever: rate(total.branches - total.mispredicted, total.branches),
    },
    {
      name: 'Instructions found in the cache',
      off: features?.icache === false,
      value: rate(recent.icacheHits, recent.icacheHits + recent.icacheMisses),
      help: `${whole(recent.icacheMisses)} fetches in the last seconds had to go to memory.`,
      ever: rate(total.icacheHits, total.icacheHits + total.icacheMisses),
    },
    {
      name: 'Data found in the cache',
      off: features?.dcache === false,
      value: rate(recent.dcacheHits, recent.dcacheHits + recent.dcacheMisses),
      help: `${whole(recent.dcacheMisses)} loads in the last seconds had to go to memory.`,
      ever: rate(total.dcacheHits, total.dcacheHits + total.dcacheMisses),
    },
  ];
  return (
    <section className="perf-part">
      <h2>Where the cycles go</h2>
      <p className="perf-help">
        {stack === null
          ? samples.length === 0
            ? 'The chart begins when the machine runs.'
            : 'The CPU sleeps, because no program has work for it.'
          : `${running ? 'At the moment' : 'Before it stopped'} an instruction ${running ? 'takes' : 'took'} ${sumOf(stack).toFixed(2)} cycles on average. One of them is work, and with the pipeline that would be enough. The rest is waiting.`}
        {stack !== null && slept >= 0.01 && ` The CPU ${running ? 'sleeps' : 'slept'} ${Math.round(slept * 100)} % of the time; that is not counted here.`}
      </p>
      <StackChart
        label="Cycles per instruction over the last two minutes, cut into their causes"
        samples={stacks}
        end={running ? 'now' : 'when it stopped'}
        capacity={CAPACITY}
        stepMs={SAMPLE_MS}
        describe={(i) => {
          const sample = samples[i];
          const each = stacks[i];
          const what = !sample ? 'not measured' : !each ? 'asleep' : `${sumOf(each).toFixed(2)} cycles per instruction`;
          return `${(((samples.length - 1 - i) * SAMPLE_MS) / 1000).toFixed(1)} s ${running ? 'ago' : 'before it stopped'}: ${what}`;
        }}
      />
      <Legend groups={GROUPS.map(({ id }, i) => id !== 'asleep' && (id === 'work' || stacks.some((one) => one !== null && one[i] >= 0.005)))} />
      {features && <CauseTable counters={recent} features={features} caption="The last five seconds" />}
      <p className="perf-help">
        Every cycle has exactly one cause. When several instructions wait at once, the oldest one decides, because all others stand behind it. Click a cause to see an example.
      </p>
      <h3>Guesses and caches</h3>
      <dl className="figures">
        {figures.map((figure) => (
          <div key={figure.name} data-tip={figure.off ? undefined : figure.help}>
            <dt>{figure.name}</dt>
            <dd>{figure.off ? 'switched off' : percent(figure.value)}</dd>
            <dd className="figure-ever">{figure.off ? '' : `${percent(figure.ever)} since the reset`}</dd>
          </div>
        ))}
      </dl>
    </section>
  );
}

function Mix() {
  const mix = useCalm((state) => (state.stats && state.stats.mix.length > 0 ? state.stats.mix : null), 1);
  const rows = topMix(mix ?? [], MIX_ROWS);
  const most = Math.max(...rows.map((row) => row.share), 0.01);
  return (
    <section className="perf-part">
      <h2>What the instructions are</h2>
      {rows.length === 0 ? (
        <p className="perf-help">Appears while a program runs on the fast engine.</p>
      ) : (
        <ul className="mix">
          {rows.map((row) => (
            <li key={row.name}>
              <span className="code">{row.name}</span>
              <span className="mix-bar">
                <i style={{ width: `${(row.share / most) * 100}%` }} />
                <span className="value">{(row.share * 100).toFixed(1)} %</span>
              </span>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

function Engines() {
  const status = useCalm((state) => state.status, 1);
  if (!status) {
    return null;
  }
  const share = status.engineNow === 'fast' ? 0 : status.circuitShare;
  const inCircuits = share * status.actualHz;
  return (
    <section className="perf-part">
      <h2>Who computes this</h2>
      <p className="perf-help">
        {!status.running
          ? 'The machine stands still. '
          : share >= 0.99
            ? `Every one of the ${formatHz(status.actualHz)} cycles is computed gate by gate. `
            : share === 0
              ? `The fast engine computes all of the ${formatHz(status.actualHz)}. `
              : `Of ${formatHz(status.actualHz)}, ${formatHz(inCircuits)} are computed gate by gate and the rest by the fast engine. `}
        Both give the same results. The fast engine works out the cycles from the rules of the pipeline and the caches, so the figures above hold for either.
      </p>
      <Button size="s" onClick={() => useNavigation.getState().show('pipeline')} disabled={useMachine.getState().status === null}>
        Look into the pipeline
      </Button>
    </section>
  );
}
