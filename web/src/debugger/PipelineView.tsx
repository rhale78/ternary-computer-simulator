import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { step } from '../app/commands';
import { useNavigation } from '../app/navigation';
import { Button, classes, Empty } from '../design';
import { connection } from '../net/client';
import type { PipelineBlock } from '../net/protocol';
import { useBlocks } from '../net/stores';
import { isFast, useCalm } from './calm';
import { coloursFor } from './model/colours';
import { explain, followInstructions, letters, summary, withPresent } from './model/pipeline';
import { useInstructionTexts } from './parts/useInstructionTexts';
import './debugger.css';

const HELP = {
  fetch: 'Gets the instruction from memory',
  decode: 'Reads what it means and which registers it needs',
  execute: 'Calculates',
  memory: 'Loads or stores',
  writeback: 'Puts the result into its register',
};
const STAGES = ['fetch', 'decode', 'execute', 'memory', 'writeback'] as const;
const COLUMN = 24;
const ROW = 22;
const LABEL = 218;
const LABEL_NARROW = 164;

const useCircuits = (): void => connection.send({ t: 'engine', mode: 'auto' });

/** Several instructions in work at the same time: where each one is, and how each one got there. */
export default function PipelineView() {
  useBlocks(['status', 'pipeline'], 15);
  const block = useCalm((state) => state.pipeline, 2);
  const cycle = useCalm((state) => state.status?.cycles ?? null, 2);
  const engine = useCalm((state) => state.status?.engine);
  const fast = useCalm((state) => isFast(state.status));
  const switchedOff = useCalm((state) => state.status?.features.pipeline === false);
  // While the machine runs, short stretches in the circuits alternate with long ones on the fast engine.
  const [seen, setSeen] = useState<PipelineBlock | null>(null);
  useEffect(() => {
    if (block?.live && block.history.length > 0) {
      setSeen(block);
    }
  }, [block]);

  const now = block?.live && block.history.length > 0 ? block : seen;
  const shown = useMemo(() => now && withPresent(now, now === block ? cycle : null), [now, block, cycle]);

  if (engine === 'fast') {
    return (
      <div className="on-film view-page">
        <Empty
          title="Only the fast engine runs"
          action={<Button onClick={useCircuits}>Compute the circuits too</Button>}
        >
          It takes one instruction after the other and only counts what the pipeline would have cost. The stages are known when the circuits themselves are computed.
        </Empty>
      </div>
    );
  }
  if (!shown) {
    return (
      <div className="on-film view-page">
        <Empty title="No circuits computed yet" action={<Button onClick={() => step('cycle')}>Step one clock cycle</Button>}>
          The stages appear as soon as the circuits have worked for a few clock cycles.
        </Empty>
      </div>
    );
  }
  return (
    <div className="on-film pipeline-view">
      <div className="view-tools">
        <Button size="s" onClick={() => step('cycle')} disabled={fast} tip="Every instruction moves on by one stage, unless it has to wait">
          Step a cycle
        </Button>
        <span className="view-hint">
          {switchedOff
            ? 'The pipeline is switched off, so each instruction finishes before the next one starts.'
            : fast
              ? 'A sample, taken twice per second. Pause to follow it.'
              : 'Up to five instructions are in work at once.'}
        </span>
      </div>
      <Stages block={shown} />
      <Diagram block={shown} />
    </div>
  );
}

function Stages({ block }: { block: PipelineBlock }) {
  const { prediction } = block;
  return (
    <section className="stages" aria-label="The five stages now">
      {block.forwards.map((forward, i) => (
        <div
          key={forward.operand}
          className="forward"
          style={{ gridColumn: `3 / ${STAGES.indexOf(forward.from as (typeof STAGES)[number]) + 2}`, gridRow: 3 - block.forwards.length + i, ["--span" as string]: STAGES.indexOf(forward.from as (typeof STAGES)[number]) - 1 }}
          data-tip={`${forward.register} goes from ${forward.from} straight to input ${forward.operand} of execute`}
        >
          <span>{forward.register} passed on</span>
        </div>
      ))}
      {STAGES.map((name, i) => {
        const stage = block.stages.find((candidate) => candidate.name === name);
        const waits = stage?.note.startsWith('waits') || stage?.note === 'calculates';
        return (
          <button
            key={name}
            type="button"
            className={classes('stage', !stage?.valid && 'stage-empty', waits && 'stage-waits')}
            style={{ gridColumn: i + 1 }}
            data-tip={HELP[name]}
            onClick={() => stage?.valid && useNavigation.getState().showCode(stage.address)}
          >
            <span className="stage-name">{name[0].toUpperCase() + name.slice(1)}</span>
            <span className="stage-text code">{stage?.valid ? stage.text : 'empty'}</span>
            <span className="stage-note">{stage?.note || (stage?.valid ? String(stage.address) : '')}</span>
          </button>
        );
      })}
      <p className="stage-line">
        {prediction
          ? `Guess for the branch at ${prediction.address}: ${prediction.taken ? 'it jumps' : 'it does not jump'}${prediction.correct === null ? ', not known yet.' : prediction.correct ? '. Right.' : '. Wrong.'}`
          : (block.stall && `${block.stall}.`) || 'No branch and no waiting in this cycle.'}
      </p>
    </section>
  );
}

