import { useEffect, useState } from 'react';
import { ArrowCounterClockwiseIcon } from '@phosphor-icons/react/dist/csr/ArrowCounterClockwise';
import { BookmarkSimpleIcon } from '@phosphor-icons/react/dist/csr/BookmarkSimple';
import { CpuIcon } from '@phosphor-icons/react/dist/csr/Cpu';
import { PauseIcon } from '@phosphor-icons/react/dist/csr/Pause';
import { PlayIcon } from '@phosphor-icons/react/dist/csr/Play';
import { PowerIcon } from '@phosphor-icons/react/dist/csr/Power';
import { SkipForwardIcon } from '@phosphor-icons/react/dist/csr/SkipForward';
import { Button, ClockSlider, formatHz, IconButton, Menu } from '../design';
import { openBare } from '../debugger/bare/bare';
import { connection } from '../net/client';
import type { StepUnit } from '../net/protocol';
import { useMachine } from '../net/stores';
import { openSavedMoments } from '../snapshots/open';
import { runOrPause, step, STEP_UNITS, stepBack } from './commands';

export function RunControls() {
  const connected = useMachine((state) => state.connected);
  const powered = useMachine((state) => state.status?.powered ?? false);
  const running = useMachine((state) => state.status?.running ?? false);
  const recording = useMachine((state) => state.status?.recording ?? false);
  const [unit, setUnit] = useState<StepUnit>('instruction');
  const usable = connected && powered;

  useEffect(() => {
    const press = (event: KeyboardEvent): void => {
      if (event.defaultPrevented || event.ctrlKey || event.altKey || event.metaKey) {
        return;
      }
      if (event.key === 'F8') {
        event.preventDefault();
        runOrPause();
      } else if (event.key === 'F9') {
        event.preventDefault();
        if (event.shiftKey) {
          stepBack();
        } else {
          step(unit);
        }
      }
    };
    addEventListener('keydown', press);
    return () => removeEventListener('keydown', press);
  }, [unit]);

  const current = STEP_UNITS.find((candidate) => candidate.unit === unit) ?? STEP_UNITS[2];
  return (
    <div className="run-controls" role="group" aria-label="Run">
      <Button
        className="run-button"
        variant="main"
        icon={running ? <PauseIcon size={15} weight="fill" /> : <PlayIcon size={15} weight="fill" />}
        disabled={!usable}
        tip="F8"
        onClick={runOrPause}
      >
        {running ? 'Pause' : 'Run'}
      </Button>
      <span className="step-control">
        <Button icon={<SkipForwardIcon size={15} />} disabled={!usable} tip={`${current.label}: ${current.help}\nF9`} onClick={() => step(unit)}>
          Step
        </Button>
        <Menu
          label="What one step is"
          className="step-menu"
          disabled={!usable}
          trigger=""
          items={[
            ...STEP_UNITS.map((item) => ({
              id: item.unit,
              label: item.label,
              help: item.help,
              keys: item.unit === unit ? 'F9' : undefined,
              checked: item.unit === unit,
              onSelect: () => {
                setUnit(item.unit);
                step(item.unit);
              },
            })),
            'line',
            {
              id: 'back',
              label: 'Back one instruction',
              help: recording ? 'Undoes the latest instruction' : 'Starts a recording first, which makes the machine slower',
              keys: 'Shift+F9',
              onSelect: stepBack,
            },
            ...(recording
              ? [{ id: 'stop', label: 'Stop recording', help: 'Full speed again, no way back', onSelect: () => connection.send({ t: 'record', on: false }) } as const]
              : []),
          ]}
        />
      </span>
      <IconButton
        label="Saved moments"
        tip="Saved moments: keep the computer as it is now, or go back to an earlier time"
        icon={<BookmarkSimpleIcon size={17} />}
        disabled={!connected}
        aria-haspopup="dialog"
        onClick={openSavedMoments}
      />
      <IconButton
        label="Reset"
        tip="Reset: start again from the first instruction in ROM"
        icon={<ArrowCounterClockwiseIcon size={17} />}
        disabled={!usable}
        onClick={() => connection.send({ t: 'reset' })}
      />
      <IconButton
        label="Bare machine"
        tip="Bare machine: run your own machine code without TernDOS"
        icon={<CpuIcon size={17} />}
        disabled={!connected}
        aria-haspopup="dialog"
        onClick={openBare}
      />
      <IconButton
        label={powered ? 'Switch off' : 'Switch on'}
        icon={<PowerIcon size={17} weight="bold" />}
        variant={connected && !powered ? 'main' : 'quiet'}
        disabled={!connected}
        onClick={() => connection.send({ t: 'power', on: !powered })}
      />
    </div>
  );
}

export function Clock() {
  const connected = useMachine((state) => state.connected);
  const viewer = useMachine((state) => state.viewer);
  const asked = useMachine((state) => state.status?.clockHz ?? 0);
  const actual = useMachine((state) => state.status?.actualHz ?? 0);
  const moving = useMachine((state) => (state.status?.running && state.status.powered) ?? false);
  // The thumb follows the hand, not the echo of the server.
  const [draft, setDraft] = useState<number | null>(null);
  useEffect(() => {
    if (draft === null) {
      return undefined;
    }
    const timer = setTimeout(() => setDraft(null), 600);
    return () => clearTimeout(timer);
  }, [draft, asked]);
  const hz = draft ?? asked;
  return (
    <div className="clock" inert={!connected || viewer}>
      <ClockSlider
        hz={hz}
        onChange={(next) => {
          setDraft(next);
          connection.send({ t: 'clock', hz: next });
        }}
      />
      <div className="clock-read">
        <strong>{hz === 0 ? 'As fast as possible' : formatHz(hz)}</strong>
        <span>{!connected ? 'no connection' : moving ? `runs at ${formatHz(actual)}` : 'stands still'}</span>
      </div>
    </div>
  );
}
