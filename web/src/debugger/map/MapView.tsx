import { useEffect, useMemo, useRef, useState } from 'react';
import { XIcon } from '@phosphor-icons/react/dist/csr/X';
import { Button, Empty, IconButton, Select, toast } from '../../design';
import { connection } from '../../net/client';
import { asInt16 } from '../../net/frames';
import type { ImageDto } from '../../net/protocol';
import { useMachine } from '../../net/stores';
import { isFast } from '../calm';
import { dataText, sizeOfData, typeText, variablesOf } from '../model/typed';
import { addressOf, saveEntries, useMap, useMemoryMap, type NewEntry } from './store';
import { isLength, isText, MOST_ENTRIES, sizeOf, TYPES, valueOf, windowsFor, type EntryType } from './model';

const LIVE_MS = 250;
const RUNNING = '';
/** Rows for declared variables. Who wants others writes a part of the name. */
const MOST_DECLARED = 80;
/** What is read of a long variable for its line. */
const MOST_READ = 170;

/** Something whose value a row shows. */
interface Readable {
  address: number | null;
  size: number;
  read: (trytes: Int16Array) => string;
}

/** Places in memory that have a name and a type, with their present values. */
export function MapView({ onMemory }: { onMemory: (address: number, type: EntryType | 'declared') => void }) {
  const { image, images } = useMemoryMap();
  const chosen = useMap((state) => state.chosen);
  const places = useMap((state) => state.places);
  const [part, setPart] = useState('');
  const declared = useMemo(() => variablesOf(image?.data ?? []), [image]);
  const wanted = useMemo(() => declared.filter((item) => item.name.toLowerCase().includes(part.trim().toLowerCase())), [declared, part]);
  const rows = useMemo(
    (): Readable[] => [
      ...places.map(({ entry, address }) => ({ address, size: sizeOf(entry), read: (trytes: Int16Array) => valueOf(entry, trytes).text })),
      ...wanted.slice(0, MOST_DECLARED).map((item) => ({ address: item.address, size: Math.min(sizeOfData(item), MOST_READ), read: (trytes: Int16Array) => dataText(item, trytes) })),
    ],
    [places, wanted],
  );
  const values = useValues(rows);
  const names = useMemo(() => [...new Set(images.map((item) => item.name))], [images]);
  return (
    <div className="map-view">
      <div className="view-tools">
        <Select
          size="s"
          label="Map of"
          showLabel
          value={chosen ?? RUNNING}
          onChange={(name) => useMap.setState({ chosen: name === RUNNING ? null : name })}
          options={[{ value: RUNNING, label: `Running: ${image?.name ?? 'nothing'}` }, ...names.map((name) => ({ value: name, label: name }))]}
        />
      </div>
      {image && <NewPlace key={image.name} image={image} />}
      {places.length === 0 && declared.length === 0 ? (
        <Empty title={image ? `No names in ${image.name} yet` : 'No program is in memory'}>
          Give a place a name and say what stands there. The map belongs to the program and is there again when you start it the next time. A found text or the marked place in the
          memory view can become an entry too.
        </Empty>
      ) : (
        <div className="table-scroll">
          <table className="map-table">
            <thead>
              <tr>
                <th scope="col">Name</th>
                <th scope="col">Address</th>
                <th scope="col">Kind</th>
                <th scope="col">Value</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {places.map(({ entry, address }, i) => (
                <tr key={entry.id}>
                  <th scope="row">{entry.name}</th>
                  <td className="map-address">
                    {address === null ? (
                      <span className="quiet">{entry.at}</span>
                    ) : (
                      <button type="button" className="link" data-tip={`${entry.at}. Show it in memory`} onClick={() => onMemory(address, entry.type)}>
                        {address}
                      </button>
                    )}
                  </td>
                  <td className="map-kind">{TYPES.find((type) => type.value === entry.type)?.label}</td>
                  <td className="map-value code">{address === null ? <span className="quiet">not in memory now</span> : (values[i] ?? '')}</td>
                  <td>
                    <IconButton
                      size="s"
                      label={`Remove ${entry.name}`}
                      icon={<XIcon size={13} />}
                      onClick={() => {
                        const before = useMap.getState().entries;
                        saveEntries(before.filter((other) => other.id !== entry.id));
                        toast({ text: `${entry.name} is no longer in the map.`, action: { label: 'Undo', run: () => saveEntries(before) } });
                      }}
                    />
                  </td>
                </tr>
              ))}
            </tbody>
            {declared.length > 0 && (
              <tbody>
                <tr className="map-declared">
                  <th scope="rowgroup" colSpan={5}>
                    Declared by {image?.name}
                    <input className="field field-s" aria-label="Part of a name" placeholder="Part of a name" spellCheck={false} value={part} onChange={(event) => setPart(event.target.value)} />
                    {wanted.length > MOST_DECLARED && ` The first ${MOST_DECLARED} of ${wanted.length}`}
                    {wanted.length === 0 && ' No name with this in it'}
                  </th>
                </tr>
                {wanted.slice(0, MOST_DECLARED).map((item, i) => (
                  <tr key={item.address}>
                    <th scope="row">{item.name}</th>
                    <td className="map-address">
                      <button type="button" className="link" data-tip="Show it in memory" onClick={() => onMemory(item.address, 'declared')}>
                        {item.address}
                      </button>
                    </td>
                    <td className="map-kind" data-tip={typeText(item)}>
                      {typeText(item)}
                    </td>
                    <td className="map-value code">{values[places.length + i] ?? ''}</td>
                    <td />
                  </tr>
                ))}
              </tbody>
            )}
          </table>
        </div>
      )}
    </div>
  );
}

