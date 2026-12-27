import { useEffect, useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react';
import { TritText } from '../../design';
import { connection } from '../../net/client';
import { asInt16 } from '../../net/frames';
import { BLOCK_CACHE } from '../../net/protocol';
import { useMachine } from '../../net/stores';
import { isFast, useCalm } from '../calm';
import { addressOfEntry, cellOf, entryOf, explainMiss, hitRate, LARGE_ROWS, rowsOf, rowTrits, SMALL_ROWS, splitAddress, usesSince, WIDE, type CacheUse } from '../model/cache';
import { placeOfAddress } from '../model/regions';
import { useImages } from '../programs';

const BANK_GAP = 6;
const FLASH_MS = 700;
const TITLES = ['Instruction cache', 'Data cache'] as const;
const USES = ['Keeps instructions, so that fetch need not go to memory.', 'Keeps what programs load and store.'] as const;
const percent = (rate: number | null): string => (rate === null ? 'no use yet' : `${(rate * 100).toFixed(1)} %`);

interface Flash {
  use: CacheUse;
  at: number;
}

/** One cache as a map: a cell for each tryte it can hold, three banks below each other. */
export function CacheMap({ cache }: { cache: 0 | 1 }) {
  const id = useId();
  const canvas = useRef<HTMLCanvasElement>(null);
  const box = useRef<HTMLDivElement>(null);
  const content = useRef<Int16Array | null>(null);
  const flashes = useRef(new Map<number, Flash>());
  const [version, setVersion] = useState(0);
  const [rows, setRows] = useState(() => (useMachine.getState().status?.features.largeCache ? LARGE_ROWS : SMALL_ROWS));
  const entries = 3 * rows;
  const bankHigh = rows / WIDE;
  const high = 3 * bankHigh;
  const [cell, setCell] = useState(12);
  const [chosen, setChosen] = useState<number | null>(null);
  const [miss, setMiss] = useState<CacheUse | null>(null);
  const images = useImages();
  const os = useCalm((state) => state.os, 1);
  const stats = useCalm((state) => state.stats, 1);
  const enabled = useCalm((state) => (cache === 0 ? state.status?.features.icache : state.status?.features.dcache) ?? true, 2);

  useLayoutEffect(() => {
    const element = box.current;
    if (!element) {
      return undefined;
    }
    const observer = new ResizeObserver(() => setCell(Math.max(8, Math.min(rows === LARGE_ROWS ? 9 : 17, Math.floor(element.clientWidth / WIDE)))));
    observer.observe(element);
    return () => observer.disconnect();
  }, [rows]);

  // Another processor: its places are others, and nothing has happened in them yet.
  const known = useRef(rows);
  useEffect(() => {
    if (known.current !== rows) {
      known.current = rows;
      flashes.current.clear();
      setChosen(null);
      setMiss(null);
    }
  }, [rows]);

  useEffect(() => {
    let last = useMachine.getState().pipeline?.cacheUses.at(-1)?.cycle ?? -1;
    let timer = 0;
    const redraw = (): void => setVersion((count) => count + 1);
    const stopContent = connection.onBlock(BLOCK_CACHE, (block) => {
      if (block.id === cache) {
        content.current = asInt16(block);
        setRows(rowsOf(content.current));
        redraw();
      }
    });
    // The content is only sent when it has changed. A hit changes nothing, so the flashes come from the pipeline.
    const stopUses = useMachine.subscribe(({ pipeline }, old) => {
      if (!pipeline || pipeline === old.pipeline) {
        return;
      }
      const uses = usesSince(pipeline.cacheUses, cache, last);
      last = pipeline.cacheUses.at(-1)?.cycle ?? last;
      if (uses.length === 0) {
        return;
      }
      if (isFast(useMachine.getState().status)) {
        // Each sample begins with empty caches. What the one before it found is no longer there.
        flashes.current.clear();
      }
      const now = performance.now();
      for (const use of uses) {
        flashes.current.set(entryOf(use.address, content.current ? rowsOf(content.current) : rows), { use, at: now });
      }
      const missed = uses.findLast((use) => !use.hit);
      if (missed) {
        setMiss(missed);
      }
      redraw();
      // The last flashes have to go out even when the machine stands still.
      clearTimeout(timer);
      timer = window.setTimeout(redraw, FLASH_MS + 20);
    });
    return () => {
      stopContent();
      stopUses();
      clearTimeout(timer);
    };
  }, [cache, rows]);

  useEffect(() => {
    const context = canvas.current?.getContext('2d');
    if (!context || !canvas.current) {
      return;
    }
    const scale = devicePixelRatio;
    canvas.current.width = WIDE * cell * scale;
    canvas.current.height = (high * cell + 2 * BANK_GAP) * scale;
    context.setTransform(scale, 0, 0, scale, 0, 0);
    const style = getComputedStyle(canvas.current);
    const colour = (name: string): string => style.getPropertyValue(name);
    const now = performance.now();
    for (let entry = 0; entry < entries; entry++) {
      const { x, y } = cellOf(entry);
      const left = x * cell;
      const top = y * cell + Math.floor(entry / rows) * BANK_GAP;
      const address = content.current ? addressOfEntry(content.current, entry) : null;
      const flash = flashes.current.get(entry);
      const lit = flash !== undefined && now - flash.at < FLASH_MS;
      context.fillStyle = lit ? colour(flash.use.hit ? '--gold' : '--ink') : address === null ? colour('--film-raised') : address < 0 ? colour('--kernel') : colour('--program');
      context.fillRect(left, top, cell - 1, cell - 1);
      if (lit && !flash.use.hit) {
        context.strokeStyle = colour('--gold');
        context.lineWidth = 2;
        context.strokeRect(left + 2, top + 2, cell - 5, cell - 5);
      }
      if (entry === chosen) {
        context.strokeStyle = colour('--ink');
        context.lineWidth = 2;
        context.strokeRect(left, top, cell - 1, cell - 1);
      }
    }
  }, [version, cell, chosen, rows, entries, high]);

  const point = (event: PointerEvent): void => {
    const area = event.currentTarget.getBoundingClientRect();
    const x = Math.floor((event.clientX - area.left) / cell);
    const bankSize = bankHigh * cell + BANK_GAP;
    const bank = Math.floor((event.clientY - area.top) / bankSize);
    const y = Math.floor((event.clientY - area.top - bank * bankSize) / cell);
    if (x >= 0 && x < WIDE && bank >= 0 && bank < 3 && y >= 0 && y < bankHigh) {
      setChosen(bank * rows + y * WIDE + x);
    }
  };
  const press = (event: KeyboardEvent): void => {
    const step = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -WIDE, ArrowDown: WIDE }[event.key];
    if (step !== undefined) {
      event.preventDefault();
      setChosen((entry) => Math.max(0, Math.min(entries - 1, entry === null ? 0 : entry + step)));
    }
  };

  const total = stats?.total;
  const hits = total ? (cache === 0 ? total.icacheHits : total.dcacheHits) : 0;
  const misses = total ? (cache === 0 ? total.icacheMisses : total.dcacheMisses) : 0;
  let used = 0;
  for (let entry = 0; content.current && entry < entries; entry++) {
    used += addressOfEntry(content.current, entry) === null ? 0 : 1;
  }
  const address = chosen !== null && content.current ? addressOfEntry(content.current, chosen) : null;
  return (
    <section className="cache" aria-labelledby={`${id}-title`}>
      <h2 id={`${id}-title`}>{TITLES[cache]}</h2>
      <p className="view-hint">{enabled ? USES[cache] : 'Switched off. Every access goes to memory.'}</p>
      <dl className="cache-figures">
        <div data-tip={`${hits.toLocaleString('en')} hits and ${misses.toLocaleString('en')} misses since the last reset`}>
          <dt>Found in the cache</dt>
          <dd>{percent(hitRate(hits, misses))}</dd>
        </div>
        <div>
          <dt>Places in use</dt>
          <dd>
            {used.toLocaleString('en')} of {entries.toLocaleString('en')}
          </dd>
        </div>
      </dl>
      <div ref={box} className="cache-box">
        <canvas
          ref={canvas}
          style={{ width: WIDE * cell, height: high * cell + 2 * BANK_GAP }}
          role="img"
          tabIndex={0}
          aria-label={`Map of the ${TITLES[cache].toLowerCase()}, ${used} of ${entries} places in use. Arrow keys choose a place.`}
          aria-describedby={`${id}-place`}
          onPointerMove={point}
          onPointerDown={point}
          onKeyDown={press}
        />
      </div>
      <div id={`${id}-place`} className="cache-place" role="status">
        {chosen === null ? (
          <span className="view-hint">Point at a place to see what it holds.</span>
        ) : (
          <Place entry={chosen} rows={rows} address={address} value={content.current?.[chosen * 2 + 1] ?? 0} place={address === null ? '' : placeOfAddress(address, images, os, useMachine.getState().cpu?.registers.SP ?? 0)} />
        )}
      </div>
      <p className="cache-miss">{miss ? explainMiss(miss, rows) : 'No miss seen yet.'}</p>
    </section>
  );
}

function Place({ entry, rows, address, value, place }: { entry: number; rows: number; address: number | null; value: number; place: string }) {
  const where = `Bank ${Math.floor(entry / rows) - 1}, row ${(entry % rows) - (rows - 1) / 2}`;
  if (address === null) {
    return <span>{where}: empty</span>;
  }
  return (
    <>
      <span>
        {where} holds <strong className="value">{value}</strong> from address <strong className="value">{address}</strong>, {place}
      </span>
      <span data-tip={`The last trit chooses the bank, ${rows === LARGE_ROWS ? 'six' : 'five'} trits the row. The rest is stored beside the value as the tag, to tell which address it came from.`}>
        Tag, row and bank: <AddressTrits address={address} rows={rows} />
      </span>
    </>
  );
}

function AddressTrits({ address, rows }: { address: number; rows: number }) {
  const { tag, row, bank } = splitAddress(address, rows);
  return (
    <span className="address-trits">
      <TritText value={tag} width={8} />
      <TritText value={row} width={rowTrits(rows)} />
      <TritText value={bank} width={1} />
    </span>
  );
}
