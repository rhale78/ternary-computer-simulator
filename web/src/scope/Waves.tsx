import { useEffect, useLayoutEffect, useRef, type KeyboardEvent, type PointerEvent } from 'react';
import { DotsThreeIcon } from '@phosphor-icons/react/dist/csr/DotsThree';
import { MAX_PANES, useNavigation } from '../app/navigation';
import { useSettings } from '../app/settings';
import { Menu, ScrollBars, TritText, turned, type ScrollPane } from '../design';
import type { CaptureSignal } from '../net/protocol';
import { drawHead, drawWaves, HEAD, ROW, themeOf } from './draw';
import { numberOf, QUARTERS, quarterAt, textAt, valueAt } from './model';
import { drag, mark, moveSignal, removeSignal, setCursor, setTrigger, setWidth, showAll, stepCursor, useScope, viewOf, waveOf, zoom } from './store';

/** "fetch PC". A numbered part, such as one trit of a register, says nothing without the part it belongs to: "count/t0 Q". */
export function nameOf({ path, port }: CaptureSignal): string {
  const parts = path.split('/');
  const last = parts.slice(parts.length > 1 && /\d$/.test(path) ? -2 : -1).join('/');
  return `${last || 'board'} ${port}`;
}

/** Shows the part beside the waves instead of in their place, if there is room for one more pane. */
function showPart(path: string): void {
  const { panes, setPanes, showCircuit } = useNavigation.getState();
  if (!panes.includes('explorer') && panes.length < MAX_PANES) {
    setPanes([...panes, 'explorer']);
  }
  showCircuit(path);
}

/** The button that had the focus goes away with its row, so the next row takes the focus, or what is offered instead of the last one. */
function removeRow(index: number): void {
  removeSignal(index);
  requestAnimationFrame(() => {
    const rows = document.querySelectorAll<HTMLElement>('.scope-more button[aria-haspopup]');
    (rows[Math.min(index, rows.length - 1)] ?? document.querySelector<HTMLElement>('.scope .empty button'))?.focus();
  });
}

export function Waves() {
  const signals = useScope((state) => state.signals);
  return (
    <>
      <div className="scope-body on-board">
        <div className="scope-names">
          <div className="scope-corner" style={{ height: HEAD }}>
            <span>Cycles from the event</span>
            <span>Instructions that finish</span>
          </div>
          <div role="table" aria-label="Values at the cursor">
            {signals.map((signal, i) => (
              <Row key={`${signal.path}:${signal.port}`} signal={signal} index={i} last={i === signals.length - 1} />
            ))}
          </div>
        </div>
        <Picture />
      </div>
      <div className="scope-slide on-board">
        <div>
          <ScrollBars pane={TIME} label="Waves" axes={ACROSS} />
        </div>
      </div>
    </>
  );
}

const ACROSS = ['across'] as const;
/** The whole picture from its first cycle to its last, for the scroll bar below it. */
const TIME: ScrollPane = {
  seen: () => {
    const state = useScope.getState();
    const { start, scale } = viewOf(state);
    return state.capture && { x: start, y: 0, width: state.width / scale, height: 1 };
  },
  all: () => ({ x: 0, y: 0, width: (useScope.getState().capture?.cycles ?? 1) * QUARTERS, height: 1 }),
  to: (x) => {
    const { start, scale } = viewOf(useScope.getState());
    drag((x - start) * scale);
  },
  watch: (moved) => useScope.subscribe(moved),
};

function Row({ signal, index, last }: { signal: CaptureSignal; index: number; last: boolean }) {
  const wave = useScope((state) => waveOf(state.capture, signal));
  const value = useScope((state) => {
    const mine = waveOf(state.capture, signal);
    return mine && valueAt(mine, state.cursor);
  });
  const name = nameOf(signal);
  const trits = value && value.length > 9 ? value.replace(/(.)(?=(.{9})+$)/g, '$1 ') : value;
  return (
    <div role="row" className="scope-row" style={{ height: ROW }}>
      <span role="rowheader" className="scope-name">
        <button type="button" onClick={() => showPart(signal.path)} data-tip={`${wave?.title ?? 'Part'}\n${signal.path || 'the board'}\nClick to see it in the circuit`}>
          {name}
        </button>
      </span>
      <span role="cell" className="scope-now" data-tip={value && trits && value.length > 9 ? `${textAt(value)}\n${trits}` : undefined}>
        {value !== undefined && (
          <>
            {(value.length > 1 || numberOf(value) === null) && <span className="scope-number">{textAt(value)}</span>}
            <TritText value={trits ?? value} />
          </>
        )}
      </span>
      <span role="cell" className="scope-more">
        <Menu
          size="s"
          variant="quiet"
          label={`More about ${name}`}
          icon={<DotsThreeIcon size={16} weight="bold" />}
          items={[
            { id: 'show', label: 'Show it in the circuit', onSelect: () => showPart(signal.path) },
            { id: 'change', label: 'Start when it changes', onSelect: () => setTrigger({ kind: 'change', ...signal }) },
            {
              id: 'value',
              label: 'Start when it gets this value again',
              disabled: value === undefined || numberOf(value) === null,
              onSelect: () => setTrigger({ kind: 'value', ...signal, value: numberOf(value ?? '') ?? 0 }),
            },
            'line',
            { id: 'up', label: 'Move up', disabled: index === 0, onSelect: () => moveSignal(index, -1) },
            { id: 'down', label: 'Move down', disabled: last, onSelect: () => moveSignal(index, 1) },
            { id: 'remove', label: 'Remove', onSelect: () => removeRow(index) },
          ]}
        />
      </span>
    </div>
  );
}

const CLOCK = ['+', '0', 'minus', '0'];
const FAR = 4;

