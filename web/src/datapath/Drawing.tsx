import { createContext, memo, use, useLayoutEffect, useMemo, useRef, useState, type FocusEvent, type KeyboardEvent, type MouseEvent, type PointerEvent, type ReactNode } from 'react';
import { useNavigation } from '../app/navigation';
import { useImages } from '../debugger/programs';
import { useSettings } from '../app/settings';
import { begun, classes, fitted as fit, held as keep, resized, ScrollBars, showing, turned, zoomed as closer, ZoomKeys, type Box, type ScrollPane, type Size } from '../design';
import { Card } from './Card';
import { BAR_WIDTH, BARS, BLOCKS, COLUMNS, multiplierState, SELECTORS, SHEET, signalOf, usesAlu, WIRES, type Point, type Selector, type Wire } from './model/drawing';
import { linesIn, OPERATIONS, operationWord, type LineState } from './model/control';
import { factsOf, spoken, type Spot } from './model/facts';
import { fateOf } from './model/flow';
import { constantsOf, contentOf, field, lowTryte, num, occupied, on, rdOf, registerName, shown, STAGE_TITLES, textIn, trit, type Moment, type Stage, type Write } from './model/moment';
import { namesShown, type Name } from './model/names';
import { drawnLines, lineAt, middleOf, nextLine } from './model/pick';
import { controlText, hazardText } from './model/sentences';
import type { Places, Signal } from './model/signals';

interface Props {
  now: Moment;
  before: Moment | null;
  places: Places;
  cpu: string;
  /** Colour of the instruction in each stage, 0 to 4, or null for an empty one. */
  colours: readonly (number | null)[];
  write: Write;
}

/** How much larger than the whole sheet the drawing gets. */
const MOST = 6;
/** Pixels per unit below which small print is left out and the rest is written larger. */
const SMALL = 0.72;
/** Pixels per unit below which even that is too small. The drawing then begins at its left, and the scroll bars lead to the rest. */
const LEAST = 0.6;

const path = (points: readonly Point[]): string => points.map(([x, y], i) => `${i === 0 ? 'M' : 'L'}${x} ${y}`).join('');

function openPart(cpu: string, part: string): void {
  useNavigation.getState().showCircuit(`${cpu}/${part}`, true);
}

/** Shows the wire inside the module that holds it. */
function openNet(cpu: string, places: Places, signal: Signal): void {
  const found = places.get(signal);
  if (found) {
    const module = found.module === '' ? cpu : `${cpu}/${found.module}`;
    useNavigation.getState().showCircuit(module, true, found.net);
  }
}

const pressed = (act: () => void) => ({
  role: 'button',
  tabIndex: 0,
  onClick: act,
  onKeyDown: (event: KeyboardEvent) => {
    if (event.key === 'Enter' || event.key === ' ') {
      event.preventDefault();
      act();
    }
  },
});

const PARTS: ReadonlyMap<string, Wire> = new Map(WIRES.map((wire) => [wire.id, wire]));
const keyOf = (spot: Spot): string => `${spot.kind}:${spot.id}`;
/** Marks an element as something with a card. */
const spotted = (spot: Spot) => ({ 'data-spot': keyOf(spot) });
function spotOf(target: EventTarget): Spot | null {
  const key = target instanceof Element ? target.closest('[data-spot]')?.getAttribute('data-spot') : null;
  return key ? { kind: key.slice(0, key.indexOf(':')) as Spot['kind'], id: key.slice(key.indexOf(':') + 1) } : null;
}

const signClass = (level: string): string => (level === '+' ? 'level-plus' : level === '-' ? 'level-minus' : 'level-zero');
/** A minus sign that is as wide as a plus. */
const sign = (level: string): string => level.replaceAll('-', '−');