const NOTHING: NewEntry = { at: '', type: 'word', length: null };

function NewPlace({ image }: { image: ImageDto }) {
  const [fresh] = useState(() => useMap.getState().fresh ?? NOTHING);
  const [name, setName] = useState('');
  const [at, setAt] = useState(fresh.at);
  const [type, setType] = useState<EntryType>(fresh.type);
  const [length, setLength] = useState(fresh.length === null ? '' : String(fresh.length));
  const field = useRef<HTMLInputElement>(null);
  useEffect(() => {
    if (useMap.getState().fresh) {
      useMap.setState({ fresh: null });
      field.current?.focus();
    }
  }, []);
  const hasLength = isText(type) || type === 'words';
  const add = async (): Promise<void> => {
    const { entries } = useMap.getState();
    const size = !hasLength || length.trim() === '' ? (type === 'words' ? 1 : null) : Number(length);
    if (size !== null && !isLength(size)) {
      toast({ level: 'warning', text: 'The length is a whole number from 1 to 2000.' });
    } else if (entries.length >= MOST_ENTRIES) {
      toast({ level: 'warning', text: `A map has room for ${MOST_ENTRIES} names.` });
    } else {
      if ((await addressOf(at, image)) === null) {
        toast({ level: 'warning', text: `There is no place called ${at.trim()} in ${image.name}. Write a name, an address, or +120 for the 120th tryte of the program.` });
        return;
      }
      saveEntries([...useMap.getState().entries, { id: crypto.randomUUID?.() ?? String(Date.now()), name: name.trim(), at: at.trim(), type, length: size }]);
      setName('');
      setAt('');
      setLength('');
      field.current?.focus();
    }
  };
  return (
    <form
      className="view-tools map-new"
      onSubmit={(event) => {
        event.preventDefault();
        void add();
      }}
    >
      <input ref={field} className="field field-s map-name" aria-label="Name" placeholder="Name" maxLength={40} value={name} onChange={(event) => setName(event.target.value)} />
      <input
        className="field field-s code map-at"
        aria-label="Name in the program or address"
        placeholder="total, +120, 5000"
        data-tip={'A name of the program, an address,\nor +120 for the 120th tryte of the program'}
        spellCheck={false}
        value={at}
        onChange={(event) => setAt(event.target.value)}
      />
      <Select<EntryType> size="s" label="Kind" value={type} onChange={setType} options={TYPES} />
      <input
        className="field field-s code map-length"
        aria-label={type === 'words' ? 'Number of words' : 'Trytes'}
        placeholder={type === 'words' ? 'words' : isText(type) ? 'to its end' : ''}
        inputMode="numeric"
        disabled={!hasLength}
        value={hasLength ? length : ''}
        onChange={(event) => setLength(event.target.value)}
      />
      <Button size="s" type="submit" disabled={!name.trim() || !at.trim()}>
        Add
      </Button>
    </form>
  );
}

/** The present value of each place. The server sends the memory itself, and only what is needed. */
function useValues(places: readonly Readable[]): string[] {
  const [values, setValues] = useState<string[]>([]);
  useEffect(() => {
    const windows = windowsFor(places.flatMap(({ address, size }) => (address === null ? [] : [{ first: address, count: size }])));
    const memory = new Map<number, Int16Array>();
    let timer = 0;
    const take = (): void => {
      timer = 0;
      const next = places.map(({ address, size, read }) => {
        if (address === null) {
          return '';
        }
        const window = windows.find((item) => address >= item.address && address + size <= item.address + item.count);
        const trytes = window && memory.get(window.address);
        return trytes ? read(trytes.subarray(address - window.address, address - window.address + size)) : window ? '' : 'too far from the others to be read with them';
      });
      setValues((old) => (old.length === next.length && old.every((value, i) => value === next[i]) ? old : next));
    };
    const stops = windows.map((window) =>
      connection.watchMemory(window.address, window.count, (block) => {
        memory.set(window.address, asInt16(block));
        if (timer === 0) {
          timer = self.setTimeout(take, isFast(useMachine.getState().status) ? LIVE_MS : 0);
        }
      }),
    );
    return () => {
      clearTimeout(timer);
      stops.forEach((stop) => stop());
    };
  }, [places]);
  return values;
}
