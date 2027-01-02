import { useEffect, useState } from 'react';
import { CpuIcon } from '@phosphor-icons/react/dist/csr/Cpu';
import { Button, Popover, Slider, Toggle } from '../design';
import { cells } from '../net/api';
import { connection } from '../net/client';
import type { ClockSync, DesignDto, EngineMode, Features, Status } from '../net/protocol';
import { useMachine } from '../net/stores';
import { aheadText } from './clockSetting';
import { clockNote, designFacts } from './designFacts';

const ENGINES: { mode: EngineMode; label: string; help: string }[] = [
  { mode: 'auto', label: 'Automatic', help: 'Programs run fast; whatever circuit you look at is computed gate by gate for real moments of the program.' },
  { mode: 'fast', label: 'Fast engine only', help: 'Runs instructions, computes no circuits. Circuit views stand still.' },
  { mode: 'gates', label: 'Every gate', help: 'The whole processor is computed gate by gate. Thousands of times slower, nothing skipped.' },
  { mode: 'transistors', label: 'Every transistor', help: 'The same, one level deeper. For single steps and very slow clocks.' },
];

const SWITCHES: { key: Exclude<keyof Features, 'waitStates'>; label: string; help: string }[] = [
  { key: 'pipeline', label: 'Pipeline', help: 'Works on up to five instructions at once, each in another stage.' },
  { key: 'forwarding', label: 'Forwarding', help: 'Hands a fresh result straight to the next instruction instead of waiting until it is stored.' },
  { key: 'prediction', label: 'Branch prediction', help: 'Guesses where a jump will go, so that the pipeline stays full.' },
  { key: 'icache', label: 'Instruction cache', help: 'Keeps recent instructions close, because memory is slow.' },
  { key: 'dcache', label: 'Data cache', help: 'The same for the numbers a program works with.' },
  { key: 'guard', label: 'Page guard', help: 'Stops ordinary programs at memory that is not their own. TernDOS switches it on when it starts.' },
  { key: 'fastAdder', label: 'Carry-select adder', help: 'Adds with fewer gates in a row. Rebuilds the processor, which takes a moment.' },
  { key: 'largeCache', label: 'Large caches', help: '2,187 places in both caches, which keep the upper RAM too. Without them it is 729, for the RAM only: programs in the upper RAM take about twice as long, others up to a fifth longer, and 52,488 memory cells are saved, which the numbers of the board leave out. Rebuilds the processor.' },
  {
    key: 'largeGuard',
    label: 'Large page guard',
    help: 'Remembers 81 pages instead of 27, in memory cells instead of flip-flops. Programs that jump about in much memory ask the kernel less often; small programs notice nothing. Its memory cells have 39,204 transistors, which the numbers of the board leave out. Rebuilds the processor, which takes a moment.',
  },
  { key: 'mathChip', label: 'Math chip', help: 'U25 adds, subtracts, multiplies and divides numbers with a fraction. Without it programs do the same sums themselves, with the same results. FLOATS /T measures both. Works at once, also while a program runs.' },
];

/** Measured with `tern bench` on 2026-12-26, see docs/hardware/video.md. */
const VIDEOS: { everyGate: boolean; label: string; help: string }[] = [
  { everyGate: false, label: 'Video: quick', help: 'The video chip and the memory chips are computed as whole parts. Block diagrams show how they work.' },
  {
    everyGate: true,
    label: 'Video: every gate',
    help: 'The way from the video memory to the monitor and the gates around all memory chips are real circuits, with a memory cell to look into. Circuits then run about a fifth slower, and the longest path needs 7 to 8 % more time with either adder. Programs run as before. Rebuilds the board.',
  },
];

const SYNCS: { mode: ClockSync; label: string; help: string }[] = [
  { mode: 'second', label: 'Every second', help: 'Always right, however fast or slow the machine runs.' },
  { mode: 'five', label: 'Every five minutes', help: 'In between the chip counts the cycles of the machine: 5,000,000 make a second.' },
  { mode: 'never', label: 'Never', help: 'The chip only counts. At another speed, or while the machine stands still, it goes wrong.' },
];

