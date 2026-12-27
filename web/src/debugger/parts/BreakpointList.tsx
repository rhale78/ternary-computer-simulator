import { useState } from 'react';
import { XIcon } from '@phosphor-icons/react/dist/csr/X';
import { useNavigation } from '../../app/navigation';
import { Button, Empty, IconButton, NumberField, parseNumber, Select, toast } from '../../design';
import type { Breakpoint } from '../../net/protocol';
import { useMachine } from '../../net/stores';
import { addBreakpoint, changeBreakpoint, removeBreakpoint } from '../breakpoints';
import { times } from '../model/words';
import { nearestSymbol, symbolText } from '../model/regions';
import { findPlace, useImages } from '../programs';

type Kind = Breakpoint['kind'];
const KINDS: { value: Kind; label: string }[] = [
  { value: 'code', label: 'runs' },
  { value: 'change', label: 'changes' },
  { value: 'write', label: 'is written' },
  { value: 'read', label: 'is read' },
  { value: 'port', label: 'is used as a port' },
];

export function BreakpointList({ onMemory }: { onMemory: (address: number) => void }) {
  const items = useMachine((state) => state.breakpoints);
  const images = useImages();
  const [kind, setKind] = useState<Kind>('change');
  const [place, setPlace] = useState('');
  const [length, setLength] = useState(2);

  const nameOf = (item: Breakpoint): string => {
    const symbol = item.kind === 'port' ? null : nearestSymbol(images, item.address);
    return item.file ? `${item.file} line ${item.line}` : item.kind === 'port' ? `port ${item.address}` : symbol ? symbolText(symbol.name, symbol.offset) : String(item.address);
  };
  const add = async (): Promise<void> => {
    const address = await findPlace(place, parseNumber).catch(() => null);
    if (address === null) {
      toast({ text: `No program in memory has a name like '${place}'.`, level: 'warning' });
    } else {
      void addBreakpoint({ kind, address, length: kind === 'code' || kind === 'port' ? 1 : length });
      setPlace('');
    }
  };
  return (
    <div className="stops">
      <form
        className="view-tools"
        onSubmit={(event) => {
          event.preventDefault();
          void add();
        }}
      >
        <span>Stop when</span>
        <input className="field field-s code stop-place" aria-label="Name or address" placeholder="total" value={place} spellCheck={false} onChange={(event) => setPlace(event.target.value)} />
        <Select size="s" label="What happens" value={kind} onChange={setKind} options={KINDS} />
        {kind !== 'code' && kind !== 'port' && (
          <>
            <NumberField size="s" label="Trytes" value={length} min={1} max={4_782_969} onChange={setLength} className="stop-length" />
            <span>trytes long</span>
          </>
        )}
        <Button size="s" type="submit" disabled={!place.trim()}>
          Add
        </Button>
      </form>
      {items.length === 0 ? (
        <Empty title="No breakpoints">Click in the margin of the listing, or press F9 there, and the machine stops before that line. Here you can also stop when a variable changes.</Empty>
      ) : (
        <ul className="stop-list">
          {items.map((item) => (
            <li key={item.id}>
              <input type="checkbox" checked={item.enabled} aria-label={`Breakpoint ${nameOf(item)} on`} onChange={(event) => void changeBreakpoint(item.id, { enabled: event.target.checked })} />
              <button
                type="button"
                className="frame-name code"
                onClick={() => (item.kind === 'code' ? useNavigation.getState().showCode(item.address) : item.kind !== 'port' && onMemory(item.address))}
              >
                {nameOf(item)}
              </button>
              <span className="stop-kind">
                {KINDS.find((candidate) => candidate.value === item.kind)?.label}
                {item.hits > 0 && `, stopped ${times(item.hits)}`}
              </span>
              <Condition item={item} />
              <IconButton size="s" label={`Remove breakpoint ${nameOf(item)}`} icon={<XIcon size={13} />} onClick={() => void removeBreakpoint(item.id)} />
              {item.error && <p className="wrong">{item.error}</p>}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

function Condition({ item }: { item: Breakpoint }) {
  const [draft, setDraft] = useState<string | null>(null);
  const commit = (): void => {
    if (draft !== null && draft.trim() !== item.condition) {
      void changeBreakpoint(item.id, { condition: draft.trim() });
    }
    setDraft(null);
  };
  return (
    <input
      className="field field-s code stop-condition"
      aria-label="Only if"
      placeholder="always"
      data-tip="Stop only if this is true, for example A > 5 or [total] == 3"
      value={draft ?? item.condition}
      spellCheck={false}
      onChange={(event) => setDraft(event.target.value)}
      onBlur={commit}
      onKeyDown={(event) => event.key === 'Enter' && commit()}
    />
  );
}