function Diagram({ block }: { block: PipelineBlock }) {
  const box = useRef<HTMLDivElement>(null);
  const [{ columns, label }, setSize] = useState({ columns: 24, label: LABEL });
  useLayoutEffect(() => {
    const element = box.current;
    if (!element) {
      return undefined;
    }
    const observer = new ResizeObserver(() => {
      const width = element.clientWidth;
      const next = width < 560 ? LABEL_NARROW : LABEL;
      setSize({ columns: Math.max(8, Math.floor((width - next - 8) / COLUMN)), label: next });
    });
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  const history = block.history.slice(-columns);
  const first = history[0].cycle;
  const end = history[history.length - 1].cycle;
  const passages = useMemo(() => followInstructions(block.history), [block.history]);
  const rows = passages.filter((row) => row.from + row.stages.length > first);
  const textOf = useInstructionTexts([...new Set(rows.map((row) => row.address))]);
  const colours = coloursFor(rows, history[history.length - 1].slots);
  const said = explain({ ...block, history }, textOf);
  const sum = summary(history);
  useLayoutEffect(() => {
    // The youngest instructions are at the bottom.
    box.current?.scrollTo({ top: box.current.scrollHeight });
  }, [end, columns]);

  const template = { gridTemplateColumns: `${label}px repeat(${end - first + 1}, ${COLUMN}px)` };
  return (
    <>
      <div ref={box} className="diagram" role="table" aria-label="Which stage each instruction was in, cycle by cycle" tabIndex={0}>
        <div role="row" className="diagram-row diagram-head" style={template}>
          <span role="columnheader">Clock cycle</span>
          {history.map((cycle) => (
            <span
              key={cycle.cycle}
              role="columnheader"
              className={classes(cycle.event !== null && 'cycle-event', cycle.cycle === said?.cycle && 'cycle-said', cycle.cycle === end && 'cycle-now')}
              style={{ gridColumn: cycle.cycle - first + 2 }}
              data-tip={`${cycle.cycle === end ? 'Now, as in the boxes above: cycle' : 'Cycle'} ${cycle.cycle.toLocaleString('en')}${cycle.event ? `\n${cycle.event}` : ''}`}
            >
              {cycle.cycle % 100}
            </span>
          ))}
        </div>
        {rows.map((row) => (
          <div key={row.id} role="row" className={classes('diagram-row', row.dropped && 'row-dropped')} style={template}>
            <span role="rowheader" className="diagram-label code">
              <span>{row.address}</span>
              {textOf(row.address)}
            </span>
            {row.stages.map((stage, i) =>
              row.from + i < first ? null : (
                <span
                  key={i}
                  role="cell"
                  className={classes('diagram-cell', `kind-${colours.get(row.address)}`, stage === row.stages[i - 1] && 'cell-waits')}
                  style={{ gridColumn: row.from + i - first + 2 }}
                  data-tip={`${textOf(row.address)}\n${STAGES[stage]}${stage === row.stages[i - 1] ? ', waits' : ''}`}
                >
                  {letters(row)[i]}
                </span>
              ),
            )}
            {row.dropped && (
              <span className="diagram-dropped" style={{ gridColumn: `${Math.min(row.from + row.stages.length, end) - first + 2} / span 1` }}>
                thrown away
              </span>
            )}
          </div>
        ))}
        <div className="diagram-now" style={{ left: label + (end - first) * COLUMN, height: `max(100%, ${(rows.length + 1) * ROW}px)` }} aria-hidden="true" />
      </div>
      <div className="diagram-foot">
        <p role="status">{said?.text ?? 'Nothing had to wait in these cycles. One instruction finishes in every cycle.'}</p>
        <p className="view-hint">
          In these {sum.cycles} cycles {sum.finished} {sum.finished === 1 ? 'instruction' : 'instructions'} finished, and something had to wait in {sum.waiting}. The framed column is the present cycle. F fetch, D decode, E execute, M memory, W writeback; a pale letter means waiting.
        </p>
      </div>
    </>
  );
}