export const Drawing = memo(function Drawing({ now, before, places, cpu, colours, write }: Props) {
  const [pane, setPane] = useState<Size>(SHEET);
  /** Null until somebody moves the drawing. */
  const [chosen, setView] = useState<Box | null>(null);
  const begin = begun(pane, SHEET, LEAST);
  const view = chosen ?? begin;
  const wheelDoes = useSettings((settings) => settings.wheel);
  const latest = useRef({ pane, wheelDoes });
  latest.current = { pane, wheelDoes };
  const svg = useRef<SVGSVGElement>(null);
  const drag = useRef<{ x: number; y: number; view: Box; moved: boolean } | null>(null);
  const near = pane.width / view.width;
  const small = near < SMALL;
  const zoomed = view.width < fit(pane, SHEET).width * 0.999;
  /** Changes the window; before the first move that is the one the drawing began with. */
  const change = (to: (old: Box, size: Size) => Box): void =>
    setView((old) => {
      const { pane: size } = latest.current;
      return to(old ?? begun(size, SHEET, LEAST), size);
    });
  const zoom = (factor: number, at?: { x: number; y: number }): void =>
    change((old, size) => closer(old, factor, at ?? { x: old.x + old.width / 2, y: old.y + old.height / 2 }, size, SHEET, MOST));
  const scrolled = useMemo<ScrollPane>(() => ({ seen: () => view, all: () => ({ x: 0, y: 0, ...SHEET }), to: (x, y) => setView(keep({ ...view, x, y }, SHEET)) }), [view]);
  const wheel = (element: SVGSVGElement | null): (() => void) | undefined => {
    svg.current = element;
    if (!element) {
      return undefined;
    }
    // React listens passively, and then the page would scroll as well.
    const turn = (event: WheelEvent): void => {
      event.preventDefault();
      const matrix = element.getScreenCTM();
      const way = turned(event, latest.current.wheelDoes, element.clientHeight);
      if (matrix && 'zoom' in way) {
        zoom(Math.exp(way.zoom), new DOMPoint(event.clientX, event.clientY).matrixTransform(matrix.inverse()));
      } else if ('x' in way) {
        change((old, size) => {
          const units = old.width / size.width;
          return keep({ ...old, x: old.x + way.x * units, y: old.y + way.y * units }, SHEET);
        });
      }
    };
    element.addEventListener('wheel', turn, { passive: false });
    return () => element.removeEventListener('wheel', turn);
  };
  const images = useImages();
  const pointed = useRef({ x: 0, y: 0 });
  const follow = useRef<(() => void) | null>(null);
  const [held, setHeld] = useState<{ spot: Spot; key: boolean } | null>(null);
  /** The one line that Tab reaches; arrow keys go on from there. */
  const [stop, setStop] = useState(WIRES[0]!.id);
  const point = (event: { clientX: number; clientY: number }): DOMPoint => new DOMPoint(event.clientX, event.clientY).matrixTransform(svg.current!.getScreenCTM()!.inverse());
  /** What is under the pointer. Where lines run together, the used one. */
  const under = (event: PointerEvent | MouseEvent): Spot | null => {
    const spot = spotOf(event.target);
    if (spot?.kind !== 'line') {
      return spot;
    }
    const { x, y } = point(event);
    return { kind: 'line', id: lineAt(now, x, y, held?.spot.kind === 'line' ? held.spot.id : null) ?? spot.id };
  };
  const look = (event: PointerEvent): void => {
    pointed.current = { x: event.clientX, y: event.clientY };
    const spot = drag.current?.moved ? null : under(event);
    if (!spot || !held || held.key || keyOf(spot) !== keyOf(held.spot)) {
      setHeld((old) => (spot ? { spot, key: false } : old?.key ? old : null));
    }
    follow.current?.();
  };
  const open = (spot: Spot): void => {
    const wire = PARTS.get(spot.id);
    const signal = spot.kind === 'line' && wire ? signalOf(wire.signal, now) : spot.kind === 'control' ? (factsOf(spot, scene)?.own as Signal | undefined) : undefined;
    if (signal) {
      openNet(cpu, places, signal);
    }
  };
  const focused = (event: FocusEvent): void => {
    const spot = spotOf(event.target);
    if (spot && event.target.matches(':focus-visible')) {
      setHeld({ spot, key: true });
    }
    if (spot?.kind === 'line') {
      setStop(spot.id);
      if (event.target.matches(':focus-visible')) {
        change((old) => showing(old, middleOf(PARTS.get(spot.id)!), SHEET));
      }
    }
  };
  const key = (event: KeyboardEvent): void => {
    const spot = spotOf(event.target);
    if (event.key === 'Escape' && held) {
      event.stopPropagation();
      setHeld(null);
      (event.target as SVGElement).blur();
    } else if (!event.ctrlKey && !event.metaKey && ['+', '=', '-', '0'].includes(event.key)) {
      event.preventDefault();
      if (event.key === '0') {
        change((_, size) => fit(size, SHEET));
      } else {
        zoom(event.key === '-' ? 0.8 : 1.25);
      }
    } else if (spot?.kind === 'line') {
      const next = nextLine(now, spot.id, event.key);
      if (next !== null) {
        event.preventDefault();
        svg.current!.querySelector<SVGElement>(`.dp-reaches [data-spot="line:${next}"]`)?.focus({ preventScroll: true });
      }
    }
  };
  const move = (event: PointerEvent): void => {
    const from = drag.current;
    if (from) {
      const dx = event.clientX - from.x;
      const dy = event.clientY - from.y;
      if (!from.moved && Math.hypot(dx, dy) > 4) {
        from.moved = true;
        svg.current!.setPointerCapture(event.pointerId);
      }
      if (from.moved) {
        setView(keep({ ...from.view, x: from.view.x - dx / near, y: from.view.y - dy / near }, SHEET));
      }
    }
  };

  const tint = (stage: Stage): string | false => colours[stage] !== null && `kind-${colours[stage]}`;
  const show = (signal: Signal, width?: number): string => shown(now, signal, write, width);
  const old = (signal: Signal, width?: number): string | null =>
    before && before.levels[signal] !== now.levels[signal] ? shown(before, signal, write, width) : null;
  const scene = useMemo(() => ({ now, before, write, images }), [now, before, write, images]);
  /** The card of everything that can have the focus, as text. */
  const said = useMemo(() => {
    const spots: Spot[] = [...WIRES.map((wire): Spot => ({ kind: 'line', id: wire.id })), ...SELECTORS.map((selector): Spot => ({ kind: 'selector', id: selector.id })), ...BARS.map((bar): Spot => ({ kind: 'bar', id: bar.part })), ...BLOCKS.map((block): Spot => ({ kind: 'block', id: block.id }))];
    return new Map(spots.map((spot) => [keyOf(spot), spoken(factsOf(spot, scene)!)]));
  }, [scene]);
  const say = (spot: Spot): string => said.get(keyOf(spot)) ?? '';
  const context: Context = { now, before, cpu, places, tint, show, old, small, write, say };
  const lines = drawnLines(now);
  const quiet = lines.filter((wire) => !wire.used(now));
  const strong = lines.filter((wire) => wire.used(now));
  useLayoutEffect(() => {
    const element = svg.current!;
    const observer = new ResizeObserver(() => {
      const before = latest.current.pane;
      const after = { width: Math.max(1, element.clientWidth), height: Math.max(1, element.clientHeight) };
      latest.current.pane = after;
      setPane(after);
      setView((old) => old && resized(old, before, after, SHEET));
    });
    observer.observe(element);
    return () => observer.disconnect();
  }, []);
  const names = useMemo(() => namesShown(now, near, write, small), [now, near, write, small]);
  const facts = held && factsOf(held.spot, scene);
  // The whole net lights up, not only the piece under the pointer.
  const mark = held?.spot.kind === 'line' ? PARTS.get(held.spot.id) : undefined;
  const net = mark && places.get(signalOf(mark.signal, now));
  const lit = (wire: Wire): boolean => {
    const own = net && places.get(signalOf(wire.signal, now));
    return own !== undefined && own.net === net!.net && own.module === net!.module;
  };
  /** Pieces that the card must leave visible, in pixels of the window. */
  const pieces = (): [number, number, number, number][] => {
    const matrix = svg.current!.getScreenCTM()!;
    if (mark) {
      return lines.filter(lit).flatMap((wire) => {
        const at = wire.points.map(([x, y]) => new DOMPoint(x, y).matrixTransform(matrix));
        return at.slice(1).map((to, i): [number, number, number, number] => [at[i]!.x, at[i]!.y, to.x, to.y]);
      });
    }
    const box = held && svg.current!.querySelector(`[data-spot="${keyOf(held.spot)}"]`)?.getBoundingClientRect();
    return box ? [[box.left, box.top, box.right, box.top], [box.right, box.top, box.right, box.bottom], [box.left, box.bottom, box.right, box.bottom], [box.left, box.top, box.left, box.bottom]] : [];
  };
  const place = (): { x: number; y: number } | null => {
    if (!held?.key) {
      return pointed.current;
    }
    if (mark) {
      const [x, y] = middleOf(mark);
      return new DOMPoint(x, y).matrixTransform(svg.current!.getScreenCTM()!);
    }
    const box = svg.current!.querySelector(`[data-spot="${keyOf(held.spot)}"]`)?.getBoundingClientRect();
    return box ? { x: box.right, y: box.bottom } : null;
  };
  const first = lines.some((wire) => wire.id === stop) ? stop : lines[0]!.id;

  return (
    <div className="datapath-sheet">
      <svg
        ref={wheel}
        className={classes('datapath-drawing', small && 'datapath-small', zoomed && 'datapath-zoomed')}
        viewBox={`${view.x} ${view.y} ${view.width} ${view.height}`}
        aria-label="The processor, block by block"
        onPointerDown={(event) => (drag.current = { x: event.clientX, y: event.clientY, view, moved: false })}
        onPointerMove={(event) => {
          move(event);
          look(event);
        }}
        onPointerUp={() => setTimeout(() => (drag.current = null))}
        onPointerLeave={() => {
          if (!drag.current?.moved) {
            drag.current = null;
          }
          setHeld((old) => (old?.key ? old : null));
        }}
        onFocus={focused}
        onBlur={() => setHeld((old) => (old?.key ? null : old))}
        onKeyDown={key}
        onClick={(event) => {
          const spot = spotOf(event.target);
          if (spot?.kind === 'control') {
            open(spot);
          }
        }}
        onClickCapture={(event) => drag.current?.moved && event.stopPropagation()}
      >
        <Small value={small}>
        <defs>
          <marker id="dp-arrow" viewBox="0 0 8 8" refX="7" refY="4" markerWidth="9" markerHeight="9" markerUnits="userSpaceOnUse" orient="auto">
            <path d="M0 0.8L8 4L0 7.2Z" fill="context-stroke" />
          </marker>
        </defs>
        {COLUMNS.map((column, i) => (
          <Head key={STAGE_TITLES[i]} stage={i as Stage} column={column} {...context} />
        ))}
        <g className="dp-quiet">{quiet.map((wire) => <WireLine key={wire.id} wire={wire} lit={lit(wire)} tint={tint} />)}</g>
        {BARS.map((bar) => (
          <Bar key={bar.part} bar={bar} {...context} />
        ))}
        <Blocks {...context} />
        <g>{strong.map((wire) => <WireLine key={wire.id} wire={wire} strong lit={lit(wire)} tint={tint} />)}</g>
        {/* What pointer and keys take hold of. It stays when a line begins or ends to be used, and so does the focus. */}
        <g className="dp-reaches" role="group" aria-label="Lines of the data path. Arrow keys go from one to the next, Enter shows it in the circuit">
          {lines.map((wire) => (
            <g key={wire.id} {...spotted({ kind: 'line', id: wire.id })} {...pressed(() => open({ kind: 'line', id: wire.id }))} onClick={(event) => open(under(event)!)} tabIndex={wire.id === first ? 0 : -1} aria-label={say({ kind: 'line', id: wire.id })}>
              <path d={path(wire.points)} className="dp-reach" />
            </g>
          ))}
        </g>
        {SELECTORS.map((selector) => (
          <Trapezoid key={selector.id} selector={selector} {...context} />
        ))}
        <g aria-hidden="true">
          {names.map((name) => (
            <NameTag key={`${name.wire.id} ${name.x} ${name.y}`} name={name} used={name.wire.used(now)} was={old(signalOf(name.wire.signal, now))} tint={tint} small={small} onClick={(event) => open(under(event)!)} />
          ))}
        </g>
        {([2, 3, 4] as Stage[]).map((stage) => (
          <ControlBand key={stage} stage={stage} {...context} />
        ))}
        </Small>
      </svg>
      {facts && <Card key={keyOf(held!.spot)} facts={facts} at={place} lines={pieces} follow={follow} />}
      <ScrollBars pane={scrolled} label="Processor" />
      <ZoomKeys onZoom={zoom} onWhole={() => setView(fit(pane, SHEET))} whole="Whole drawing" />
    </div>
  );
});

