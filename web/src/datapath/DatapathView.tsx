import { useLayoutEffect, useMemo, useState } from 'react';
import { step } from '../app/commands';
import { useSettings } from '../app/settings';
import { useCalm, isFast } from '../debugger/calm';
import { coloursFor } from '../debugger/model/colours';
import { followInstructions, withPresent } from '../debugger/model/pipeline';
import { Button, classes, Empty } from '../design';
import { connection } from '../net/client';
import { ClockStrip } from './ClockStrip';
import { ControlTable } from './ControlTable';
import { Drawing } from './Drawing';
import { followPresent, useDatapath, useLiveDatapath } from './live';
import { addressIn, occupied, STAGE_TITLES, textIn, writer, type Moment, type Stage, type Write } from './model/moment';
import { sentence } from './model/sentences';
import { Said } from './Said';
import { TrackLine, TrackList } from './TrackPanel';
import '../debugger/debugger.css';
import './datapath.css';

type Sheet = 'now' | 'way' | 'control';
const EVERY = [0, 1, 2, 3, 4] as const;
/** Below this width small print would be too small to read, so it is left out and the rest is written larger. */
const SMALL = 900;

function useWidth(): [(element: HTMLElement | null) => void, number] {
  const [element, setElement] = useState<HTMLElement | null>(null);
  const [width, setWidth] = useState(1100);
  useLayoutEffect(() => {
    if (!element) {
      return undefined;
    }
    const observer = new ResizeObserver(() => setWidth(element.clientWidth));
    observer.observe(element);
    return () => observer.disconnect();
  }, [element]);
  return [setElement, width];
}

/** The same colours as in the pipeline table: one per instruction. */
function coloursOf(now: Moment): (number | null)[] {
  const block = withPresent({ live: true, cacheUses: [], ...now.pipeline }, now.cycle);
  const colours = coloursFor(followInstructions(block.history), block.history.at(-1)?.slots);
  return EVERY.map((stage) => (occupied(now, stage) ? (colours.get(addressIn(now, stage)!) ?? 0) : null));
}

/** The processor at block level: five stages, every value and every selector as the nets have them in this cycle. */
export default function DatapathView() {
  useLiveDatapath();
  const { now, before, places, cpu, problem, track } = useDatapath();
  const engine = useCalm((state) => state.status?.engine);
  const powered = useCalm((state) => state.status?.powered ?? true);
  const fast = useCalm((state) => isFast(state.status));
  const format = useSettings((settings) => settings.numberFormat);
  const write = useMemo(() => writer(format), [format]);
  const colours = useMemo(() => (now ? coloursOf(now) : []), [now]);
  const [asked, setSheet] = useState<Sheet>('now');
  const [measure, width] = useWidth();
  const sheet = asked === 'way' && !track ? 'now' : asked;
  const small = width < SMALL;

  if (!powered) {
    return <Message title="The computer is off">Switch it on, and the processor starts with the first instruction in ROM.</Message>;
  }
  if (engine === 'fast') {
    return (
      <Message title="Only the fast engine runs" action={<Button onClick={() => connection.send({ t: 'engine', mode: 'auto' })}>Compute the circuits too</Button>}>
        It works out what each instruction does without any wires. This drawing shows the wires, so it needs the circuits.
      </Message>
    );
  }
  if (problem) {
    return <Message title="The drawing does not fit this processor">{problem}</Message>;
  }
  if (!now || !places) {
    return (
      <Message title="No circuits computed yet" action={<Button onClick={() => step('cycle')}>Step one clock cycle</Button>}>
        The drawing appears as soon as the circuits have worked for one clock cycle.
      </Message>
    );
  }
  return (
    <div ref={measure} className={classes('datapath on-film', small && 'datapath-narrow')}>
      <div className="datapath-tools">
        <span className="datapath-steps" role="group" aria-label="Step">
          <Button size="s" onClick={() => step('phase')} tip="A quarter of a clock cycle: the clock goes on by one level">Next quarter</Button>
          <Button size="s" variant="main" onClick={() => step('cycle')} tip="To the next moment when registers change">Next cycle</Button>
          <Button size="s" onClick={() => step('instruction')} tip="Until one more instruction is finished">Next instruction</Button>
        </span>
        <ClockStrip />
        <Button
          size="s"
          onClick={() => {
            followPresent();
            setSheet('way');
          }}
          tip="Puts the present instruction at the start of its fetch, alone in the pipeline. Next cycle then takes it from stage to stage, and a list notes what happens to it"
        >
          Follow this instruction
        </Button>
      </div>
      {fast && <p className="datapath-pace" role="status">The machine is running. These are snapshots, less than two per second. Pause it, or take a step, to see one cycle after the other.</p>}
      <Drawing now={now} before={fast ? null : before} places={places} cpu={cpu} colours={colours} write={write} />
      <div className={classes('datapath-foot', sheet === 'control' && 'datapath-foot-tall')}>
        <div className="datapath-tabs" role="tablist" aria-label="Below the drawing">
          {([['now', 'This cycle'], ['control', 'Control lines'], ...(track ? [['way', `The way of ${track.text || 'the instruction'}`] as const] : [])] as [Sheet, string][]).map(([id, label]) => (
            <button key={id} type="button" role="tab" aria-selected={sheet === id} onClick={() => setSheet(id)}>
              {label}
            </button>
          ))}
          {track && <TrackLine track={track} />}
        </div>
        {sheet === 'now' ? <Sentences now={now} colours={colours} write={write} /> : sheet === 'control' ? <ControlTable now={now} before={fast ? null : before} colours={colours} /> : track && <TrackList track={track} />}
      </div>
    </div>
  );
}

function Message({ title, action, children }: { title: string; action?: React.ReactNode; children: string }) {
  return (
    <div className="on-film datapath-message">
      <Empty title={title} action={action}>{children}</Empty>
    </div>
  );
}

function Sentences({ now, colours, write }: { now: Moment; colours: readonly (number | null)[]; write: Write }) {
  return (
    <div className="datapath-sentences" role="tabpanel" aria-label="What each stage does in this cycle">
      {EVERY.map((stage: Stage) => (
        <section key={stage} className={classes(colours[stage] === null ? 'sentence-empty' : `kind-${colours[stage]}`)}>
          <h3>
            {STAGE_TITLES[stage]} <span className="code">{textIn(now, stage)}</span>
          </h3>
          <p><Said text={sentence(now, stage, write)} /></p>
        </section>
      ))}
    </div>
  );
}
