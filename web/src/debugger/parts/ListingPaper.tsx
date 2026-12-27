import { memo, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import { classes } from '../../design';
import type { Breakpoint } from '../../net/protocol';
import type { Footprint } from '../model/changes';
import { assignLanes, type LanedJump } from '../model/lanes';
import { jumpsOf, rowAt, stopsOf, type Listing, type Row } from '../model/listing';
import { colourAssembly, isAssemblyFile, namesIn } from '../model/syntax';
import { times } from '../model/words';

export const ROW_HEIGHT = 20;
const LANES = 5;
const LANE_WIDTH = 7;
const OVERSCAN = 12;
/** Rows that stay visible above and below the current one when the paper has to move. */
const MARGIN = 4;

export interface ListingPaperProps {
  id: string;
  listing: Listing;
  /** Address of the instruction that runs next, or null when it should not be marked. */
  current: number | null;
  /** Address to bring into view. A new `visit` asks again for the same one. */
  reveal: { address: number; visit: number; always: boolean } | null;
  cursor: number;
  onCursor: (row: number) => void;
  onUserScroll: () => void;
  onToggle: (row: Row) => void;
  onCondition: (row: Row) => void;
  onFollow: (address: number) => void;
  /** The reader wants to see one execution in detail. */
  onExecution: (id: number) => void;
  onKey: (event: KeyboardEvent, row: Row | undefined) => void;
  breakpoints: readonly Breakpoint[];
  trail: ReadonlyMap<number, Footprint>;
  heat: ReadonlyMap<number, number>;
  trytes: boolean;
  /** The file of the C lines. */
  file: string | null;
  /** Says what a name in a line of C is worth now. Null while the machine runs. */
  onName: ((expression: string, line: number) => Promise<string>) | null;
}

export const addressOf = (row: Row | undefined): number | null =>
  row === undefined ? null : row.kind === 'code' ? row.code.address : row.address;

/** Continuous paper with pale bars. Only the rows in view exist in the document. */
export function ListingPaper(props: ListingPaperProps) {
  const { id, listing, current, reveal, cursor, breakpoints, trail, heat, trytes } = props;
  const box = useRef<HTMLDivElement>(null);
  const [view, setView] = useState({ top: 0, height: 600 });
  const { rows } = listing;

  useLayoutEffect(() => {
    const element = box.current;
    if (!element) {
      return undefined;
    }
    const measure = (): void => setView({ top: element.scrollTop, height: element.clientHeight });
    const observer = new ResizeObserver(measure);
    observer.observe(element);
    measure();
    return () => observer.disconnect();
  }, []);

  const bring = (row: number, always: boolean): void => {
    const element = box.current;
    if (!element || row < 0) {
      return;
    }
    const top = row * ROW_HEIGHT;
    const margin = Math.min(MARGIN * ROW_HEIGHT, element.clientHeight / 4);
    const visible = top >= element.scrollTop + margin && top + ROW_HEIGHT <= element.scrollTop + element.clientHeight - margin;
    if (always || !visible) {
      element.scrollTop = Math.max(0, top - element.clientHeight * 0.35);
      setView({ top: element.scrollTop, height: element.clientHeight });
    }
  };
  // Before painting, so that a new paper never shows its first page for a moment.
  useLayoutEffect(() => {
    if (reveal) {
      bring(rowAt(listing, reveal.address), reveal.always);
    }
  }, [listing, reveal]);

  // A new paper may be shorter than the place the old one was scrolled to.
  const first = Math.max(0, Math.min(Math.floor(view.top / ROW_HEIGHT) - OVERSCAN, rows.length - 1));
  const last = Math.min(rows.length - 1, Math.ceil((view.top + view.height) / ROW_HEIGHT) + OVERSCAN);

  const jumps = useMemo(() => jumpsOf(listing), [listing]);
  const arrows = useMemo(
    () => assignLanes(jumps, { first: Math.floor(view.top / ROW_HEIGHT), last: Math.floor((view.top + view.height) / ROW_HEIGHT) }, LANES),
    [jumps, view],
  );
  const currentRow = current === null ? -1 : rowAt(listing, current);
  const warm = useMemo(() => rowHeat(listing, heat), [listing, heat]);
  const stops = useMemo(() => stopsOf(listing, breakpoints), [listing, breakpoints]);
  const lit = currentRow >= 0 && currentRow === cursor ? currentRow : cursor;

  const press = (event: KeyboardEvent<HTMLDivElement>): void => {
    const page = Math.max(1, Math.floor(view.height / ROW_HEIGHT) - 2);
    const next = {
      ArrowDown: cursor + 1,
      ArrowUp: cursor - 1,
      PageDown: cursor + page,
      PageUp: cursor - page,
      Home: 0,
      End: rows.length - 1,
    }[event.key];
    if (next !== undefined && !event.ctrlKey && !event.altKey) {
      event.preventDefault();
      const row = Math.max(0, Math.min(rows.length - 1, next));
      props.onUserScroll();
      props.onCursor(row);
      bring(row, false);
    } else {
      props.onKey(event, rows[cursor]);
    }
  };

  // The handlers change with every render; rows must not.
  const handlers = useRef(props);
  handlers.current = props;
  const act = useMemo<RowActions>(
    () => ({
      cursor: (row) => handlers.current.onCursor(row),
      toggle: (row) => handlers.current.onToggle(row),
      condition: (row) => handlers.current.onCondition(row),
      follow: (address) => handlers.current.onFollow(address),
      execution: (id) => handlers.current.onExecution(id),
      name: async (expression, line) => (await handlers.current.onName?.(expression, line)) ?? '',
    }),
    [],
  );

  const hasNames = props.onName !== null && props.file !== null && !isAssemblyFile(props.file);
  const shown: ReactNode[] = [];
  for (let i = first; i <= last; i++) {
    const row = rows[i];
    const here = i === currentRow;
    // Under C with assembly the line of the running instruction is marked too, more quietly.
    const owner = row.kind === 'source' && currentRow > i && currentRow < nextSource(rows, i);
    shown.push(
      <PaperRow
        key={i}
        id={`${id}-${i}`}
        index={i}
        row={row}
        mark={here ? 'here' : owner ? 'owner' : null}
        cursor={i === cursor}
        stop={stops.get(i)}
        footprint={row.kind === 'code' ? trail.get(row.code.address) : undefined}
        heat={warm.get(i) ?? 0}
        trytes={trytes}
        names={hasNames}
        act={act}
      />,
    );
  }
  return (
    <div
      ref={box}
      className={classes('paper', 'code', jumps.length > 0 && 'paper-jumps')}
      role="listbox"
      aria-label="Listing"
      aria-activedescendant={cursor >= first && cursor <= last ? `${id}-${cursor}` : undefined}
      tabIndex={0}
      onScroll={(event) => setView({ top: event.currentTarget.scrollTop, height: event.currentTarget.clientHeight })}
      onWheel={props.onUserScroll}
      onPointerDown={(event) => {
        if (event.target === event.currentTarget) {
          // The scroll bar.
          props.onUserScroll();
        }
      }}
      onKeyDown={press}
    >
      <div className="paper-sheet" style={{ height: rows.length * ROW_HEIGHT }}>
        {jumps.length > 0 && <Arrows arrows={arrows} lit={lit} here={currentRow} view={{ first, last }} />}
        <div className="paper-rows" style={{ transform: `translateY(${first * ROW_HEIGHT}px)` }}>
          {shown}
        </div>
      </div>
    </div>
  );
}

function nextSource(rows: readonly Row[], from: number): number {
  let i = from + 1;
  while (i < rows.length && rows[i].kind !== 'source') {
    i++;
  }
  return i;
}

/** Share of the hottest row, on a logarithmic scale, because inner loops run thousands of times more often. */
function rowHeat(listing: Listing, heat: ReadonlyMap<number, number>): Map<number, number> {
  const rows = new Map<number, number>();
  let most = 0;
  for (const [address, count] of heat) {
    const row = rowAt(listing, address);
    if (row >= 0) {
      const sum = (rows.get(row) ?? 0) + count;
      rows.set(row, sum);
      most = Math.max(most, sum);
    }
  }
  for (const [row, count] of rows) {
    rows.set(row, Math.log1p(count) / Math.log1p(most));
  }
  return rows;
}

interface RowActions {
  cursor: (row: number) => void;
  toggle: (row: Row) => void;
  condition: (row: Row) => void;
  follow: (address: number) => void;
  execution: (id: number) => void;
  name: (expression: string, line: number) => Promise<string>;
}

interface PaperRowProps {
  id: string;
  index: number;
  row: Row;
  mark: 'here' | 'owner' | null;
  cursor: boolean;
  stop: Breakpoint | undefined;
  footprint: Footprint | undefined;
  heat: number;
  trytes: boolean;
  /** Names in C answer the mouse. */
  names: boolean;
  act: RowActions;
}

const PaperRow = memo(function PaperRow({ id, index, row, mark, cursor, stop, footprint, heat, trytes, names, act }: PaperRowProps) {
  const canStop = row.kind === 'code' || (row.kind === 'source' && row.address !== null);
  return (
    <div
      id={id}
      role="option"
      aria-selected={cursor}
      className={classes('row', `row-${row.kind}`, mark && `row-${mark}`, cursor && 'row-cursor', row.kind === 'code' && row.apart && 'row-apart')}
      onPointerDown={() => act.cursor(index)}
      onContextMenu={(event) => {
        if (canStop) {
          event.preventDefault();
          act.condition(row);
        }
      }}
      onDoubleClick={() => row.kind === 'code' && row.code.target !== null && act.follow(row.code.target)}
    >
      <span className="row-heat">{heat > 0 && <span style={{ height: `${Math.round(heat * 100)}%`, opacity: 0.25 + heat * 0.75 }} />}</span>
      <span
        className={classes('row-hole', canStop && 'row-hole-free', stop && 'row-stop', stop && !stop.enabled && 'row-stop-off', stop?.error && 'row-stop-wrong')}
        onClick={() => canStop && act.toggle(row)}
        data-tip={
          stop
            ? `Breakpoint${stop.condition ? ` if ${stop.condition}` : ''}, stopped here ${times(stop.hits)}\nClick removes it, right click changes it`
            : undefined
        }
      >
        {stop && <span className="only-spoken">Breakpoint. </span>}
        {stop?.condition ? '?' : ''}
      </span>
      <span className="row-lanes" />
      <span className="row-number">{row.kind === 'source' ? row.line : row.kind === 'label' ? '' : addressOf(row)}</span>
      {trytes && <span className="row-trytes">{row.kind === 'code' ? row.code.trytes.join(' ') : ''}</span>}
      <span className="row-text">
        <RowText row={row} names={names} act={act} />
      </span>
      {footprint && footprint.text && (
        <span className={classes('row-change', footprint.age === 0 && 'row-change-now')} style={{ opacity: Math.max(0.35, 1 - footprint.age * 0.12) }} onClick={() => act.execution(footprint.id)}>
          {footprint.text}
        </span>
      )}
    </div>
  );
});

function RowText({ row, names, act }: { row: Row; names: boolean; act: RowActions }) {
  switch (row.kind) {
    case 'source':
      return row.spans.map((span, i) =>
        span.kind === 'plain' ? (
          names ? (
            namesIn(span.text).map((part, k) => (part.expression === null ? part.text : <Name key={`${i} ${k}`} text={part.text} ask={() => act.name(part.expression!, row.line)} />))
          ) : (
            span.text
          )
        ) : (
          <span key={i} className={`c-${span.kind}`}>
            {span.text}
          </span>
        ),
      );
    case 'label':
      return `${row.name}:`;
    case 'empty':
      return `${row.count.toLocaleString('en')} empty trytes`;
    case 'code': {
      const { name, operands } = colourAssembly(row.code.text);
      const { target } = row.code;
      return (
        <>
          <span className="asm-name">{name}</span>
          {target === null ? (
            <span>{operands}</span>
          ) : (
            <span className="asm-target" data-tip={`Go to ${target}`} onClick={() => act.follow(target)}>
              {operands}
            </span>
          )}
        </>
      );
    }
  }
}

/** A name in C. Its value is asked for when the mouse comes, and is there before the tip opens. */
function Name({ text, ask }: { text: string; ask: () => Promise<string> }) {
  const [tip, setTip] = useState('');
  const visit = useRef(0);
  const enter = (): void => {
    const mine = ++visit.current;
    setTip('');
    ask().then(
      (next) => mine === visit.current && setTip(next),
      () => undefined,
    );
  };
  return (
    <span className="c-name" data-tip={tip} onPointerEnter={enter}>
      {text}
    </span>
  );
}

/** Where the branches lead. The one of the marked line is gold. */
function Arrows({ arrows, lit, here, view }: { arrows: LanedJump[]; lit: number; here: number; view: { first: number; last: number } }) {
  const width = LANES * LANE_WIDTH + 8;
  const top = view.first * ROW_HEIGHT;
  const height = (view.last - view.first + 1) * ROW_HEIGHT;
  const y = (row: number): number => (Math.max(view.first - 1, Math.min(view.last + 1, row)) - view.first + 0.5) * ROW_HEIGHT;
  return (
    <svg className="paper-arrows" width={width} height={height} style={{ top }} aria-hidden>
      {arrows.map((arrow) => {
        const x = width - 8 - arrow.lane * LANE_WIDTH - 4;
        const strong = arrow.from === lit || arrow.from === here;
        const end = y(arrow.to);
        return (
          <g key={`${arrow.from}-${arrow.to}`} className={strong ? 'arrow arrow-lit' : 'arrow'}>
            <path d={`M${width - 2} ${y(arrow.from)}H${x}V${end}H${width - 3}`} />
            {arrow.to >= view.first && arrow.to <= view.last && <path className="arrow-head" d={`M${width - 7} ${end - 3.5}L${width - 1} ${end}L${width - 7} ${end + 3.5}Z`} />}
          </g>
        );
      })}
    </svg>
  );
}
