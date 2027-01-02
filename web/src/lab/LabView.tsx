import { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { ArrowClockwiseIcon } from '@phosphor-icons/react/dist/csr/ArrowClockwise';
import { ArrowUUpLeftIcon } from '@phosphor-icons/react/dist/csr/ArrowUUpLeft';
import { ArrowUUpRightIcon } from '@phosphor-icons/react/dist/csr/ArrowUUpRight';
import { PauseIcon } from '@phosphor-icons/react/dist/csr/Pause';
import { PlayIcon } from '@phosphor-icons/react/dist/csr/Play';
import { useSettings } from '../app/settings';
import { PaneActions } from '../app/Workspace';
import { Button, Empty, IconButton, Menu, ScrollBars, Tabs, toast, ZoomKeys } from '../design';
import { Stage } from './draw/stage';
import { contactWords, isContact } from './model/contacts';
import { tidyUp } from './model/tidy';
import { Callouts } from './ui/Callouts';
import { DetailsPanel } from './ui/Details';
import { ExercisePanel } from './ui/Exercises';
import { download } from './ui/files';
import { OpenDialog } from './ui/OpenDialog';
import { Palette } from './ui/Palette';
import { TablePanel } from './ui/Table';
import type { Bench } from './work/bench';
import { EXAMPLES } from './work/examples';
import { EXERCISES, exerciseOf } from './work/exercises';
import { usePlug } from './work/usePlug';
import { exportText, openEmpty, openExample, openExercise, saveCopy, start, tryAgain, useOpened, useSession, type PanelId } from './work/session';
import './lab.css';

export default function LabView() {
  const bench = useSession((state) => state.bench);
  const problem = useSession((state) => state.problem);
  useEffect(() => void start(), []);
  if (problem) {
    return (
      <Empty title="The lab needs the server" action={<Button onClick={() => void start()}>Try again</Button>}>
        It asks the server how every gate behaves, and got no answer: {problem}
      </Empty>
    );
  }
  return <div className="lab-view">{bench ? <Lab bench={bench} /> : <p className="loading">Fetching the gates</p>}</div>;
}

function Lab({ bench }: { bench: Bench }) {
  useSyncExternalStore(bench.subscribe, bench.getVersion);
  usePlug(bench);
  const panel = useSession((state) => state.panel);
  const stage = useRef<Stage | null>(null);
  const exercise = exerciseOf(bench.file.exercise);
  const allowed = exercise?.rules.allowed ? [...exercise.rules.allowed, 'switch', 'lamp', 'level', 'text', 'probe'] : null;
  return (
    <div className="lab">
      <PaneActions>
        <Controls bench={bench} stage={() => stage.current} />
      </PaneActions>
      <Palette library={bench.library} stage={() => stage.current} allowed={allowed} />
      <Board bench={bench} stage={stage} />
      <aside className="lab-side on-film" aria-label="Details">
        <Tabs<PanelId>
          label="Details"
          value={panel}
          onChange={(id) => useSession.setState({ panel: id })}
          tabs={[
            { id: 'details', label: 'Details', content: <DetailsPanel bench={bench} /> },
            { id: 'table', label: 'Truth table', content: <TablePanel bench={bench} /> },
            { id: 'exercises', label: 'Exercises', content: <ExercisePanel bench={bench} /> },
          ]}
        />
      </aside>
    </div>
  );
}

function Controls({ bench, stage }: { bench: Bench; stage: () => Stage | null }) {
  const [opening, setOpening] = useState(false);
  const clocked = bench.sim.hasClock;
  const { past, future } = bench.history;
  const act = (run: () => void) => () => {
    stage()?.cancel();
    run();
  };
  const tidy = async (): Promise<void> => {
    const before = bench.circuit;
    try {
      const [{ default: Elk }, { default: url }] = await Promise.all([import('elkjs/lib/elk-api'), import('elkjs/lib/elk-worker.min.js?url')]);
      const engine = new Elk({ workerFactory: () => new Worker(url) });
      const next = await tidyUp(before, bench.library, engine).finally(() => engine.terminateWorker());
      if (bench.circuit === before) {
        bench.edit(next);
        stage()?.fit();
      }
    } catch (error) {
      toast({ text: `The parts could not be arranged: ${error instanceof Error ? error.message : String(error)}`, level: 'error' });
    }
  };
  return (
    <>
      <FileName bench={bench} />
      <Menu
        size="s"
        variant="quiet"
        trigger="Circuit"
        items={[
          { id: 'new', label: 'New', onSelect: act(() => void openEmpty()) },
          { id: 'open', label: 'Open', help: 'Your circuits, examples, and files', onSelect: act(() => setOpening(true)) },
          { id: 'copy', label: 'Go on with a copy', disabled: bench.circuit.parts.length === 0, onSelect: act(() => void saveCopy()) },
          {
            id: 'export',
            label: 'Export as a file',
            disabled: bench.circuit.parts.length === 0,
            onSelect: () => {
              const file = exportText();
              if (file) {
                download(file.name, file.text, 'application/json');
              }
            },
          },
          'line',
          { id: 'tidy', label: 'Tidy up', help: 'Arranges the parts from left to right', disabled: bench.circuit.parts.length === 0, onSelect: act(() => void tidy()) },
          { id: 'all', label: 'Select all', keys: 'Ctrl+A', onSelect: act(() => bench.selectAll()) },
        ]}
      />
      <OpenDialog open={opening} onClose={() => setOpening(false)} />
      <span className="lab-gap" />
      <IconButton size="s" label="Undo" tip="Undo (Ctrl+Z)" disabled={past.length === 0} icon={<ArrowUUpLeftIcon size={16} />} onClick={act(() => bench.undo())} />
      <IconButton size="s" label="Redo" tip="Redo (Ctrl+Y)" disabled={future.length === 0} icon={<ArrowUUpRightIcon size={16} />} onClick={act(() => bench.redo())} />
      <span className="lab-gap" />
      <Button
        size="s"
        disabled={!clocked}
        icon={bench.running && clocked ? <PauseIcon size={14} weight="fill" /> : <PlayIcon size={14} weight="fill" />}
        tip={clocked ? (bench.running ? 'Stop the clock' : 'Let the clock run') : 'There is no clock on the board. Everything else works at once.'}
        onClick={() => bench.setRunning(!bench.running)}
      >
        {bench.running && clocked ? 'Pause' : 'Run'}
      </Button>
      <Button size="s" disabled={!clocked} tip="A quarter of a clock cycle" onClick={() => bench.step()}>
        Step
      </Button>
      <Button size="s" disabled={!clocked} tip="Four steps: from - over 0 and + back to -" onClick={() => bench.cycle()}>
        Cycle
      </Button>
      <IconButton size="s" label="Start again" tip="Switch off and on: flip-flops and clocks begin again" icon={<ArrowClockwiseIcon size={16} />} onClick={() => bench.restart()} />
    </>
  );
}

function FileName({ bench }: { bench: Bench }) {
  const keeping = useSession((state) => state.keeping);
  const [text, setText] = useState<string | null>(null);
  const keep = (): void => {
    if (text !== null && text.trim() !== '' && text.trim() !== bench.file.name) {
      bench.rename(text.trim());
      tryAgain();
    }
    setText(null);
  };
  return (
    <div className="lab-file">
      <input
        className="field field-s"
        aria-label="Name of the circuit"
        value={text ?? bench.file.name}
        maxLength={80}
        onChange={(event) => setText(event.target.value)}
        onBlur={keep}
        onKeyDown={(event) => {
          if (event.key === 'Enter') {
            event.currentTarget.blur();
          } else if (event.key === 'Escape') {
            setText(null);
          }
        }}
      />
      {keeping === 'failed' ? (
        <Button size="s" variant="danger" onClick={tryAgain}>
          Not saved, try again
        </Button>
      ) : (
        <span className="lab-kept">{keeping === 'kept' ? 'Saved' : keeping === 'waiting' ? 'Saving' : ''}</span>
      )}
    </div>
  );
}

function Board({ bench, stage }: { bench: Bench; stage: { current: Stage | null } }) {
  const canvas = useRef<HTMLCanvasElement>(null);
  const [ready, setReady] = useState<Stage | null>(null);
  const [words, setWords] = useState('');
  const opened = useOpened((state) => state.count);

  useEffect(() => {
    const element = canvas.current!;
    const made = new Stage(element, bench);
    stage.current = made;
    made.onHand = () => setWords(made.words());
    made.onRename = () => {
      useSession.setState({ panel: 'details' });
      requestAnimationFrame(() => document.querySelector<HTMLInputElement>('[data-name-field]')?.select());
    };
    const observer = new ResizeObserver(() => made.resize(element.clientWidth, element.clientHeight));
    observer.observe(element);
    setReady(made);
    return () => {
      observer.disconnect();
      made.close();
      stage.current = null;
    };
  }, [bench, stage]);

  const wheel = useSettings((settings) => settings.wheel);
  useEffect(() => {
    if (ready) {
      ready.wheelDoes = wheel;
    }
  }, [ready, wheel]);

  useEffect(() => {
    if (opened > 0) {
      stage.current?.cancel();
      stage.current?.fit(false);
    }
  }, [opened, stage]);

  return (
    <div className="lab-board on-board">
      <canvas ref={canvas} tabIndex={0} aria-label={spoken(bench)} />
      {ready && <Callouts bench={bench} stage={ready} />}
      {bench.circuit.parts.length === 0 && words === '' && <Welcome />}
      <p className="lab-words" aria-hidden>
        {words}
      </p>
      {ready && <ScrollBars pane={ready.pane} label="Circuit board" />}
      <ZoomKeys onZoom={(factor) => stage.current?.zoom(factor)} onWhole={() => stage.current?.fit()} whole="Show everything" wholeTip="Show everything (F)" />
      <p className="only-spoken" role="status">
        {bench.chosen ? `${bench.library.title(bench.chosen.type)} ${isContact(bench.chosen.type) ? `${contactWords(bench.chosen.value ?? 0, bench.chosen.type)} ` : ''}${bench.chosen.name} selected` : ''}
      </p>
    </div>
  );
}

const spoken = (bench: Bench): string => `Circuit board with ${bench.circuit.parts.filter((part) => part.type !== 'joint').length} parts. Comma and full stop go from part to part, W draws a wire.`;

function Welcome() {
  return (
    <div className="lab-welcome">
      <h2>Pull a part from the left onto the board</h2>
      <p>Then pull from pin to pin to wire them up. The circuit works while you build it.</p>
      <div>
        <Button variant="main" onClick={() => void openExercise(EXERCISES[0]!)}>
          Build a half adder
        </Button>
        <Button onClick={() => void openExample(EXAMPLES[0]!)}>See a finished one</Button>
      </div>
    </div>
  );
}