/** The waves themselves. They are drawn outside of React, at most once per frame, so that dragging stays smooth. */
function Picture() {
  const box = useRef<HTMLDivElement>(null);
  const head = useRef<HTMLCanvasElement>(null);
  const body = useRef<HTMLCanvasElement>(null);
  const shown = useScope((state) => state.capture);
  const failed = useScope((state) => state.problem !== null);
  const cursor = useScope((state) => state.cursor);
  const grip = useRef<{ x: number; last: number; moved: boolean } | null>(null);

  useLayoutEffect(() => {
    const element = box.current;
    if (!element) {
      return undefined;
    }
    let frame = 0;
    const theme = themeOf(element);
    const paint = (): void => {
      frame = 0;
      const state = useScope.getState();
      if (!state.capture || !head.current || !body.current) {
        return;
      }
      const { capture, signals, width, markers } = state;
      const picture = { capture, waves: signals.map((signal) => waveOf(capture, signal)), view: viewOf(state), width, cursor: state.cursor, markers };
      drawHead(head.current, picture, theme);
      drawWaves(body.current, picture, theme);
    };
    const wish = (): void => {
      frame ||= requestAnimationFrame(paint);
    };
    const size = new ResizeObserver(() => {
      setWidth(Math.max(40, element.clientWidth));
      wish();
    });
    size.observe(element);
    // The first picture may be drawn before the font of the numbers has arrived.
    void document.fonts.ready.then(wish);
    const stop = useScope.subscribe(wish);
    // React listens to the wheel passively, and then the page would scroll as well.
    const turn = (event: WheelEvent): void => {
      const way = turned(event, useSettings.getState().wheel, element.clientHeight);
      if ('zoom' in way && Math.abs(event.deltaX) <= Math.abs(event.deltaY)) {
        event.preventDefault();
        zoom(Math.exp(way.zoom), event.clientX - element.getBoundingClientRect().left);
      } else if (event.shiftKey || event.deltaX !== 0) {
        event.preventDefault();
        drag(event.deltaX || event.deltaY);
      }
      // Otherwise the list of signals scrolls up and down by itself.
    };
    element.addEventListener('wheel', turn, { passive: false });
    wish();
    return () => {
      cancelAnimationFrame(frame);
      size.disconnect();
      stop();
      element.removeEventListener('wheel', turn);
    };
  }, []);

  const down = (event: PointerEvent<HTMLDivElement>): void => {
    if (event.button === 0) {
      event.currentTarget.setPointerCapture(event.pointerId);
      grip.current = { x: event.clientX, last: event.clientX, moved: false };
    }
  };
  const move = (event: PointerEvent): void => {
    const held = grip.current;
    if (held && (held.moved || Math.abs(event.clientX - held.x) >= FAR)) {
      drag(held.last - event.clientX);
      grip.current = { x: held.x, last: event.clientX, moved: true };
    }
  };
  const up = (event: PointerEvent<HTMLDivElement>): void => {
    if (grip.current && !grip.current.moved) {
      setCursor(quarterAt(viewOf(useScope.getState()), event.clientX - event.currentTarget.getBoundingClientRect().left));
    }
    grip.current = null;
  };

  const press = (event: KeyboardEvent): void => {
    if (event.ctrlKey || event.altKey || event.metaKey) {
      return;
    }
    const total = (shown?.cycles ?? 1) * QUARTERS;
    const unit = event.shiftKey ? 'phase' : 'cycle';
    const actions: Record<string, () => void> = {
      ArrowLeft: () => stepCursor(-1, unit),
      ArrowRight: () => stepCursor(1, unit),
      PageUp: () => setCursor(cursor - 9 * QUARTERS),
      PageDown: () => setCursor(cursor + 9 * QUARTERS),
      Home: () => setCursor(0),
      End: () => setCursor(total - 1),
      '+': () => zoom(1.7),
      '=': () => zoom(1.7),
      '-': () => zoom(1 / 1.7),
      '0': showAll,
      a: () => mark(0),
      b: () => mark(1),
    };
    const action = actions[event.key.length === 1 ? event.key.toLowerCase() : event.key];
    if (action) {
      event.preventDefault();
      event.stopPropagation();
      action();
    }
  };

  useEffect(() => {
    // Rows that were added below need a taller canvas at once, also without a new picture.
    useScope.setState({});
  }, [shown]);

  const cycle = Math.floor(cursor / QUARTERS);
  const leaves = shown && shown.retired[cycle] >= 0 ? shown.instructions[shown.retired[cycle]].text : null;
  return (
    <div
      ref={box}
      className="scope-picture"
      tabIndex={0}
      role="slider"
      aria-label="Cursor in the waves"
      aria-valuemin={0}
      aria-valuemax={(shown?.cycles ?? 1) * QUARTERS - 1}
      aria-valuenow={cursor}
      aria-valuetext={shown ? `${cycle - shown.event} cycles from the event, clock ${CLOCK[cursor % QUARTERS]}${leaves ? `, finishes ${leaves}` : ''}` : 'Nothing captured yet'}
      aria-keyshortcuts="ArrowLeft ArrowRight Shift+ArrowLeft Shift+ArrowRight Home End + - 0 A B"
      onPointerDown={down}
      onPointerMove={move}
      onPointerUp={up}
      onPointerCancel={() => (grip.current = null)}
      onKeyDown={press}
    >
      <canvas ref={head} className="scope-head" aria-hidden="true" />
      <canvas ref={body} aria-hidden="true" />
      {!shown && <p className="scope-waiting">{failed ? 'There is no picture yet. Capture again when the machine runs.' : 'Waiting for the first picture'}</p>}
    </div>
  );
}