/** What the processor is made of and what computes it. */
export function Hardware() {
  const status = useMachine((state) => state.status);
  const connected = useMachine((state) => state.connected);
  const features = status?.features;
  const change = (part: Partial<Features>): void => {
    if (features) {
      connection.send({ t: 'features', features: { ...features, ...part } });
    }
  };
  return (
    <Popover trigger="Hardware" icon={<CpuIcon size={17} />} panelClass="hardware" disabled={!connected || !features} tip="What the processor has, and what computes it">
      {() =>
        status &&
        features && (
          <>
            <fieldset>
              <legend>How it is computed</legend>
              {ENGINES.map((engine) => (
                <label key={engine.mode} className="engine">
                  <input type="radio" name="engine" checked={status.engine === engine.mode} onChange={() => connection.send({ t: 'engine', mode: engine.mode })} />
                  <span>
                    <strong>{engine.label}</strong>
                    <span className="help">{engine.help}</span>
                  </span>
                </label>
              ))}
              <MadeOf hash={status.designHash} clockHz={status.clockHz} everyGate={features.everyGate ?? false} />
            </fieldset>
            <fieldset>
              <legend>What the processor has</legend>
              {SWITCHES.map((item) => (
                <Toggle key={item.key} label={item.label} help={item.help} checked={features[item.key] ?? item.key === 'mathChip'} onChange={(on) => change({ [item.key]: on })} />
              ))}
              <div className="wait-states">
                <strong>
                  Wait states: {features.waitStates}
                </strong>
                <Slider
                  label="Wait states"
                  min={0}
                  max={8}
                  value={features.waitStates}
                  marks={[0, 1, 2, 3, 4, 5, 6, 7, 8].map((at) => ({ at }))}
                  onChange={(waitStates) => change({ waitStates })}
                />
                <p className="help">Extra clock cycles the processor waits for memory in every bus transaction.</p>
              </div>
            </fieldset>
            <fieldset className="wide">
              <legend>What the video chip and the memory chips are made of</legend>
              <div className="syncs">
                {VIDEOS.map((video) => (
                  <label key={video.label} className="engine">
                    <input type="radio" name="video" checked={(features.everyGate ?? false) === video.everyGate} onChange={() => change({ everyGate: video.everyGate })} />
                    <span>
                      <strong>{video.label}</strong>
                      <span className="help">{video.help}</span>
                    </span>
                  </label>
                ))}
              </div>
            </fieldset>
            <TimeOfDay clock={status.clock} />
          </>
        )
      }
    </Popover>
  );
}

/** The clock chip U23 and the real time. */
function TimeOfDay({ clock }: { clock: Status['clock'] }) {
  const ahead = aheadText(clock.ahead);
  return (
    <fieldset className="wide">
      <legend>When the clock takes over the real time</legend>
      <div className="syncs">
        {SYNCS.map((sync) => (
          <label key={sync.mode} className="engine">
            <input type="radio" name="sync" checked={clock.sync === sync.mode} onChange={() => connection.send({ t: 'clockSync', mode: sync.mode })} />
            <span>
              <strong>{sync.label}</strong>
              <span className="help">{sync.help}</span>
            </span>
          </label>
        ))}
      </div>
      <div className="sync-now">
        <Button disabled={clock.sync === 'second'} onClick={() => connection.send({ t: 'syncNow' })}>
          Sync now
        </Button>
        {ahead && <p className="help">A program has set the clock. It is {ahead}, and that stays so. DATE /HOST at the prompt takes the difference away.</p>}
      </div>
    </fieldset>
  );
}

/** Changes with the adder and a little with the caches, so that everyone can see what speed costs. */
function MadeOf({ hash, clockHz, everyGate }: { hash: string; clockHz: number; everyGate: boolean }) {
  const [design, setDesign] = useState<DesignDto | null>(null);
  useEffect(() => {
    let gone = false;
    cells.design().then(
      (next) => !gone && setDesign(next),
      () => undefined,
    );
    return () => {
      gone = true;
    };
  }, [hash]);
  if (!design) {
    return null;
  }
  const note = clockNote(clockHz, design.maxHz);
  return (
    <div className="made-of">
      <strong>The whole board, without {everyGate ? 'the cells of its memories' : 'memory and video chips'}</strong>
      <dl>
        {designFacts(design).map(([name, value]) => (
          <div key={name}>
            <dt>{name}</dt>
            <dd>{value}</dd>
          </div>
        ))}
      </dl>
      {note && <p className="help">{note}</p>}
    </div>
  );
}
