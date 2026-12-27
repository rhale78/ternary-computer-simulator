import { memo, useEffect, useId, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react';
import { create } from 'zustand';
import { useNavigation } from '../../app/navigation';
import { changeSettings, useSettings } from '../../app/settings';
import { Choice, classes, formatBase27, formatTrits, formatValue, Menu, Select, toast, TritText, TRYTE_MAX, TRYTE_TRITS, type NumberFormat } from '../../design';
import { connection } from '../../net/client';
import { asInt16 } from '../../net/frames';
import type { DataKind } from '../../net/protocol';
import { useBlocks, useMachine } from '../../net/stores';
import { cellTexts, markText, mostPerTryte, pack, PACKING_CHOICE, PACKING_NAMES, visible, type Packing } from '../../text/packed';
import { isFast, useCalm, useStops } from '../calm';
import { ADDRESS_CHARS, addressAt, CELL, characterOf, GRID, gridRows, markChanges, parseCell, rowOfAddress, startsValue, stringAt, textCell, widthFor, windowFor, type MemoryPicture } from '../model/memoryGrid';
import { CONSOLE_TEXT, imageAt, placeOfAddress, regionOf } from '../model/regions';
import { describeTyped, parseTyped, typedCells, type TypedPlace } from '../model/typed';
import { dataOf, isText, packingOf, sizeOf } from '../map/model';
import { describePlace, nameThis, useMap, useMemoryMap } from '../map/store';
import { rereadCode } from '../programs';
import { GoTo } from './GoTo';

const ROW = 20;
const OVERSCAN = 8;
const LIVE_MS = 250;
/** The line above the sheet shows this much of a text. */
const MOST_SHOWN = 400;

interface Shown extends MemoryPicture {
  cycle: number;
  changed: ReadonlySet<number>;
}

/** What the sheet shows, or null for the notation of the settings. It outlives a look at another tab. */
export const useNotation = create<{ notation: NumberFormat | 'text' | 'types' | null }>(() => ({ notation: null }));

/** All memory of the computer on one long sheet. Only what is in view is asked for and drawn. */
export function MemoryGrid() {
  useBlocks(['status', 'cpu', 'os'], 20);
  const id = useId();
  const { image, images } = useMemoryMap();
  const places = useMap((state) => state.places);
  const usual = useSettings((settings) => settings.numberFormat);
  const notation = useNotation((state) => state.notation) ?? usual;
  const packing = useSettings((settings) => settings.memoryPacking);
  const asText = notation === 'text';
  const asTypes = notation === 'types';
  const format: NumberFormat = notation === 'text' ? 'decimal' : notation === 'types' ? usual : notation;
  // The longest word takes the room of two cells.
  const cell = asText ? textCell(packing) : asTypes ? Math.max(CELL.decimal, CELL[format]) : CELL[format];
  const [box, setBox] = useState<HTMLDivElement | null>(null);
  const [size, setSize] = useState({ top: 0, height: 400, chars: 60 });
  const [cursor, setCursor] = useState(() => useMachine.getState().cpu?.registers.SP ?? 0);
  const [draft, setDraft] = useState<string | null>(null);
  const [shown, setShown] = useState<Shown | null>(null);
  const fast = useCalm((state) => isFast(state.status));
  const stop = useStops((state) => state.count);
  const os = useCalm((state) => state.os, 1);
  const stackPointer = useCalm((state) => state.cpu?.registers.SP ?? 0, 2);
  const selection = useNavigation((state) => state.selection);
  const latest = useRef<Shown | null>(null);
  const ruler = useRef<HTMLSpanElement>(null);

  // A value that begins in the last cell of a row goes on to the right of it.
  const width = asTypes ? widthFor(size.chars - cell, cell, 0) : widthFor(size.chars, cell, asText ? mostPerTryte(packing) : 1);
  const grid = useMemo(() => GRID(width), [width]);

  useLayoutEffect(() => {
    if (!box) {
      return undefined;
    }
    const measure = (): void => {
      const character = (ruler.current?.getBoundingClientRect().width ?? 72) / 10;
      setSize({ top: box.scrollTop, height: box.clientHeight, chars: box.clientWidth / character });
    };
    const observer = new ResizeObserver(measure);
    observer.observe(box);
    return () => observer.disconnect();
  }, [box]);

  const bring = (address: number, always = false): void => {
    if (box) {
      const top = rowOfAddress(grid, address) * ROW;
      if (always || top < box.scrollTop + ROW || top + 2 * ROW > box.scrollTop + box.clientHeight) {
        box.scrollTop = Math.max(0, top - box.clientHeight * (always ? 0.3 : 0.5));
      }
    }
  };
  // A change of width must not lose the place.
  useLayoutEffect(() => bring(cursor, true), [grid, box]);
  const goTo = (address: number): void => {
    setDraft(null);
    setCursor(address);
    bring(address, true);
  };
  useEffect(() => {
    if (selection?.kind === 'address') {
      goTo(selection.address);
    }
  }, [selection]);

  const firstRow = Math.floor(size.top / ROW);
  const lastRow = Math.min(gridRows(grid) - 1, Math.ceil((size.top + size.height) / ROW));
  const wanted = windowFor(grid, firstRow - OVERSCAN, lastRow + OVERSCAN);

  useEffect(() => {
    let waiting: { address: number; trytes: Int16Array; cycle: number } | null = null;
    let timer = 0;
    let stopWatching: (() => void) | null = null;
    const take = (): void => {
      timer = 0;
      if (waiting) {
        latest.current = markChanges(latest.current, waiting);
        waiting = null;
        setShown(latest.current);
      }
    };
    // While the sheet moves past, only the place where it comes to rest is worth asking for.
    const start = window.setTimeout(() => {
      stopWatching = connection.watchMemory(wanted.address, wanted.count, (block, cycle) => {
        // The frame's buffer is reused for nothing else, so a view of it is enough.
        waiting = { address: wanted.address, trytes: asInt16(block), cycle };
        if (!isFast(useMachine.getState().status)) {
          clearTimeout(timer);
          take();
        } else if (timer === 0) {
          timer = window.setTimeout(take, latest.current?.address === wanted.address ? LIVE_MS : 0);
        }
      });
    }, 40);
    return () => {
      clearTimeout(start);
      clearTimeout(timer);
      stopWatching?.();
    };
  }, [wanted.address, wanted.count]);

  // Marks belong to one step. After a step that wrote nothing here, none may be left over.
  const cycles = useStops((state) => (state.count === stop ? (useMachine.getState().status?.cycles ?? 0) : 0));
  const marks = shown && (fast || shown.cycle >= cycles) ? shown.changed : NONE;

  const valueAt = (address: number): number | null =>
    shown && address >= shown.address && address < shown.address + shown.trytes.length ? shown.trytes[address - shown.address] : null;

  const move = (address: number): void => {
    const region = regionOf(address);
    if (region) {
      setDraft(null);
      setCursor(address);
      bring(address);
    }
  };
  const write = (values: number[], at = cursor): boolean => {
    const last = at + values.length - 1;
    if (regionOf(at)?.name === 'ROM') {
      toast('ROM keeps what it has. It cannot be written.');
    } else if (regionOf(last)?.name !== regionOf(at)?.name) {
      toast({ text: 'The memory ends before this text does.', level: 'warning' });
      return false;
    } else {
      connection.send({ t: 'setMemory', address: at, values });
      if (imageAt(images, at)) {
        rereadCode();
      }
    }
    return true;
  };
  const commitText = (text: string): void => {
    try {
      if (write(pack(text, packing))) {
        setDraft(null);
        box?.focus();
      }
    } catch (error) {
      toast({ text: error instanceof Error ? error.message : 'This text cannot be packed.', level: 'warning' });
    }
  };
  const commitTyped = ({ first, size, kind }: TypedPlace, text: string, step: number): void => {
    const values = parseTyped(kind, text);
    if (values === null) {
      toast({ text: `This does not fit here: ${EXAMPLES[kind] ?? 'change packed text in the notation Text'}.`, level: 'warning' });
      return;
    }
    const at = kind === 'char' ? cursor : first;
    if (kind === 'char' && at + values.length > first + size) {
      toast({ text: `There is room for ${first + size - at} more characters.`, level: 'warning' });
      return;
    }
    if (write(values, at)) {
      setDraft(null);
      box?.focus();
      move(step > 0 ? at + values.length : at - 1);
    }
  };
  const commit = (text: string, step: number): void => {
    const value = parseCell(text, format);
    if (value === null || Math.abs(value) > TRYTE_MAX) {
      toast({ text: `A tryte holds a number from -${TRYTE_MAX} to ${TRYTE_MAX}, or a character such as 'A'.`, level: 'warning' });
      return;
    }
    write([value]);
    setDraft(null);
    box?.focus();
    move(cursor + step);
  };
  const draftOf = (address: number): string => {
    const value = valueAt(address);
    const typedHere = asTypes && shown ? describeTyped(shown, types, address) : null;
    if (typedHere) {
      return typedHere.kind === 'char' ? (typed?.[address - shown!.address]?.text ?? '') : typedHere.value.replace(/^→/, '');
    }
    if (asText) {
      const text = stringAt(shown ?? EMPTY, address, packing);
      return text?.state === 'ends' ? text.text : '';
    }
    return value === null ? '' : formatValue(value, TRYTE_TRITS, format, true);
  };
  const edit = (address: number): void => {
    const text = draftOf(address);
    // A field of one line would drop them without a word.
    if (/\p{Cc}/u.test(text)) {
      toast('This text has line breaks or other control characters. Change it as numbers.');
    } else {
      setDraft(text);
    }
  };
  const press = (event: KeyboardEvent): void => {
    if (event.target !== event.currentTarget || event.ctrlKey || event.altKey || event.metaKey) {
      return;
    }
    const page = Math.max(1, Math.floor(size.height / ROW) - 2) * width;
    const step = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -width, ArrowDown: width, PageUp: -page, PageDown: page }[event.key];
    if (step !== undefined) {
      event.preventDefault();
      move(cursor + step);
    } else if (event.key === 'Home' || event.key === 'End') {
      event.preventDefault();
      const start = Math.floor(cursor / width) * width;
      move(event.key === 'Home' ? start : start + width - 1);
    } else if (event.key === 'Enter' || event.key === 'F2') {
      event.preventDefault();
      edit(cursor);
    } else if (asText || typed?.[cursor - (shown?.address ?? 0)] ? event.key.length === 1 : startsValue(event.key, format)) {
      event.preventDefault();
      setDraft(event.key);
    }
  };

  /** The program's description of its data, and the user's map, which knows better. */
  const types = useMemo(
    () => (asTypes ? [...images.flatMap((item) => item.data), ...places.flatMap(({ entry, address }) => (address === null ? [] : [dataOf(entry, address, shown)]))] : []),
    [asTypes, images, places, shown],
  );
  const typed = useMemo(() => (asTypes && shown ? typedCells(shown, types) : null), [asTypes, shown, types]);
  const typedPlace = asTypes && shown ? describeTyped(shown, types, cursor) : null;
  const here = asText && shown ? stringAt(shown, cursor, packing) : null;
  const texts = useMemo(() => (asText && shown ? cellTexts(shown.trytes, packing, cursor - shown.address) : null), [asText, shown, packing, cursor]);
  /** Which cells belong to a place of the user's map. */
  const named = useMemo(() => {
    const cells = new Map<number, { name: string; first: number; size: number }>();
    if (shown) {
      const last = shown.address + shown.trytes.length - 1;
      for (const { entry, address } of places) {
        if (address !== null) {
          // A text without a length ends where its end stands. As long as its beginning is not in view, that is not known.
          const size = isText(entry.type) && entry.length === null ? Math.max(1, stringAt(shown, address, packingOf(entry.type))?.length ?? 1) : sizeOf(entry);
          for (let at = Math.max(address, shown.address); at <= Math.min(address + size - 1, last); at++) {
            cells.set(at, { name: entry.name, first: address, size });
          }
        }
      }
    }
    return cells;
  }, [places, shown]);
  const place = named.get(cursor);
  const rows = [];
  for (let row = Math.max(0, firstRow - OVERSCAN); row <= Math.min(gridRows(grid) - 1, lastRow + OVERSCAN); row++) {
    const { part, address } = addressAt(grid, row);
    if (address === null) {
      rows.push(
        <div key={row} className="mem-heading" style={{ top: row * ROW }}>
          <strong>{part.region.name}</strong> {part.region.help}
        </div>,
      );
      continue;
    }
    const cells: (number | null)[] = [];
    const words: string[] = [];
    let marked = '';
    let names = '';
    let kinds = '';
    for (let i = 0; i < width; i++) {
      const at = address + i;
      cells.push(at < part.region.first || at > part.region.last ? null : valueAt(at));
      marked += marks.has(at) ? '1' : '0';
      const owner = named.get(at);
      names += owner === undefined ? '0' : owner.first === at ? '2' : '1';
      if (texts) {
        words.push(cells[i] === null ? '' : (texts[at - shown!.address] ?? ''));
      } else if (asTypes) {
        const known = typed?.[at - (shown?.address ?? 0)] ?? null;
        words.push(cells[i] === null ? '' : known ? known.text : formatValue(cells[i]!, TRYTE_TRITS, format));
        kinds += cells[i] === null || !known ? '.' : (COLOURS[known.kind] ?? 't');
      }
    }
    const inRow = cursor >= address && cursor < address + width;
    rows.push(
      <MemoryRow
        key={row}
        id={id}
        top={row * ROW}
        address={address}
        cells={cells}
        words={texts || asTypes ? words : null}
        content={texts || asTypes ? `${cells.join()}|${words.join('|')}|${kinds}` : cells.join()}
        kinds={kinds}
        textFrom={here ? cursor - address : typedPlace ? typedPlace.first - address : 0}
        textTo={here ? Math.min(cursor + here.length - address, width) : typedPlace ? Math.min(typedPlace.first + typedPlace.size - address, width) : 0}
        alone={asTypes || (asText && packing === 'unicode')}
        marked={marked}
        names={names}
        format={format}
        cursor={inRow ? cursor - address : -1}
        pointer={stackPointer >= address && stackPointer < address + width ? stackPointer - address : -1}
        onCell={(at) => {
          setDraft(null);
          setCursor(at);
        }}
        onEdit={(at) => {
          setCursor(at);
          edit(at);
        }}
      />,
    );
  }

  const value = valueAt(cursor);
  const high = valueAt(cursor + 1);
  const cursorRow = rowOfAddress(grid, cursor);
  const column = cursor - (addressAt(grid, cursorRow).address ?? 0);
  return (
    <div className="memory" style={{ ['--cell' as string]: `${cell}ch` }}>
      <div className="view-tools">
        <GoTo onGo={goTo} label="Go to name or address" />
        <Menu
          size="s"
          trigger="Show"
          tip="Places worth a look"
          items={[
            ...(['SP', 'FP', 'X', 'Y'] as const).map((name) => ({
              id: name,
              label: { SP: 'Top of the stack', FP: 'Variables of this function', X: 'Where X points', Y: 'Where Y points' }[name],
              help: `At ${useMachine.getState().cpu?.registers[name] ?? 0}, the value of ${name}`,
              onSelect: () => goTo(useMachine.getState().cpu?.registers[name] ?? 0),
            })),
            { id: 'pc', label: 'The next instruction', onSelect: () => goTo(useMachine.getState().cpu?.pc ?? 0) },
            'line',
            { id: 'text', label: 'Text on the screen', help: 'Two trytes per cell: the character and its colours', onSelect: () => goTo(CONSOLE_TEXT) },
            { id: 'pixels', label: 'Pixels of graphics programs', onSelect: () => goTo(1_614_006) },
            { id: 'low', label: 'First memory for programs', onSelect: () => goTo(729) },
            'line',
            {
              id: 'name',
              label: 'Give the marked place a name',
              help: 'Puts it into your map, with its value',
              onSelect: () => nameThis({ at: describePlace(typedPlace?.first ?? cursor, images, image), type: asText ? packing : 'word', length: null }),
            },
          ]}
        />
        <Choice
          size="s"
          label="Notation"
          value={notation}
          onChange={(next) => {
            setDraft(null);
            useNotation.setState({ notation: next });
          }}
          options={[
            { value: 'decimal', label: 'Decimal' },
            { value: 'trits', label: 'Trits' },
            { value: 'base27', label: 'Base 27', tip: 'One character for three trits, as hexadecimal is for four bits' },
            { value: 'text', label: 'Text', tip: 'What the trytes say when they are characters' },
            { value: 'types', label: 'By type', tip: 'Numbers, floats, addresses and texts, each as the program\nand your map declare them. The rest stays as it is.' },
          ]}
        />
        {asText && (
          <Select<Packing>
            size="s"
            label="How the text is packed"
            value={packing}
            onChange={(memoryPacking) => {
              setDraft(null);
              changeSettings({ memoryPacking });
            }}
            options={PACKING_CHOICE.map((item) => ({ value: item, label: PACKING_NAMES[item].name }))}
          />
        )}
      </div>
      <p className="memory-place" role="status">
        <strong>{cursor}</strong> {place && <span className="memory-name">{placeText(place, cursor)}</span>} {placeOfAddress(cursor, images, os, stackPointer)}{' '}
        {typedPlace ? (
          <span className="value memory-typed">
            {typedPlace.what} <strong>{typedPlace.value}</strong>
          </span>
        ) : asText && value !== null ? (
          <TextLine mark={markText(value, high)} here={here} help={PACKING_NAMES[packing].help} />
        ) : value !== null && (
          <span className="value">
            {value} {characterOf(value) !== '·' && `'${characterOf(value)}' `}
            <TritText value={value} width={9} /> 0z{formatBase27(value, 3)}
            {high !== null && `, as a word ${value + high * 19683}`}
          </span>
        )}
      </p>
      <span ref={ruler} className="ruler code" aria-hidden>
        0000000000
      </span>
      <div
        ref={setBox}
        className="memory-sheet code"
        role="grid"
        aria-label="Memory"
        aria-rowcount={gridRows(grid)}
        aria-activedescendant={`${id}-${cursor}`}
        tabIndex={0}
        onScroll={(event) => {
          const { scrollTop } = event.currentTarget;
          setSize((old) => ({ ...old, top: scrollTop }));
        }}
        onKeyDown={press}
      >
        <div className="memory-rows" style={{ height: gridRows(grid) * ROW }}>
          {rows}
          {draft !== null && (
            <input
              className={classes('memory-edit code', asText && 'memory-edit-text')}
              style={{ top: cursorRow * ROW, left: `calc(${ADDRESS_CHARS}ch + ${column} * var(--cell))` }}
              aria-label={asText ? `New text from ${cursor} on` : `New value at ${typedPlace?.first ?? cursor}`}
              data-tip={asText ? 'Enter writes this text and the end behind it' : undefined}
              value={draft}
              autoFocus
              spellCheck={false}
              onChange={(event) => setDraft(event.target.value)}
              onBlur={() => setDraft(null)}
              onKeyDown={(event) => {
                if (event.key === 'Enter' || event.key === 'Tab') {
                  event.preventDefault();
                  if (asText) {
                    commitText(draft);
                  } else if (typedPlace) {
                    commitTyped(typedPlace, draft, event.shiftKey ? -1 : 1);
                  } else {
                    commit(draft, event.shiftKey ? -1 : 1);
                  }
                } else if (event.key === 'Escape') {
                  event.stopPropagation();
                  setDraft(null);
                  box?.focus();
                }
              }}
            />
          )}
        </div>
      </div>
    </div>
  );
}

