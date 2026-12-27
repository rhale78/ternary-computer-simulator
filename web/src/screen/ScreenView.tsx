import { useEffect, useRef, useState, type ClipboardEvent, type PointerEvent } from 'react';
import { ArrowsOutIcon } from '@phosphor-icons/react/dist/csr/ArrowsOut';
import { ClipboardTextIcon } from '@phosphor-icons/react/dist/csr/ClipboardText';
import { MonitorIcon } from '@phosphor-icons/react/dist/csr/Monitor';
import { SelectionIcon } from '@phosphor-icons/react/dist/csr/Selection';
import { SpeakerHighIcon } from '@phosphor-icons/react/dist/csr/SpeakerHigh';
import { SpeakerSlashIcon } from '@phosphor-icons/react/dist/csr/SpeakerSlash';
import { PaneActions } from '../app/Workspace';
import { stopReason } from '../app/moment';
import { changeSettings, useSettings } from '../app/settings';
import { Button, classes, IconButton, KeyHint, toast } from '../design';
import { connection } from '../net/client';
import { useBlocks, useMachine } from '../net/stores';
import { COLUMNS, latestPicture, onPicture, pixelsOf, ROWS, textOf } from './feed';
import { Keyboard, type KeyInput } from './keyboard';
import { deviceSize } from './fit';
import { Painter } from './painter';
import { GLYPH_HEIGHT, GLYPH_WIDTH } from './glyphs';
import { Sound } from './sound';
import './screen.css';

/** Half a blink period: 16 frames of 60 per second. */
const BLINK = 267;
/** From this clock on the pointer that a program draws keeps up with the mouse. */
const QUICK = 1_000_000;

interface Cell {
  column: number;
  row: number;
}