interface Context {
  now: Moment;
  before: Moment | null;
  cpu: string;
  places: Places;
  tint: (stage: Stage) => string | false;
  show: (signal: Signal, width?: number) => string;
  /** The value before the last step, or null when it has not changed. */
  old: (signal: Signal, width?: number) => string | null;
  small: boolean;
  write: Write;
  /** The card of something as sentences. */
  say: (spot: Spot) => string;
}

const FATES = { moves: 'moves on', stays: 'waits', dropped: 'thrown away', replaced: 'interrupted', trapped: 'ends here', done: 'finished' } as const;

function Head({ stage, column, now, tint, small }: Context & { stage: Stage; column: { x: number; width: number } }) {
  const fate = fateOf(now, stage);
  const here = occupied(now, stage);
  const text = textIn(now, stage);
  const word = stage === 0 && !here ? (fate === 'dropped' ? 'changes its way' : on(now, 'core/fetch.READ') ? 'waits' : 'rests') : fate ? FATES[fate] : 'empty';
  const middle = column.x + column.width / 2;
  return (
    <g className={classes('dp-head', tint(stage), !here && 'dp-empty')} data-tip={`${STAGE_TITLES[stage]}: ${here ? text || 'an instruction' : 'no instruction'}, ${word}`}>
      <rect className="dp-column" x={column.x} y={46} width={column.width} height={464} />
      <rect className="dp-head-ground" x={column.x} y={2} width={column.width} height={44} />
      <text x={column.x + 8} y={small ? 16 : 18} className="dp-head-title">{STAGE_TITLES[stage]}</text>
      <text x={column.x + column.width - 8} y={18} textAnchor="end" className="dp-head-fate">{word}</text>
      <text x={middle} y={small ? 40 : 38} textAnchor="middle" className="dp-head-text" {...fitted(text || '–', column.width - 12, small ? 13.3 : 9.6)}>{text || '–'}</text>
    </g>
  );
}

