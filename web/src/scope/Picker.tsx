import { useEffect, useState } from 'react';
import { ArrowLeftIcon } from '@phosphor-icons/react/dist/csr/ArrowLeft';
import { PlusIcon } from '@phosphor-icons/react/dist/csr/Plus';
import { Button, Popover } from '../design';
import { api, cells } from '../net/api';
import type { CellDto, FindResult } from '../net/protocol';
import { addSignal, MAX_SIGNALS, removeSignal, useScope } from './store';

interface Part {
  path: string;
  cell: string;
  title: string;
}

const PROCESSOR: Part = { path: 'u1', cell: 'T18', title: 'T18 processor' };

/** Finds a part by name, then offers its signals. It stays open, because signals are rarely wanted one at a time. */
export function Picker() {
  return (
    <Popover size="s" icon={<PlusIcon size={14} />} trigger="Add signal" tip="Find a part and choose its wires" panelClass="scope-picker">
      {() => <PickerSheet />}
    </Popover>
  );
}

function PickerSheet() {
  const [text, setText] = useState('');
  const [found, setFound] = useState<{ text: string; items: FindResult[]; problem?: string } | null>(null);
  const [part, setPart] = useState<Part | null>(null);
  const wanted = text.trim();
  useEffect(() => {
    if (wanted === '') {
      return undefined;
    }
    let gone = false;
    const timer = setTimeout(() => {
      api.get<FindResult[]>(`/find?q=${encodeURIComponent(wanted)}`).then(
        (items) => !gone && setFound({ text: wanted, items: items.filter((item) => item.kind !== 'passive') }),
        (error: Error) => !gone && setFound({ text: wanted, items: [], problem: error.message }),
      );
    }, 120);
    return () => {
      gone = true;
      clearTimeout(timer);
    };
  }, [wanted]);

  if (part) {
    return <Ports part={part} onBack={() => setPart(null)} />;
  }
  const items: Part[] = wanted === '' ? [PROCESSOR] : (found?.items ?? []);
  return (
    <>
      <input
        className="field"
        type="search"
        autoFocus
        aria-label="Find a part"
        placeholder="adder, u5, program counter"
        value={text}
        onChange={(event) => setText(event.target.value)}
      />
      <ul className="scope-found" aria-label="Parts">
        {items.map((item) => (
          <li key={item.path}>
            <button type="button" onClick={() => setPart(item)}>
              <span>{item.title}</span>
              <code>{item.path.replaceAll('/', ' / ')}</code>
            </button>
          </li>
        ))}
      </ul>
      {wanted !== '' && found?.text === wanted && items.length === 0 && <p className="dim">{found.problem ?? `Nothing here is called "${wanted}".`}</p>}
    </>
  );
}

function Ports({ part, onBack }: { part: Part; onBack: () => void }) {
  const [cell, setCell] = useState<CellDto | string | null>(null);
  const signals = useScope((state) => state.signals);
  useEffect(() => {
    let gone = false;
    cells.cell(part.cell).then(
      (found) => !gone && setCell(found),
      (error: Error) => !gone && setCell(error.message),
    );
    return () => {
      gone = true;
    };
  }, [part.cell]);

  const full = signals.length >= MAX_SIGNALS;
  const line = (name: string, width: number): React.ReactNode => {
    const at = signals.findIndex((signal) => signal.path === part.path && signal.port === name);
    return (
      <li key={name}>
        <button type="button" role="checkbox" aria-checked={at >= 0} disabled={full && at < 0} onClick={() => (at >= 0 ? removeSignal(at) : addSignal(part.path, name))}>
          <span>{name}</span>
          <small>{width === 1 ? '1 trit' : `${width} trits`}</small>
        </button>
      </li>
    );
  };
  const ready = cell !== null && typeof cell !== 'string';
  const ports = ready ? cell.ports : [];
  const inner = ready ? (cell.nets ?? []).filter((net) => !ports.some((port) => port.name === net.name) && /^[A-Za-z]/.test(net.name)) : [];
  return (
    <>
      <div className="scope-part">
        <Button size="s" variant="quiet" icon={<ArrowLeftIcon size={14} />} aria-label="Back to the search" onClick={onBack} autoFocus />
        <strong>{part.title}</strong>
        <code>{part.path.replaceAll('/', ' / ') || 'board'}</code>
      </div>
      {typeof cell === 'string' && <p className="dim">{cell}</p>}
      <ul className="scope-ports" aria-label="Connections">
        {ports.map((port) => line(port.name, port.width))}
      </ul>
      {inner.length > 0 && (
        <details>
          <summary>{inner.length} wires inside</summary>
          <ul className="scope-ports" aria-label="Wires inside">
            {inner.map((net) => line(net.name, net.width))}
          </ul>
        </details>
      )}
      {full && <p className="dim">{MAX_SIGNALS} signals are the most that fit. Remove one to add another.</p>}
    </>
  );
}