export default function ScreenView() {
  useBlocks(['screen', 'status'], 30);
  const view = useRef<HTMLDivElement>(null);
  const space = useRef<HTMLDivElement>(null);
  const canvas = useRef<HTMLCanvasElement>(null);
  const marker = useRef<HTMLDivElement>(null);
  const keys = useRef<HTMLTextAreaElement>(null);
  const spoken = useRef<HTMLPreElement>(null);
  const painter = useRef<Painter | null>(null);
  const markFrom = useRef<Cell | null>(null);
  const [keyboard] = useState(() => new Keyboard((message) => connection.send({ t: 'key', ...message })));
  const [sound] = useState(() => new Sound());
  const [typing, setTyping] = useState(false);
  const [marking, setMarking] = useState(false);
  const { tube, scaling, sound: soundOn, volume } = useSettings();
  const connected = useMachine((state) => state.connected);
  const viewer = useMachine((state) => state.viewer);
  const powered = useMachine((state) => state.status?.powered ?? true);
  const reason = useMachine((state) => (state.status && !state.status.powered ? stopReason(state.status) : null));
  const voices = useMachine((state) => state.status?.voices);
  const running = useMachine((state) => state.status?.running ?? false);
  // A program in fine graphics draws a pointer of its own. It can follow the hand only while the machine runs quickly.
  const quick = useMachine((state) => (state.status?.running ?? false) && (state.status?.actualHz ?? 0) >= QUICK);
  const [fine, setFine] = useState(false);

  // The picture goes from the socket to the canvas without React.
  useEffect(() => {
    const target = canvas.current;
    const room = space.current;
    if (!target || !room) {
      return undefined;
    }
    const paint = new Painter(target, { scaling, tube });
    painter.current = paint;
    let request = 0;
    let blinkOn = true;
    const draw = (): void => {
      request = 0;
      const picture = latestPicture();
      if (picture) {
        paint.draw(picture, blinkOn);
      }
    };
    const soon = (): void => {
      request ||= requestAnimationFrame(draw);
    };
    const stopPicture = onPicture(() => {
      // Typing moves the cursor; it is easier to follow when it is visible right then.
      blinkOn = true;
      setFine(latestPicture()?.[0] === 2);
      soon();
    });
    const blink = setInterval(() => {
      blinkOn = !blinkOn;
      if (paint.buffer.blinks) {
        soon();
      }
    }, BLINK);
    const resized = new ResizeObserver(([entry]) => {
      const { width, height } = deviceSize(entry.contentRect, entry.devicePixelContentBoxSize?.[0], devicePixelRatio);
      paint.resize(width, height, { scaling, tube });
    });
    try {
      resized.observe(room, { box: 'device-pixel-content-box' });
    } catch {
      resized.observe(room);
    }
    return () => {
      cancelAnimationFrame(request);
      clearInterval(blink);
      resized.disconnect();
      stopPicture();
    };
  }, [scaling, tube]);

  // Screen readers get the text, at a pace that can be spoken.
  useEffect(() => {
    const timer = setInterval(() => {
      const picture = latestPicture();
      if (picture && spoken.current) {
        const text =
          picture[0] === 0 ? screenText(picture, { column: 0, row: 0 }, { column: COLUMNS - 1, row: ROWS - 1 }) : 'The program shows a picture without text.';
        if (spoken.current.textContent !== text) {
          spoken.current.textContent = text;
        }
      }
    }, 1000);
    return () => clearInterval(timer);
  }, []);

  useEffect(() => sound.play(connected && running && voices ? voices : []), [sound, voices, running, connected]);
  useEffect(() => sound.setVolume(soundOn ? volume : 0), [sound, soundOn, volume]);
  useEffect(() => () => sound.close(), [sound]);

  // Native listeners, because React's would run after the browser has already started some shortcuts.
  useEffect(() => {
    const target = keys.current;
    if (!target) {
      return undefined;
    }
    const handle = (event: KeyboardEvent): void => {
      sound.start();
      const result = keyboard.handle(inputOf(event));
      if (result !== 'pass') {
        event.preventDefault();
        event.stopPropagation();
      }
      if (result === 'leave') {
        target.blur();
      } else if (result === 'copy') {
        void copy({ column: 0, row: 0 }, { column: COLUMNS - 1, row: ROWS - 1 });
      }
    };
    // Finished characters of dead keys and input methods arrive as text.
    const input = (event: Event): void => {
      if (event instanceof InputEvent && !event.isComposing && target.value !== '') {
        connection.send({ t: 'text', text: target.value });
        target.value = '';
      }
    };
    const composed = (): void => {
      if (target.value !== '') {
        connection.send({ t: 'text', text: target.value });
        target.value = '';
      }
    };
    target.addEventListener('keydown', handle);
    target.addEventListener('keyup', handle);
    target.addEventListener('input', input);
    target.addEventListener('compositionend', composed);
    // Closing the window with Ctrl+W must not leave Ctrl pressed in the machine, which goes on running.
    const gone = (): void => keyboard.releaseAll();
    window.addEventListener('pagehide', gone);
    return () => {
      target.removeEventListener('keydown', handle);
      target.removeEventListener('keyup', handle);
      target.removeEventListener('input', input);
      target.removeEventListener('compositionend', composed);
      window.removeEventListener('pagehide', gone);
      keyboard.releaseAll();
    };
  }, [keyboard, sound]);

  /** Marking text is between the user and this page; the machine must not see that click. */
  const startsMark = (event: { type: string; shiftKey: boolean }): boolean =>
    event.type === 'pointerdown' && (marking || event.shiftKey) && latestPicture()?.[0] === 0;
  useMouse(canvas, painter, (event) => markFrom.current === null && !startsMark(event));

  const cellAt = (event: PointerEvent): Cell => {
    const { x, y } = painter.current?.locate(event.clientX, event.clientY) ?? { x: 0, y: 0 };
    return { column: Math.floor(x * COLUMNS), row: Math.floor(y * ROWS) };
  };
  const showMark = (from: Cell, to: Cell): void => {
    const paint = painter.current;
    if (paint && marker.current) {
      const [left, right] = [Math.min(from.column, to.column), Math.max(from.column, to.column) + 1];
      const [top, bottom] = [Math.min(from.row, to.row), Math.max(from.row, to.row) + 1];
      const area = paint.area(left * GLYPH_WIDTH, top * GLYPH_HEIGHT, (right - left) * GLYPH_WIDTH, (bottom - top) * GLYPH_HEIGHT);
      const { style } = marker.current;
      style.left = `${area.left + (canvas.current?.offsetLeft ?? 0)}px`;
      style.top = `${area.top + (canvas.current?.offsetTop ?? 0)}px`;
      style.width = `${area.width}px`;
      style.height = `${area.height}px`;
      marker.current.hidden = false;
    }
  };

  const paste = (text: string): void => {
    if (text !== '') {
      connection.send({ t: 'text', text: text.replace(/\r?\n/g, '\r') });
    }
  };
  const pasteFromButton = async (): Promise<void> => {
    try {
      paste(await navigator.clipboard.readText());
    } catch {
      toast('The browser did not allow reading the clipboard. Click the screen and press Ctrl+Shift+V.');
    }
    keys.current?.focus();
  };
  const fullscreen = async (): Promise<void> => {
    if (document.fullscreenElement) {
      await document.exitFullscreen();
      return;
    }
    await view.current?.requestFullscreen();
    // With the lock even Ctrl+W and Esc reach TernDOS; holding Esc still leaves.
    const lock = (navigator as Navigator & { keyboard?: { lock?: () => Promise<void> } }).keyboard;
    await lock?.lock?.().catch(() => undefined);
    keys.current?.focus();
  };

  return (
    <div ref={view} className={classes('tern-screen', 'on-board', typing && 'tern-typing', tube && 'tern-tube', !connected && 'tern-lost')}>
      <PaneActions>
        <span className="typing-hint">
          {!connected ? (
            'No connection, the picture is old'
          ) : !powered ? null : typing ? (
            <>
              Keys go to TernDOS, <KeyHint keys="Ctrl+Alt" /> lets go
            </>
          ) : viewer ? (
            'Typing works on the computer it runs on'
          ) : (
            'Click the screen to type'
          )}
        </span>
        <IconButton size="s" label="Mark and copy" tip="Mark a rectangle to copy it. Shift and drag does the same." pressed={marking} icon={<SelectionIcon size={16} />} onClick={() => setMarking(!marking)} />
        <IconButton size="s" label="Paste as typed text" icon={<ClipboardTextIcon size={16} />} onClick={() => void pasteFromButton()} />
        <IconButton
          size="s"
          label={soundOn ? 'Sound off' : 'Sound on'}
          icon={soundOn ? <SpeakerHighIcon size={16} /> : <SpeakerSlashIcon size={16} />}
          onClick={() => {
            sound.start();
            changeSettings({ sound: !soundOn });
          }}
        />
        <IconButton size="s" label="Picture tube" tip="Scan lines, glow and dark corners" pressed={tube} icon={<MonitorIcon size={16} />} onClick={() => changeSettings({ tube: !tube })} />
        <IconButton size="s" label="Full screen" tip="Full screen. Hold Esc to come back." icon={<ArrowsOutIcon size={16} />} onClick={() => void fullscreen()} />
      </PaneActions>
      <div ref={space} className="tern-space">
        <canvas
          ref={canvas}
          className={classes(marking && 'tern-marking', fine && quick && !viewer && 'tern-own-pointer')}
          aria-hidden
          onPointerDown={(event) => {
            event.preventDefault();
            sound.start();
            keys.current?.focus({ preventScroll: true });
            if (startsMark(event)) {
              event.currentTarget.setPointerCapture(event.pointerId);
              markFrom.current = cellAt(event);
              showMark(markFrom.current, markFrom.current);
            }
          }}
          onPointerMove={(event) => {
            if (markFrom.current) {
              showMark(markFrom.current, cellAt(event));
            }
          }}
          onPointerUp={(event) => {
            if (markFrom.current && marker.current) {
              marker.current.hidden = true;
              void copy(markFrom.current, cellAt(event));
              markFrom.current = null;
              setMarking(false);
            }
          }}
          onPointerCancel={() => {
            markFrom.current = null;
            if (marker.current) {
              marker.current.hidden = true;
            }
          }}
          onContextMenu={(event) => event.preventDefault()}
        />
        <div className="tern-glass" aria-hidden />
        <div ref={marker} className="tern-mark" hidden />
        <textarea
          ref={keys}
          className="tern-keys"
          aria-label="TernDOS screen. All keys go to the machine; Ctrl and Alt together let go."
          aria-describedby="tern-spoken"
          autoComplete="off"
          autoCorrect="off"
          autoCapitalize="off"
          spellCheck={false}
          onFocus={() => setTyping(true)}
          onBlur={() => {
            keyboard.releaseAll();
            setTyping(false);
          }}
          onPaste={(event: ClipboardEvent) => {
            event.preventDefault();
            paste(event.clipboardData.getData('text/plain'));
          }}
        />
        <pre ref={spoken} id="tern-spoken" className="only-spoken" />
        {!powered && (
          <div className="tern-off">
            <p>{reason ?? 'The computer is switched off'}</p>
            <Button variant="main" onClick={() => connection.send({ t: 'power', on: true })}>
              Switch it on
            </Button>
          </div>
        )}
      </div>
    </div>
  );
}