/** Long texts are set closer instead of running out of their box. */
const fitted = (text: string, width: number, each: number): { textLength?: number; lengthAdjust?: 'spacingAndGlyphs' } =>
  text.length * each > width ? { textLength: Math.max(width, 1), lengthAdjust: 'spacingAndGlyphs' } : {};

function Bar({ bar, now, cpu, tint, say }: Context & { bar: (typeof BARS)[number] }) {
  const load = on(now, bar.reads === 1 ? 'core/control.LOAD_DECODE' : bar.reads === 2 ? 'core/control.MOVE_EXECUTE' : 'core/control.MOVE_MEMORY');
  const spot: Spot = { kind: 'bar', id: bar.part };
  return (
    <g className={classes('dp-bar', tint(bar.reads), !load && 'dp-bar-holds')} {...spotted(spot)} aria-label={say(spot)} {...pressed(() => openPart(cpu, bar.part))}>
      <rect x={bar.x} y={52} width={BAR_WIDTH} height={88} />
      <rect x={bar.x} y={186} width={BAR_WIDTH} height={324} />
      {/* The mark of a clocked part. */}
      <path d={`M${bar.x + 4} 510L${bar.x + 10} 501L${bar.x + 16} 510`} className="dp-clock" />
    </g>
  );
}

function WireLine({ wire, strong, lit, tint }: Pick<Context, 'tint'> & { wire: Wire; strong?: boolean; lit: boolean }) {
  return (
    <g className={classes('dp-wire', strong && 'dp-strong', strong && tint(wire.stage), lit && 'dp-lit')}>
      <path d={path(wire.points)} className="dp-line" markerEnd={strong ? 'url(#dp-arrow)' : undefined} />
    </g>
  );
}