const NONE: ReadonlySet<number> = new Set();
/** Kinds that look alike have one colour. Everything else is text. */
const COLOURS: Partial<Record<DataKind, string>> = { tryte: 'n', trit: 'n', word: 'n', tcd: 'n', float: 'f', pointer: 'p' };
const EXAMPLES: Partial<Record<DataKind, string>> = {
  tryte: `a tryte is a number from -${TRYTE_MAX} to ${TRYTE_MAX}`,
  trit: 'a trit is +, 0 or -',
  word: 'a word is a whole number of up to 193,710,244',
  pointer: 'an address is a whole number of up to 193,710,244',
  float: 'a float is a number such as 2.5 or 1e-3, up to about 1.8e19',
  tcd: 'a coded decimal has up to six digits',
  char: "write characters, or \\0, \\n or \\7 for those without a picture",
};
const EMPTY: MemoryPicture = { address: 0, trytes: new Int16Array(0) };

const placeText = ({ name, first, size }: { name: string; first: number; size: number }, at: number): string =>
  size === 1 ? `${name}, ` : `${name}, tryte ${at - first + 1} of ${size}, `;

/** The whole text from the marked tryte on, however many trytes it has. */
function TextLine({ mark, here, help }: { mark: string | null; here: ReturnType<typeof stringAt>; help: string }) {
  if (here === null) {
    return <span className="value">{help}</span>;
  }
  const { text, length, state } = here;
  const trytes = `${length} ${length === 1 ? 'tryte' : 'trytes'}`;
  const size = state === 'ends' ? trytes : state === 'goes on' ? 'goes on below' : length === 0 ? 'no text begins here' : `${trytes}, then something else`;
  return (
    <span className="value memory-string">
      <span className="memory-string-size">
        {size}
        {mark && `. ${mark}`}
      </span>
      {length > 0 && <q>{visible(text.slice(0, MOST_SHOWN))}</q>}
    </span>
  );
}

