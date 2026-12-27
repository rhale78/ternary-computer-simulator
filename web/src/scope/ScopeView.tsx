import { useEffect, useState } from 'react';
import { ArrowsOutLineHorizontalIcon } from '@phosphor-icons/react/dist/csr/ArrowsOutLineHorizontal';
import { CameraIcon } from '@phosphor-icons/react/dist/csr/Camera';
import { MagnifyingGlassMinusIcon } from '@phosphor-icons/react/dist/csr/MagnifyingGlassMinus';
import { MagnifyingGlassPlusIcon } from '@phosphor-icons/react/dist/csr/MagnifyingGlassPlus';
import { RepeatIcon } from '@phosphor-icons/react/dist/csr/Repeat';
import { PaneActions } from '../app/Workspace';
import { Button, Empty, formatHz, IconButton, Menu, NumberField, Select } from '../design';
import type { CaptureSignal, CaptureTrigger } from '../net/protocol';
import { useMachine } from '../net/stores';
import { distance, QUARTERS } from './model';
import { Picker } from './Picker';
import { BEFORE, capture, choose, clearMarkers, fitted, LENGTHS, mark, open, presets, setCursor, setRepeat, setTrigger, showAll, usePreset, useScope, zoom } from './store';
import { nameOf, Waves } from './Waves';
import './scope.css';

const TRIGGERS: { value: CaptureTrigger['kind']; label: string }[] = [
  { value: 'now', label: 'right now' },
  { value: 'change', label: 'a signal changes' },
  { value: 'value', label: 'a signal gets a value' },
  { value: 'address', label: 'the program reaches' },
  { value: 'interrupt', label: 'an interrupt is taken' },
  { value: 'wrongGuess', label: 'a branch was guessed wrong' },
  { value: 'cacheMiss', label: 'a cache misses' },
];

/** The logic analyser: chosen wires over some clock cycles of the program that is running. */
export default function ScopeView() {
  useEffect(open, []);
  const chosen = useScope((state) => presets.find((candidate) => candidate.id === state.preset));
  const fastAdder = useMachine((state) => state.status?.features.fastAdder ?? false);
  const preset = chosen && fitted(chosen, fastAdder);
  const empty = useScope((state) => state.signals.length === 0);
  const shown = useScope((state) => state.capture !== null);
  const problem = useScope((state) => state.problem);
  const repeat = useScope((state) => state.repeat);
  return (
    <div className="on-film scope">
      <PaneActions>
        <Button size="s" variant="main" icon={<CameraIcon size={14} />} onClick={() => void capture()} disabled={empty} tip="Take a new picture of the running program">
          Capture
        </Button>
        <Button size="s" icon={<RepeatIcon size={14} />} pressed={repeat} onClick={() => setRepeat(!repeat)} disabled={empty} tip="Take a new picture about twice per second">
          Repeat
        </Button>
      </PaneActions>
      <div className="scope-tools">
        <Menu
          size="s"
          trigger="Examples"
          tip="Ready-made sets of signals"
          items={presets.map((item) => ({ id: item.id, label: item.title, checked: item.id === preset?.id, onSelect: () => usePreset(item.id) }))}
        />
        <Picker />
        <TriggerChoice />
        <LengthChoice />
        <span className="scope-zoom">
          <IconButton size="s" label="Zoom out" tip="Zoom out (−)" icon={<MagnifyingGlassMinusIcon size={16} />} onClick={() => zoom(1 / 1.7)} disabled={!shown} />
          <IconButton size="s" label="Zoom in" tip="Zoom in (+)" icon={<MagnifyingGlassPlusIcon size={16} />} onClick={() => zoom(1.7)} disabled={!shown} />
          <IconButton size="s" label="Show everything" tip="Show everything (0)" icon={<ArrowsOutLineHorizontalIcon size={16} />} onClick={showAll} disabled={!shown} />
        </span>
      </div>
      {preset && (
        <p className="scope-hint">
          <strong>{preset.title}.</strong> {preset.hint}
        </p>
      )}
      <p className="scope-problem" role="status">
        {problem}
      </p>
      {empty ? (
        <Empty title="No signals chosen" action={<Button onClick={() => usePreset(presets[0].id)}>Show the clock and a flip-flop</Button>}>
          Search for a part and add its signals, or start with an example.
        </Empty>
      ) : (
        <Waves />
      )}
      {!empty && shown && <Readout />}
    </div>
  );
}

const keyOf = (signal: { path: string; port: string }): string => `${signal.path}:${signal.port}`;