/** The name of a line, and its value while it is used. */
function NameTag({ name, used, was, tint, small, onClick }: Pick<Context, 'tint' | 'small'> & { name: Name; used: boolean; was: string | null; onClick: (event: MouseEvent) => void }) {
  const { x, y, text, size, turned, value, valueX, valueWidth, wire } = name;
  const spot = { ...spotted({ kind: 'line', id: wire.id }), onClick };
  if (value === undefined) {
    return (
      <text x={x} y={y} className={classes('dp-label', used && 'dp-label-used')} style={{ fontSize: size }} transform={turned ? `rotate(-90 ${x} ${y})` : undefined} {...spot}>
        {text}
      </text>
    );
  }
  return (
    <g className={classes('dp-tag', tint(wire.stage))} {...spot}>
      {was !== null && <line key={value} className="dp-changed" x1={valueX} x2={valueX + valueWidth} y1={y + 4} y2={y + 4} />}
      {text !== '' && <text x={x} y={y} className="dp-note">{text}</text>}
      <text x={valueX} y={y} className="dp-value" {...fitted(value, valueWidth + 0.1, small ? 12.1 : 8.2)}>{value}</text>
    </g>
  );
}

const Small = createContext(false);

/** Plain words in a block. They are set closer when they would leave it. */
function Words({ x, y, room, soft, middle, children }: { x: number; y: number; room: number; soft?: boolean; middle?: boolean; children: string }) {
  return (
    <text x={x} y={y} textAnchor={middle ? 'middle' : undefined} className={classes('dp-line-text', soft && 'dp-soft')} {...fitted(children, room, use(Small) ? 9.6 : 6.7)}>
      {children}
    </text>
  );
}

/** A value, with a gold line under it when the last step changed it. */
function Value({ x, y, text, was, name, big, middle, room }: { x: number; y: number; text: string; was: string | null; name?: string; big?: boolean; middle?: boolean; room?: number }) {
  const each = use(Small) ? (big ? 14.5 : 12.1) : big ? 11.2 : 8.2;
  const shift = name ? name.length * 6.4 + 6 : 0;
  const length = Math.min(text.length * each, room ?? Infinity);
  const left = middle ? x - length / 2 : x + shift;
  return (
    <>
      {was !== null && <line key={text} className="dp-changed" x1={left} x2={left + length} y1={y + 4} y2={y + 4} />}
      {name && <text x={x} y={y} className="dp-note">{name}</text>}
      <text x={middle ? x : left} y={y} textAnchor={middle ? 'middle' : undefined} className={classes('dp-value', big && 'dp-big')} {...(room ? fitted(text, room, each) : {})}>
        {text}
      </text>
    </>
  );
}

function Trapezoid({ selector, now, cpu, tint, say }: Context & { selector: Selector }) {
  const used = selector.used(now);
  const chosen = selector.inputs.find((input) => input.chosen(now))!;
  const { select } = selector;
  const spot: Spot = { kind: 'selector', id: selector.id };
  const [ix, iy] = chosen.at;
  const [ox, oy] = selector.out;
  const down = selector.id === 'pc';
  const through = down ? `M${ix} ${iy}L${ix} ${iy + 4}L${ox} ${oy - 4}L${ox} ${oy}` : `M${ix} ${iy}L${ix + 4} ${iy}L${ox - 4} ${oy}L${ox} ${oy}`;
  return (
    <g className={classes('dp-selector', used && 'dp-used', used && tint(selector.stage))} {...spotted(spot)} aria-label={say(spot)} {...pressed(() => openPart(cpu, selector.part))}>
      <path d={`${path(selector.shape)}Z`} className="dp-shape" />
      <path d={through} className="dp-through" />
      {down && selector.inputs.map((input) => (
        <text key={input.name} x={input.at[0]} y={191} textAnchor="middle" className={classes('dp-port', input === chosen && 'dp-port-chosen')}>{input.name}</text>
      ))}
      {select && (
        <text x={select.x} y={select.y} textAnchor="middle" className={classes('dp-select', signClass(now.levels[select.signal]))}>{sign(now.levels[select.signal])}</text>
      )}
    </g>
  );
}

const PLANS = new Map(BLOCKS.map((plan) => [plan.id, plan]));

/** What pointer, keys and screen readers get from a block: a card, and a click that opens it in the explorer. */
function useBlock(id: string, { now, cpu, tint, say }: Pick<Context, 'now' | 'cpu' | 'tint' | 'say'>) {
  const plan = PLANS.get(id)!;
  const spot: Spot = { kind: 'block', id };
  const used = plan.used(now);
  const stage = typeof plan.stage === 'function' ? plan.stage(now) : plan.stage;
  const part = typeof plan.part === 'function' ? plan.part(now) : plan.part;
  return { plan, props: { className: classes('dp-block', used && 'dp-used', used && tint(stage)), ...spotted(spot), 'aria-label': say(spot), ...pressed(() => openPart(cpu, part)) } };
}