interface MemoryRowProps {
  id: string;
  top: number;
  address: number;
  cells: (number | null)[];
  /** What the cells say in the chosen packing, or null while they show numbers. */
  words: string[] | null;
  /** The part of the row that belongs to the text at the marked tryte. */
  textFrom: number;
  textTo: number;
  /** The cells already are the text, so it is not shown a second time. */
  alone: boolean;
  /** Per cell the colour of its type, or a point. Empty in the other notations. */
  kinds: string;
  /** The cells as text, to see quickly whether anything changed. */
  content: string;
  marked: string;
  /** Per cell: 2 where a named place begins, 1 in the rest of it. */
  names: string;
  format: NumberFormat;
  cursor: number;
  pointer: number;
  onCell: (address: number) => void;
  onEdit: (address: number) => void;
}

const MemoryRow = memo(
  function MemoryRow({ id, top, address, cells, words, kinds, textFrom, textTo, alone, marked, names, format, cursor, pointer, onCell, onEdit }: MemoryRowProps) {
    return (
      <div role="row" className={classes('mem-row', words && 'mem-words', kinds && 'mem-types', Math.floor(top / ROW / 3) % 2 === 1 && 'mem-bar')} style={{ top }}>
        <span role="rowheader" className="mem-address">
          {address}
        </span>
        {cells.map((value, i) => (
          <span
            key={i}
            id={`${id}-${address + i}`}
            role="gridcell"
            aria-selected={i === cursor}
            className={classes('mem-cell', (words && kinds ? words[i] === '0' || words[i] === '\\0' : value === 0) && 'mem-zero', kinds && kinds[i] !== '.' && `mem-type-${kinds[i]}`, marked[i] === '1' && 'mem-changed', names[i] > '0' && 'mem-named', names[i] === '2' && 'mem-named-first', i === cursor && 'mem-cursor', i >= textFrom && i < textTo && 'mem-string', i === pointer && 'mem-pointer')}
            data-tip={i === pointer ? 'SP points here' : undefined}
            onPointerDown={() => onCell(address + i)}
            onDoubleClick={() => onEdit(address + i)}
          >
            {kinds && kinds[i] === '.' && format === 'trits' && value !== null ? <TritText value={formatTrits(value, 9)} /> : words ? words[i] : value === null ? '' : format === 'trits' ? <TritText value={formatTrits(value, 9)} /> : formatValue(value, TRYTE_TRITS, format)}
          </span>
        ))}
        {!alone && (
          <span className="mem-text" aria-hidden>
            {words ? words.join('') : cells.map((value) => (value === null ? ' ' : characterOf(value))).join('')}
          </span>
        )}
      </div>
    );
  },
  (a, b) =>
    a.content === b.content && a.textFrom === b.textFrom && a.textTo === b.textTo && a.alone === b.alone && a.marked === b.marked && a.names === b.names && a.cursor === b.cursor && a.pointer === b.pointer && a.format === b.format && a.address === b.address && a.top === b.top,
);
