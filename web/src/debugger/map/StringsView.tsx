import { useMemo, type FormEvent } from 'react';
import { MapPinIcon } from '@phosphor-icons/react/dist/csr/MapPin';
import { create } from 'zustand';
import { Button, Empty, IconButton, Select } from '../../design';
import { api, ApiError } from '../../net/api';
import type { FoundStrings } from '../../net/protocol';
import { visible, PACKING_CHOICE, PACKING_NAMES, type Packing } from '../../text/packed';
import { REGIONS } from '../model/regions';
import { TYPES, type EntryType } from './model';
import { describePlace, nameThis, useMemoryMap } from './store';

const ALL = 'all';
const PROGRAM = 'program';

interface Search {
  where: string;
  packing: Packing | typeof ALL;
  least: string;
  found: FoundStrings | null;
  /** What was searched, in words. */
  place: string;
  busy: boolean;
  problem: string;
}
/** The result stays while the user looks at one of the places in the memory view. */
const useSearch = create<Search>(() => ({ where: PROGRAM, packing: ALL, least: '4', found: null, place: '', busy: false, problem: '' }));
let latest = 0;

export function StringsView({ onMemory }: { onMemory: (address: number, type: EntryType) => void }) {
  const { image, images } = useMemoryMap();
  const { where, packing, least, found, place, busy, problem } = useSearch();
  const places = useMemo(
    () => [
      { value: PROGRAM, label: `Running: ${image?.name ?? 'nothing'}`, first: image?.base ?? 0, size: image?.size ?? 0 },
      ...REGIONS.map((region) => ({ value: region.name, label: `All ${region.name === 'Video memory' ? 'video memory' : region.name}`, first: region.first, size: region.last - region.first + 1 })),
      ...images.filter((item) => item.id !== 'rom').map((item) => ({ value: item.id, label: item.pid === null || item.pid < 0 ? item.name : `${item.name}, process ${item.pid}`, first: item.base, size: item.size })),
    ],
    [image, images],
  );
  const target = places.find((item) => item.value === where) ?? places[0];
  const search = async (event: FormEvent): Promise<void> => {
    event.preventDefault();
    const mine = ++latest;
    useSearch.setState({ busy: true, problem: '' });
    const kind = packing === ALL ? '' : `&packing=${packing}`;
    try {
      const result = await api.get<FoundStrings>(`/strings?from=${target.first}&count=${target.size}&min=${Math.max(1, Math.round(Number(least)) || 4)}${kind}`);
      if (mine === latest) {
        useSearch.setState({ found: result, place: target.label.replace(/^Running: /, ''), busy: false });
      }
    } catch (error) {
      if (mine === latest) {
        useSearch.setState({ busy: false, problem: error instanceof ApiError ? error.message : 'The simulator does not answer.' });
      }
    }
  };
  return (
    <div className="map-view">
      <form className="view-tools" onSubmit={(event) => void search(event)}>
        <Select size="s" label="Where to look" value={target.value} onChange={(next) => useSearch.setState({ where: next })} options={places.map(({ value, label }) => ({ value, label }))} />
        <Select
          size="s"
          label="How the text is packed"
          value={packing}
          onChange={(next) => useSearch.setState({ packing: next })}
          options={[{ value: ALL, label: 'Every packing' }, ...PACKING_CHOICE.map((item) => ({ value: item, label: PACKING_NAMES[item].name }))]}
        />
        <label className="strings-least">
          at least
          <input className="field field-s code" inputMode="numeric" value={least} onChange={(event) => useSearch.setState({ least: event.target.value })} />
          characters
        </label>
        <Button size="s" type="submit" variant="main" disabled={busy || target.size === 0}>
          Search
        </Button>
      </form>
      <p className="strings-said" role="status">
        {problem || (busy ? 'Searching' : found && saidOf(found, place))}
      </p>
      {!found || found.strings.length === 0 ? (
        <Empty title={found ? 'No text was found' : 'Texts in memory'}>
          {found
            ? 'Only texts with an end are found. A short packed text looks like any other numbers: search a smaller place, or choose its packing.'
            : 'Searches the memory as it is at this moment for texts in one of the ten packings. In most of them nearly every number is some letter, so only what reads like written text is shown, and short packed texts can be missed.'}
        </Empty>
      ) : (
        <div className="table-scroll">
          <table className="map-table strings-table">
            <thead>
              <tr>
                <th scope="col">Address</th>
                <th scope="col">Text</th>
                <th scope="col">Packing</th>
                <th scope="col">Trytes</th>
                <th scope="col">Near</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {found.strings.map((item) => (
                <tr key={item.address}>
                  <td className="map-address">
                    <button type="button" className="link" data-tip="Show it in memory" onClick={() => onMemory(item.address, item.packing)}>
                      {item.address}
                    </button>
                  </td>
                  <td className="map-value code">{visible(item.text)}</td>
                  <td className="map-kind">{TYPES.find((type) => type.value === item.packing)?.label}</td>
                  <td className="strings-length">{item.length}</td>
                  <td className="strings-symbol code" data-tip={item.symbol ?? undefined}>
                    {item.symbol}
                  </td>
                  <td>
                    <IconButton
                      size="s"
                      label={`Put ${item.address} into the map`}
                      tip="Give it a name in the map"
                      icon={<MapPinIcon size={14} />}
                      onClick={() => nameThis({ at: describePlace(item.address, images, image), type: item.packing, length: null })}
                    />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}

function saidOf({ strings, total, searched }: FoundStrings, place: string): string {
  const count = (value: number): string => value.toLocaleString('en-US');
  return `${count(total)} ${total === 1 ? 'text' : 'texts'} in ${count(searched)} trytes of ${place.replace(/^All /, '')}${total > strings.length ? `, the first ${count(strings.length)} are shown` : ''}.`;
}