/** A block of the drawing. */
function Block({ id, title, children, ...share }: Pick<Context, 'now' | 'cpu' | 'tint' | 'say'> & { id: string; title?: string; children?: ReactNode }) {
  const { plan, props } = useBlock(id, share);
  return (
    <g {...props}>
      <rect className="dp-shape" x={plan.x} y={plan.y} width={plan.width} height={plan.height} />
      {title && <text x={plan.x + 8} y={plan.y + 15} className="dp-title">{title}</text>}
      {children}
    </g>
  );
}

function Blocks(context: Context) {
  const { now, cpu, tint, say, show, old, small, write } = context;
  const share = { now, cpu, tint, say };
  const adder = useBlock('adder', share);
  const unit = useBlock('alu', share);
  const is = (signal: Signal): boolean => on(now, signal);
  const reading = is('core/fetch.READ');
  const forms = (num(now, 'core/fetch/adder.B') ?? 0) + (num(now, 'core/fetch/adder.CIN') ?? 0);
  const alu = usesAlu(now);
  const operation = OPERATIONS[num(now, 'core/decodeExecute.ALU_OP') ?? 0];
  const multiplier = multiplierState(now);
  const multiplying = multiplier !== 'rests';
  const access = trit(now, 'core/executeMemory.ACCESS');
  const jump = is('core/execute.LIVE') && (is('core/decodeExecute.JUMP') || is('core/decodeExecute.DJNZ') || is('core/decodeExecute.BR3'));
  const trap = occupied(now, 2) && is('core/execute.TRAP');
  const target = trap || is('core/fetch.REDIRECT') ? 'core/execute.TARGET' : 'core/execute/branch.TARGET';
  const direction = trit(now, 'bus.RW');
  const data = is('bus/grant_data.Y');
  const flags = [2, 1, 0].map((i) => field(now, 'core/special.FLAGS', 2 - i, 1));
  const flagsWere = before(context, 'core/special.FLAGS');
  const mayJump = occupied(now, 1) && (is('core/decode.JUMP') || is('core/decode.DJNZ')) && !is('core/decode.VIA_REGISTER');
  const pcWas = old('core/fetch.PC');
  // Decimal numbers leave room beside them, words of 18 trits do not.
  const roomy = !small && show('core/fetch.PC').length < 12;

  const readRow = (operand: 1 | 2, y: number): ReactNode => {
    const uses = is(`core/decode.USES${operand}`) && occupied(now, 1);
    const value: Signal = `core/registers.RD${operand}`;
    return (
      <g className={uses ? undefined : 'dp-faint'}>
        <text x={270} y={y + 5} className="dp-name">{uses ? registerName(now, `core/decode.SOURCE${operand}`) : '–'}</text>
        {uses && <Value x={298} y={y + 5} text={show(value)} was={old(value)} room={114} />}
      </g>
    );
  };
  const writeRow = (port: 1 | 2, y: number): ReactNode => {
    if (!is(`core/registers.WE${port}`)) {
      return null;
    }
    const name = registerName(now, `core/registers.WA${port}`);
    const [from, to] = [write(contentOf(now, name)), show(`core/registers.WD${port}`)];
    return (
      <g>
        <text x={270} y={y} className="dp-name">{name}</text>
        <text x={298} y={y} className="dp-value" {...fitted(roomy ? `${from} → ${to}` : `→ ${to}`, 116, small ? 12.1 : 8.2)}>
          {roomy && <tspan className="dp-old">{from} </tspan>}→ {to}
        </text>
      </g>
    );
  };

  return (
    <>
      {/* Pipeline control and hazard unit, above Fetch because Fetch feels them first */}
      <Block {...share} id="hazards" title={small ? '' : 'Hazard unit'}>
        <Words x={18} y={small ? 79 : 85} room={170}>{hazardText(now)}</Words>
      </Block>
      <Block {...share} id="control" title={small ? '' : 'Pipeline control'}>
        <Words x={18} y={small ? 126 : 132} room={170}>{controlText(now)}</Words>
      </Block>

      {/* Fetch */}
      <Block {...share} id="pc">
        <text x={46} y={253} className="dp-title">PC</text>
        <Value x={roomy ? 114 : 128} y={small ? 275 : pcWas !== null ? 262 : 268} text={show('core/fetch.PC')} was={pcWas} big middle room={roomy ? 136 : 112} />
        {pcWas !== null && !small && <text x={114} y={280} textAnchor="middle" className="dp-was" {...fitted(`was ${pcWas}`, 140, 7)}>was {pcWas}</text>}
      </Block>
      <g {...adder.props}>
        <path className="dp-shape" d="M30 318H110L98 358H42Z" />
        <text x={70} y={345} textAnchor="middle" className="dp-operation">+ {is('core/fetch.READY') && !is('core/fetch/unwanted.Y') ? write(forms, 2) : '?'}</text>
      </g>
      <Block {...share} id="icache" title={small ? 'I-cache' : 'Instruction cache'}>
        <Words x={58} y={428} room={128}>{!reading ? 'at rest' : is('icache.HIT') ? 'has it' : is('icache.MISS') ? 'does not have it' : 'switched off'}</Words>
        <Words x={58} y={449} room={128} soft>{!reading || is('icache.HIT') ? '' : is('core/fetch.READY') ? 'the bus brings it' : data ? 'the bus is taken' : 'asks the bus'}</Words>
      </Block>

      {/* Decode */}
      <Decoder {...context} />
      <Block {...share} id="predictor" title="Predictor">
        <Words x={258} y={227} room={156}>{!is('core/predictor.ENABLE') ? 'switched off' : !mayJump ? 'no jump here' : is('core/predictor.TAKE') ? 'guess: it jumps' : 'guess: goes straight on'}</Words>
      </Block>
      <Block {...share} id="constant">
        <text x={278} y={275} className="dp-title">{small ? '#' : 'Constant'}</text>
        {occupied(now, 1) && constantsOf(now, 'core/fetchDecode.INSTR') > 0 && <Value x={small ? 298 : 336} y={275} text={show('core/decode.IMM')} was={old('core/decode.IMM')} room={small ? 116 : 80} />}
      </Block>
      <Block {...share} id="registers" title={small ? '' : 'Registers'}>
        {readRow(1, 336)}
        {readRow(2, 398)}
        <line x1={262} x2={420} y1={416} y2={416} className="dp-divider" />
        {writeRow(1, 438)}
        {writeRow(2, 460)}
        {!is('core/registers.WE1') && !is('core/registers.WE2') && <Words x={270} y={448} room={146} soft>nothing written</Words>}
      </Block>

      {/* Execute */}
      <Block {...share} id="jump" title={trap ? 'Trap' : small ? 'Jump' : 'Jump decision'}>
        <Words x={648} y={227} room={146}>{trap ? `to handler ${show('core/execute.TRAP_NUMBER', 4)}` : jump ? is('core/execute.TAKEN') ? (is('core/execute/branch.WRONG') ? 'taken, not foreseen' : 'taken, as guessed') : is('core/execute/branch.WRONG') ? 'not taken, guess wrong' : 'not taken' : is('core/fetch.REDIRECT') ? 'Fetch starts anew' : 'no jump here'}</Words>
        {(jump || trap || is('core/fetch.REDIRECT')) && <text x={648} y={244} className="dp-value">{show(target)}</text>}
      </Block>
      <g {...unit.props}>
        <path className="dp-shape" d="M704 312L790 336V400L704 424V384L714 368L704 352Z" />
        {alu ? (
          <>
            <text x={752} y={362} textAnchor="middle" className="dp-operation">{operation?.sign === 'B' ? 'pass' : (operation?.sign ?? '')}</text>
            <Value x={752} y={386} text={show('core/execute/alu.Y')} was={old('core/execute/alu.Y')} middle room={70} />
          </>
        ) : (
          <text x={752} y={373} textAnchor="middle" className="dp-title">ALU</text>
        )}
      </g>
      <Block {...share} id="multiplier">
        <text x={747} y={455} textAnchor="middle" className={multiplying ? 'dp-line-text' : 'dp-title'}>{multiplying ? multiplier : '× ÷'}</text>
      </Block>
      <Block {...share} id="special">
        <text x={745} y={493} textAnchor="middle" className="dp-flags">
          {['S', 'C', 'I'].map((name, i) => (
            <tspan key={name}>
              <tspan className="dp-flag-name">{i > 0 ? '  ' : ''}{name} </tspan>
              <tspan className={classes(signClass(flags[i]!), flagsWere !== null && flagsWere.at(-1 - i) !== flags[i] && 'dp-flag-changed')}>{sign(flags[i]!)}</tspan>
            </tspan>
          ))}
        </text>
      </Block>

      {/* Memory */}
      <Block {...share} id="bus" title="Bus">
        <Words x={964} y={228} room={86}>{is('bus.LENT') ? 'lent' : direction === '0' ? 'quiet' : `${direction === '+' ? 'reads' : 'writes'}${small ? '' : ` for ${data ? 'M' : 'F'}`}`}</Words>
        {direction !== '0' && <Value x={964} y={247} text={show('bus.A')} was={null} room={86} />}
      </Block>
      <Block {...share} id="dcache" title={small ? 'D-cache' : 'Data cache'}>
        {occupied(now, 3) && access !== '0' ? (
          <>
            <Value x={942} y={325} text={show('core/executeMemory.ADDRESS')} was={null} name={small ? undefined : 'at'} room={small ? 100 : 84} />
            <Words x={942} y={342} room={104}>{is('core/memory.WAITS') ? (is('dcache.MISS') ? 'not here, waits' : 'waits') : access === '-' ? 'stored' : is('dcache.HIT') ? 'has it' : 'the bus brings it'}</Words>
            {(access === '-' || !is('core/memory.WAITS')) && <Value x={942} y={360} text={access !== '-' ? show('core/memory.LOADED') : trit(now, 'core/executeMemory.SIZE') === '-' ? lowTryte(now, 'core/executeMemory.STORE', write) : show('core/executeMemory.STORE')} was={null} room={100} />}
          </>
        ) : (
          <Words x={942} y={336} room={104} soft>at rest</Words>
        )}
      </Block>

      {/* Writeback */}
      <Block {...share} id="writeback">
        {is('core/memoryWriteback.WRITES_RD') ? (
          <>
            <Words x={1142} y={361} room={84}>{`to ${rdOf(now, 'core/memoryWriteback.INSTR')}`}</Words>
            <Value x={1142} y={383} text={show('core/writeback.VALUE')} was={old('core/writeback.VALUE')} room={84} />
          </>
        ) : (
          <Words x={1142} y={374} room={84} soft>no result</Words>
        )}
      </Block>
    </>
  );
}

