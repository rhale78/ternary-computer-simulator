import { useRef, useState } from 'react';
import { PlusIcon } from '@phosphor-icons/react/dist/csr/Plus';
import { XIcon } from '@phosphor-icons/react/dist/csr/X';
import { Button, classes, IconButton, Select } from '../design';
import { api, ApiError } from '../net/api';
import type { BenchResult, Features } from '../net/protocol';
import { useMachine } from '../net/stores';
import { CauseTable, Legend } from './Causes';
import { biggestChange, CAUSES, GROUPS, groupCycles } from './model/causes';
import { ALL_ON, explainRun, nameRun, stepsDown, stepsUp, SWITCHES, withSwitch } from './model/compare';

const PROGRAMS = [
  { value: 'CHKDSK', label: 'CHKDSK, checks drive C' },
  { value: 'C:\\SAMPLES\\TRITS', label: 'TRITS, counts in balanced ternary' },
  { value: 'TREE', label: 'TREE, prints all folders' },
  { value: 'C:\\SAMPLES\\ADDER', label: 'ADDER, adds with trits' },
  { value: 'C:\\SAMPLES\\PIPES', label: 'PIPES, two processes talk' },
  { value: 'C:\\SAMPLES\\LOCKS', label: 'LOCKS, two processes compete' },
  { value: '', label: 'Another command' },
];
const MOST_RUNS = 12;
type Mode = 'up' | 'down' | 'now' | 'own';