/** What has to happen, in plain words. */
function TriggerChoice() {
  const trigger = useScope((state) => state.trigger);
  const signals = useScope((state) => state.signals);
  const change = (kind: CaptureTrigger['kind']): void => {
    const signal = 'path' in trigger ? trigger : (signals[0] ?? { path: '', port: '' });
    const of = { path: signal.path, port: signal.port };
    setTrigger(kind === 'value' ? { kind, ...of, value: 1 } : kind === 'change' ? { kind, ...of } : kind === 'address' ? { kind, address: '' } : { kind });
  };
  return (
    <span className="scope-trigger">
      <Select size="s" label="Start when" showLabel value={trigger.kind} onChange={change} options={TRIGGERS} />
      {(trigger.kind === 'value' || trigger.kind === 'change') && <SignalChoice trigger={trigger} signals={signals} />}
      {trigger.kind === 'value' && (
        <NumberField size="s" className="scope-value" label="Value" width={27} value={trigger.value} onChange={(value) => setTrigger({ ...trigger, value })} />
      )}
      {trigger.kind === 'address' && <AddressField address={trigger.address} />}
    </span>
  );
}

function SignalChoice({ trigger, signals }: { trigger: Extract<CaptureTrigger, { path: string }>; signals: CaptureSignal[] }) {
  // The trigger may look at a wire that is not in the picture.
  const all = signals.some((signal) => keyOf(signal) === keyOf(trigger)) ? signals : [...signals, trigger];
  return (
    <Select
      size="s"
      className="scope-signal"
      label="Signal"
      value={keyOf(trigger)}
      onChange={(key) => {
        const signal = all.find((candidate) => keyOf(candidate) === key);
        if (signal) {
          setTrigger({ ...trigger, path: signal.path, port: signal.port });
        }
      }}
      options={all.map((signal) => ({ value: keyOf(signal), label: nameOf(signal) }))}
    />
  );
}

/** Takes a number or a name from the program. The server knows the names. */
function AddressField({ address }: { address: string }) {
  const [draft, setDraft] = useState(address);
  const commit = (): void => {
    if (draft.trim() !== address) {
      setTrigger({ kind: 'address', address: draft.trim() });
    }
  };
  return (
    <input
      className="field field-s scope-address"
      aria-label="Address"
      placeholder="main, or 1200"
      spellCheck={false}
      value={draft}
      onChange={(event) => setDraft(event.target.value)}
      onBlur={commit}
      onKeyDown={(event) => event.key === 'Enter' && commit()}
    />
  );
}

function LengthChoice() {
  const cycles = useScope((state) => state.cycles);
  const before = useScope((state) => state.before);
  return (
    <>
      <Select size="s" label="Length" showLabel value={cycles} onChange={(value) => choose({ cycles: value })} options={LENGTHS.map((value) => ({ value, label: `${value} cycles` }))} />
      <Select
        size="s"
        label="Before it"
        showLabel
        value={before}
        onChange={(value) => choose({ before: value })}
        options={BEFORE.map((value) => ({ value, label: String(value), disabled: value >= cycles }))}
      />
    </>
  );
}

const STAGES = ['Fetch', 'Decode', 'Execute', 'Memory', 'Writeback'];
const CLOCK_WORDS = ['the clock is at +', 'the clock falls through 0', 'the clock is at −', 'the clock rises through 0'];

/** Everything about the moment under the cursor that is not a wire. */
function Readout() {
  const shown = useScope((state) => state.capture);
  const cursor = useScope((state) => state.cursor);
  const [a, b] = useScope((state) => state.markers);
  const status = useMachine((state) => state.status);
  if (!shown) {
    return null;
  }
  const cycle = Math.min(Math.floor(cursor / QUARTERS), shown.cycles - 1);
  // Without a limit the clock is as fast as the program really ran.
  const hz = status?.clockHz || status?.actualHz || shown.clockHz;
  const span = a !== null && b !== null ? distance(a, b, hz) : null;
  const events = shown.events.filter((event) => event.cycle === cycle);
  return (
    <footer className="scope-readout">
      <div className="scope-moment">
        <span>
          <strong>Cycle {(shown.firstCycle + cycle).toLocaleString('en')}</strong>, {CLOCK_WORDS[cursor % QUARTERS]}
        </span>
        <button type="button" className="scope-event" onClick={() => setCursor(shown.event * QUARTERS)} data-tip="Move the cursor to the event">
          {shown.eventText}
        </button>
        {events.map((event) => event.text !== shown.eventText && <span key={event.kind + event.text}>{event.text}</span>)}
        <span className="scope-marks">
          <Button size="s" onClick={() => mark(0)} pressed={a === cursor} tip="Put marker A at the cursor (A)">
            A
          </Button>
          <Button size="s" onClick={() => mark(1)} pressed={b === cursor} tip="Put marker B at the cursor (B)">
            B
          </Button>
          <output>{span ? `${span.cycles}${span.time ? `, ${span.time} at ${formatHz(hz)}` : ''}` : 'Set A and B to measure'}</output>
          {(a !== null || b !== null) && (
            <Button size="s" variant="quiet" onClick={clearMarkers}>
              Clear
            </Button>
          )}
        </span>
      </div>
      <dl className="scope-stages">
        {STAGES.map((name, i) => {
          const index = shown.stages[i][cycle];
          return (
            <div key={name}>
              <dt>{name}</dt>
              <dd className={index < 0 ? 'dim' : undefined}>{index < 0 ? 'empty' : shown.instructions[index].text}</dd>
            </div>
          );
        })}
      </dl>
      <p className="scope-note">{shown.note}</p>
    </footer>
  );
}