const before = ({ before: earlier, now }: Context, signal: Signal): string | null => (earlier && earlier.levels[signal] !== now.levels[signal] ? earlier.levels[signal] : null);

/** One control line as a level and a name. */
function LineRow({ state, stage, x, y, width }: { state: LineState; stage: Stage; x: number; y: number; width: number }) {
  const { line, level } = state;
  const text = line.name === 'ALU_OP' ? operationWord(num2(level)) : line.name === 'STEP' ? String(num2(level)) : sign(level);
  const wide = use(Small) ? 1.35 : 1;
  return (
    <g className={classes('dp-control', state.changed && 'dp-control-changed')} {...spotted({ kind: 'control', id: `${stage}:${line.name}` })}>
      <rect x={x - 3} y={y - 11 * wide} width={width - 2} height={14 * wide} className="dp-control-ground" />
      <text x={x + (text.length > 1 ? 0 : 3)} y={y} className={classes('dp-level', text.length > 1 ? 'dp-level-word' : signClass(level))}>{text}</text>
      <text x={x + (text.length > 1 ? (text.length * 7.5 + 4) * wide : 15 * wide)} y={y} className="dp-control-name">{line.name}</text>
    </g>
  );
}
const num2 = (level: string): number => [...level].reduce((sum, trit) => sum * 3 + (trit === '+' ? 1 : trit === '-' ? -1 : 0), 0);