const inputOf = (event: KeyboardEvent): KeyInput => ({
  type: event.type,
  code: event.code,
  key: event.key,
  repeat: event.repeat,
  shiftKey: event.shiftKey,
  ctrlKey: event.ctrlKey,
  altKey: event.altKey,
  metaKey: event.metaKey,
  altGraph: event.getModifierState('AltGraph'),
  isComposing: event.isComposing,
});

function screenText(picture: Int16Array, from: Cell, to: Cell): string {
  const lines: string[] = [];
  for (let row = Math.min(from.row, to.row); row <= Math.max(from.row, to.row); row++) {
    lines.push(textOf(picture, row, Math.min(from.column, to.column), Math.max(from.column, to.column) + 1).trimEnd());
  }
  return lines.join('\n').trimEnd();
}

async function copy(from: Cell, to: Cell): Promise<void> {
  const picture = latestPicture();
  if (!picture || picture[0] !== 0) {
    toast('Graphics cannot be copied as text.');
    return;
  }
  const text = screenText(picture, from, to);
  try {
    await navigator.clipboard.writeText(text);
    toast(text === '' ? 'There was no text to copy.' : `Copied ${text.split('\n').length === 1 ? 'one line' : `${text.split('\n').length} lines`}.`);
  } catch {
    toast({ text: 'The browser did not allow copying.', level: 'warning' });
  }
}