/** Runs one program several times on machines of its own, each with other features, and explains what they changed. */
export function Compare() {
  const [program, setProgram] = useState(PROGRAMS[0].value);
  const [command, setCommand] = useState('');
  const [mode, setMode] = useState<Mode>('up');
  const [own, setOwn] = useState<Features[]>(() => [ALL_ON, { ...ALL_ON, prediction: false }]);
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState('');
  const [results, setResults] = useState<{ mode: Mode; runs: BenchResult[] } | null>(null);
  const abort = useRef<AbortController | null>(null);

  const typed = program || command.trim();
  const measure = async (): Promise<void> => {
    const present = useMachine.getState().status?.features ?? ALL_ON;
    const runs = mode === 'up' ? stepsUp() : mode === 'down' ? stepsDown() : mode === 'now' ? [present] : own;
    // The processor stays the one that is built in. Its adder changes only how fast the clock could be, its caches and its page guard change the cycles.
    const { fastAdder, largeCache, largeGuard } = present;
    setBusy(true);
    setProblem('');
    const control = new AbortController();
    abort.current = control;
    try {
      const answer = await api.post<BenchResult[]>('/bench', { program: typed, features: runs.map((run) => ({ ...run, fastAdder, largeCache, largeGuard })) }, control.signal);
      if (!control.signal.aborted) {
        setResults({ mode, runs: answer });
      }
    } catch (error) {
      if (!control.signal.aborted) {
        setProblem(error instanceof ApiError ? error.message : 'The comparison did not work. Is the server running?');
      }
    } finally {
      if (abort.current === control) {
        setBusy(false);
      }
    }
  };
  const cancel = (): void => {
    abort.current?.abort();
    abort.current = null;
    setBusy(false);
  };
  const change = (index: number, next: Features): void => setOwn(own.map((run, i) => (i === index ? next : run)));

  return (
    <section className="perf-part">
      <h2>What do the features bring?</h2>
      <p className="perf-help">
        One program runs several times, each time on a fresh machine with other features. Your machine is not touched. The program has to end by itself, without waiting for a key.
      </p>
      <form
        className="compare-form"
        onSubmit={(event) => {
          event.preventDefault();
          void measure();
        }}
      >
        <Select label="Program" value={program} onChange={setProgram} options={PROGRAMS} />
        {program === '' && (
          <input className="field code" aria-label="Command to run" placeholder="C:\BIN\SORT C:\README.TXT" value={command} spellCheck={false} onChange={(event) => setCommand(event.target.value)} />
        )}
        <Select
          label="What to compare"
          value={mode}
          onChange={setMode}
          options={[
            { value: 'up', label: 'Add one feature after the other' },
            { value: 'down', label: 'Take one feature away' },
            { value: 'now', label: 'Nothing, only measure it as my machine is set' },
            { value: 'own', label: 'My own choice' },
          ]}
        />
        {busy ? (
          // The keys keep the two apart. One button that turned into the other during a click would submit the form again.
          <Button key="stop" onClick={cancel}>
            Stop waiting
          </Button>
        ) : (
          <Button key="go" type="submit" variant="main" disabled={typed === ''}>
            {mode === 'now' ? 'Measure' : 'Compare'}
          </Button>
        )}
        <span role="status" className="perf-help">
          {busy && 'Measuring. A long program can take a minute.'}
        </span>
      </form>
      {mode === 'own' && (
        <div className="perf-scroll">
          <table className="own-runs">
            <thead>
              <tr>
                <th scope="col">Run</th>
                {SWITCHES.map(({ key, name }) => (
                  <th key={key} scope="col">
                    {name[0].toUpperCase() + name.slice(1)}
                  </th>
                ))}
                <th scope="col">Wait states</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {own.map((run, i) => (
                <tr key={i}>
                  <th scope="row">{i + 1}</th>
                  {SWITCHES.map(({ key, name }) => (
                    <td key={key}>
                      <input
                        type="checkbox"
                        aria-label={`Run ${i + 1}, ${name}`}
                        checked={run[key]}
                        disabled={!run.pipeline && (key === 'forwarding' || key === 'prediction')}
                        onChange={(event) => change(i, withSwitch(run, key, event.target.checked))}
                      />
                    </td>
                  ))}
                  <td>
                    <Select
                      size="s"
                      label={`Run ${i + 1}, wait states`}
                      value={String(run.waitStates)}
                      onChange={(value) => change(i, { ...run, waitStates: Number(value) })}
                      options={['0', '1', '2', '4', '8'].map((value) => ({ value, label: value }))}
                    />
                  </td>
                  <td>
                    <IconButton size="s" label={`Remove run ${i + 1}`} icon={<XIcon size={13} />} disabled={own.length < 2} onClick={() => setOwn(own.filter((_, at) => at !== i))} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          <Button size="s" icon={<PlusIcon size={13} />} disabled={own.length >= MOST_RUNS} onClick={() => setOwn([...own, own[own.length - 1]])}>
            Add a run
          </Button>
        </div>
      )}
      {problem && (
        <p className="perf-problem" role="alert">
          {problem}
        </p>
      )}
      {results && <Results {...results} />}
    </section>
  );
}

function Results({ mode, runs }: { mode: Mode; runs: BenchResult[] }) {
  const most = Math.max(...runs.map((run) => run.counters.cycles));
  // Going up, each step is compared with the one before. Otherwise all are compared with the first.
  const referenceOf = (i: number): BenchResult | undefined => (i === 0 ? undefined : mode === 'up' ? runs[i - 1] : runs[0]);
  const best = Math.min(...runs.map((run) => run.counters.cycles));
  const stacks = runs.map((run) => groupCycles(run.counters));
  return (
    <>
      <h3>Clock cycles of {runs[0].program}, shorter is better</h3>
      <Legend groups={GROUPS.map((_, group) => stacks.some((stack) => stack[group] > 0))} />
      <ol className="runs">
        {runs.map((run, i) => {
          const reference = referenceOf(i);
          const { counters } = run;
          return (
            <li key={i} className={classes(counters.cycles === best && 'run-best')}>
              <strong>{nameRun(run.features, reference?.features)}</strong>
              <span
                className="run-bar"
                data-tip={[
                  `${counters.cycles.toLocaleString('en')} cycles for ${counters.instructions.toLocaleString('en')} instructions`,
                  ...GROUPS.map(({ name }, group) => (stacks[i][group] > 0 ? `${name}: ${stacks[i][group].toLocaleString('en')}` : '')).filter(Boolean),
                ].join('\n')}
              >
                <span className="run-stack" style={{ width: `${(counters.cycles / most) * 100}%` }}>
                  {GROUPS.map(({ id, color }, group) => stacks[i][group] > 0 && <i key={id} style={{ flexGrow: stacks[i][group], background: color }} />)}
                </span>
                <span className="value">{counters.cycles.toLocaleString('en')}</span>
              </span>
              {reference && <span className="run-why">{[explainRun(reference, run), biggestChange(reference.counters, counters)].filter(Boolean).join(' ')}</span>}
            </li>
          );
        })}
      </ol>
      {runs.length === 1 && <CauseTable counters={runs[0].counters} features={runs[0].features} caption="From start to end" />}
      {runs.length > 1 && (
        <details>
          <summary>Every cause as a table, in cycles</summary>
          <div className="perf-scroll">
            <table className="run-table">
              <thead>
                <tr>
                  <th scope="col">Run</th>
                  {CAUSES.map(({ id, name }) => (
                    <th key={id} scope="col">
                      {name}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {runs.map(({ features, counters }, i) => (
                  <tr key={i}>
                    <th scope="row">{nameRun(features, referenceOf(i)?.features)}</th>
                    {counters.causes.map((cycles, cause) => (
                      <td key={CAUSES[cause].id}>{cycles.toLocaleString('en')}</td>
                    ))}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </details>
      )}
      <details>
        <summary>All counters as a table</summary>
        <div className="perf-scroll">
          <table className="run-table">
            <thead>
              <tr>
                <th scope="col">Run</th>
                <th scope="col">Cycles</th>
                <th scope="col">Instructions</th>
                <th scope="col">Cycles each</th>
                <th scope="col">Wrong guesses</th>
                <th scope="col">Fetches from memory</th>
                <th scope="col">Loads from memory</th>
              </tr>
            </thead>
            <tbody>
              {runs.map(({ features, counters }, i) => (
                <tr key={i}>
                  <th scope="row">{nameRun(features, referenceOf(i)?.features)}</th>
                  {[counters.cycles, counters.instructions].map((value, column) => (
                    <td key={column}>{value.toLocaleString('en')}</td>
                  ))}
                  <td>{(counters.cycles / counters.instructions).toFixed(2)}</td>
                  <td>{features.pipeline && features.prediction ? counters.mispredicted.toLocaleString('en') : 'no guesses'}</td>
                  <td>{features.icache ? counters.icacheMisses.toLocaleString('en') : 'all'}</td>
                  <td>{features.dcache ? counters.dcacheMisses.toLocaleString('en') : 'all'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </details>
    </>
  );
}