/** The lines an instruction uses, in as many columns as fit. The rest is in the table. */
function Rows({ states, stage, x, y, width, columns, rows }: { states: LineState[]; stage: Stage; x: number; y: number; width: number; columns: number; rows: number }) {
  const pitch = use(Small) ? 19 : 15;
  const each = width / columns;
  const fits = states.length <= columns * rows ? states.length : columns * rows - 1;
  return (
    <>
      {states.slice(0, fits).map((state, i) => (
        <LineRow key={state.line.name} state={state} stage={stage} x={x + Math.floor(i / rows) * each} y={y + (i % rows) * pitch} width={each} />
      ))}
      {fits < states.length && <text x={x + (columns - 1) * each} y={y + (rows - 1) * pitch} className="dp-more">and {states.length - fits} more</text>}
    </>
  );
}

const wanted = (stage: Stage, { now, before: earlier }: Context): LineState[] => (occupied(now, stage) ? linesIn(stage, now, earlier).filter((state) => state.matters) : []);

function Decoder(context: Context) {
  const { now, cpu, tint, say, small } = context;
  const states = wanted(1, context);
  return (
    <Block now={now} cpu={cpu} tint={tint} say={say} id="decoder" title={small ? 'Decoder' : 'Decoder: control lines'}>
      {states.length === 0 ? <Words x={236} y={98} room={182} soft>{occupied(now, 1) ? 'none that switches anything' : 'no instruction'}</Words> : <Rows states={states} stage={1} x={236} y={small ? 88 : 83} width={188} columns={small ? 1 : 2} rows={small ? 3 : 4} />}
    </Block>
  );
}

const BANDS: Partial<Record<Stage, { x: number; width: number; columns: number }>> = { 2: { x: 460, width: 432, columns: 4 }, 3: { x: 930, width: 126, columns: 1 }, 4: { x: 1088, width: 140, columns: 1 } };

function ControlBand({ stage, ...context }: Context & { stage: Stage }) {
  const { x, width, columns } = BANDS[stage]!;
  const states = wanted(stage, context);
  return (
    <g className={context.tint(stage) || undefined}>
      {!context.small && <text x={x} y={67} className="dp-title">{stage === 2 ? 'Control lines that came with it' : 'Control lines'}</text>}
      {states.length === 0 ? (
        <text x={x} y={84} className="dp-line-text dp-soft">none active</text>
      ) : (
        <Rows states={states} stage={stage} x={x + 2} y={context.small ? 72 : 84} width={width} columns={context.small && columns > 1 ? 3 : columns} rows={4} />
      )}
    </g>
  );
}