/** Mouse of ports 34 to 40: text cell and graphics pixel, at most one message per frame. */
function useMouse(canvas: React.RefObject<HTMLCanvasElement | null>, painter: React.RefObject<Painter | null>, free: (event: MouseEvent) => boolean): void {
  const isFree = useRef(free);
  isFree.current = free;
  useEffect(() => {
    const target = canvas.current;
    if (!target) {
      return undefined;
    }
    let request = 0;
    let latest: MouseEvent | null = null;
    let wheel = 0;
    let before = '';
    const send = (): void => {
      request = 0;
      if (!latest || !painter.current || !isFree.current(latest)) {
        return;
      }
      const { x, y } = painter.current.locate(latest.clientX, latest.clientY);
      const [pixelsX, pixelsY] = pixelsOf(latestPicture()?.[0] ?? 0);
      const place = { col: Math.floor(x * COLUMNS), row: Math.floor(y * ROWS), px: Math.floor(x * pixelsX), py: Math.floor(y * pixelsY) };
      const { buttons } = latest;
      const pressed = (buttons & 1 ? 1 : 0) + (buttons & 2 ? 3 : 0) + (buttons & 4 ? 9 : 0);
      const notches = Math.trunc(wheel);
      const now = JSON.stringify([place, pressed]);
      if (now !== before || notches !== 0) {
        before = now;
        wheel -= notches;
        connection.send({ t: 'mouse', ...place, buttons: pressed, wheel: notches });
      }
    };
    const moved = (event: MouseEvent): void => {
      latest = event;
      request ||= requestAnimationFrame(send);
    };
    // A click may be shorter than a frame, so buttons are sent at once.
    const pressed = (event: globalThis.PointerEvent): void => {
      latest = event;
      if (event.type === 'pointerdown') {
        target.setPointerCapture(event.pointerId);
      }
      send();
    };
    const rolled = (event: WheelEvent): void => {
      event.preventDefault();
      latest = event;
      wheel += event.deltaY / (event.deltaMode === WheelEvent.DOM_DELTA_PIXEL ? 100 : 1);
      request ||= requestAnimationFrame(send);
    };
    target.addEventListener('pointermove', moved);
    target.addEventListener('pointerdown', pressed);
    target.addEventListener('pointerup', pressed);
    target.addEventListener('pointercancel', pressed);
    target.addEventListener('wheel', rolled, { passive: false });
    return () => {
      cancelAnimationFrame(request);
      target.removeEventListener('pointermove', moved);
      target.removeEventListener('pointerdown', pressed);
      target.removeEventListener('pointerup', pressed);
      target.removeEventListener('pointercancel', pressed);
      target.removeEventListener('wheel', rolled);
    };
  }, [canvas, painter]);
}
