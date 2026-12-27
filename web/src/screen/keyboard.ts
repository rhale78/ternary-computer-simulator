/** Translates browser key events into the key codes of docs/spec/02-machine.md. */

export interface KeyMessage {
  code: number;
  /** Code point, 0 when the key makes none. */
  char: number;
  down: boolean;
  shift: boolean;
  ctrl: boolean;
  alt: boolean;
}

/** The parts of a KeyboardEvent that matter, so that tests need no browser. */
export interface KeyInput {
  type: string;
  code: string;
  key: string;
  repeat: boolean;
  shiftKey: boolean;
  ctrlKey: boolean;
  altKey: boolean;
  metaKey: boolean;
  /** getModifierState('AltGraph') */
  altGraph: boolean;
  isComposing: boolean;
}

/**
 * taken: sent to the machine, the browser must not see it. pass: the browser handles it, for example dead keys and
 * paste. copy: the user asked for a copy of the screen. leave: Ctrl+Alt gives the keyboard back to the page.
 */
export type KeyResult = 'taken' | 'pass' | 'copy' | 'leave';

const CODES: Record<string, number> = {
  Backspace: 8, Tab: 9, Enter: 13, NumpadEnter: 13, ShiftLeft: 16, ShiftRight: 16, ControlLeft: 17, ControlRight: 17,
  AltLeft: 18, AltRight: 18, CapsLock: 20, Escape: 27, Space: 32, PageUp: 33, PageDown: 34, End: 35, Home: 36,
  ArrowLeft: 37, ArrowUp: 38, ArrowRight: 39, ArrowDown: 40, Insert: 45, Delete: 46,
  Minus: 108, Equal: 109, BracketLeft: 110, BracketRight: 111, Backslash: 112, IntlBackslash: 112, Semicolon: 113,
  Quote: 114, Backquote: 115, Comma: 116, Period: 117, Slash: 118,
  NumpadSubtract: 108, NumpadAdd: 109, NumpadMultiply: 56, NumpadDivide: 118, NumpadDecimal: 117,
};
/** Punctuation as printed, for layouts that have it on a letter key, such as the comma of a French keyboard. */
const PRINTED: Record<string, number> = {
  '-': 108, '=': 109, '[': 110, '{': 110, ']': 111, '}': 111, '\\': 112, '|': 112, ';': 113, ':': 113, "'": 114, '"': 114, '`': 115, '~': 115,
  ',': 116, '<': 116, '.': 117, '>': 117, '/': 118, '?': 118,
};
const CHARACTERS: Record<string, number> = { Enter: 13, Backspace: 8, Tab: 9, Escape: 27 };
const MODIFIERS = new Set([16, 17, 18, 20]);
const SHIFT = 16;
const CTRL = 17;
const ALT = 18;

function keyCode(event: KeyInput): number | null {
  // Letters, and what is printed on letter keys, follow the layout, so that Ctrl+Z is Ctrl+Z everywhere. All other keys go by position.
  if (/^[a-z]$/i.test(event.key)) {
    return event.key.toUpperCase().charCodeAt(0);
  }
  const letter = /^Key([A-Z])$/.exec(event.code);
  if (letter) {
    return PRINTED[event.key] ?? letter[1].charCodeAt(0);
  }
  const digit = /^(?:Digit|Numpad)(\d)$/.exec(event.code);
  if (digit) {
    // Without NumLock the number pad moves the cursor and says so in `key`.
    return event.key.length > 1 ? (CODES[event.key] ?? null) : 48 + Number(digit[1]);
  }
  const f = /^F(\d+)$/.exec(event.code);
  if (f && Number(f[1]) <= 12) {
    return 95 + Number(f[1]);
  }
  if (event.code === 'NumpadDecimal' && event.key === 'Delete') {
    return CODES['Delete'];
  }
  // On-screen keyboards name the key but not its place.
  return CODES[event.code] ?? (event.code === '' ? (CODES[event.key] ?? null) : null);
}

/** What identifies a key between its press and its release. */
const placeOf = (event: KeyInput): string => event.code || event.key;

export class Keyboard {
  /** Code sent for each physical key that is down, so that its release matches. */
  private readonly down = new Map<string, number>();
  private readonly send: (message: KeyMessage) => void;

  constructor(send: (message: KeyMessage) => void) {
    this.send = send;
  }

  handle(event: KeyInput): KeyResult {
    this.dropLostModifiers(event);
    if (event.type === 'keyup') {
      return this.release(event);
    }
    if (event.isComposing || event.key === 'Dead' || event.key === 'Process' || event.key === 'Unidentified') {
      return 'pass';
    }
    if (event.metaKey || event.key === 'Meta') {
      // These shortcuts belong to the browser and the system, and a Mac never reports the release of the keys in them.
      this.releaseAll();
      return 'pass';
    }
    if (event.key === 'AltGraph') {
      // Windows announces AltGr as a left Ctrl that nobody pressed. Take it back.
      this.releaseCode('ControlLeft', event);
      return 'taken';
    }
    const altGraph = event.altGraph;
    const ctrl = event.ctrlKey && !altGraph;
    const alt = event.altKey && !altGraph;
    if (ctrl && alt && (event.key === 'Control' || event.key === 'Alt')) {
      return 'leave';
    }
    if ((ctrl && event.shiftKey && event.code === 'KeyV') || (event.shiftKey && event.code === 'Insert')) {
      return 'pass';
    }
    if (ctrl && event.shiftKey && event.code === 'KeyC') {
      return 'copy';
    }
    const code = keyCode(event);
    if (code === null) {
      return 'pass';
    }
    if (event.repeat && MODIFIERS.has(code)) {
      return 'taken';
    }
    const already = MODIFIERS.has(code) && this.isDown(code);
    this.down.set(placeOf(event), code);
    if (already) {
      return 'taken';
    }
    const char = CHARACTERS[event.key] ?? ([...event.key].length === 1 ? (event.key.codePointAt(0) ?? 0) : 0);
    this.send({ code, char, down: true, shift: event.shiftKey, ctrl, alt });
    return 'taken';
  }

  /** For the moment the screen loses the keyboard: nothing may stay pressed in the machine. */
  releaseAll(): void {
    for (const code of this.down.values()) {
      this.send({ code, char: 0, down: false, shift: false, ctrl: false, alt: false });
    }
    this.down.clear();
  }

  private release(event: KeyInput): KeyResult {
    return this.releaseCode(placeOf(event), event) ? 'taken' : 'pass';
  }

  private isDown(code: number): boolean {
    return [...this.down.values()].includes(code);
  }

  /** A modifier released while another window had the keyboard is never reported; the next event shows that it is up. */
  private dropLostModifiers(event: KeyInput): void {
    const held: Record<number, boolean> = { [SHIFT]: event.shiftKey, [CTRL]: event.ctrlKey, [ALT]: event.altKey };
    for (const [physical, code] of [...this.down]) {
      if (held[code] === false && physical !== event.code) {
        this.releaseCode(physical, event);
      }
    }
  }

  private releaseCode(physical: string, event: KeyInput): boolean {
    const code = this.down.get(physical);
    if (code === undefined) {
      return false;
    }
    this.down.delete(physical);
    if (MODIFIERS.has(code) && this.isDown(code)) {
      return true;
    }
    this.send({
      code,
      char: 0,
      down: false,
      shift: event.shiftKey && code !== SHIFT,
      ctrl: event.ctrlKey && !event.altGraph && code !== CTRL,
      alt: event.altKey && !event.altGraph && code !== ALT,
    });
    return true;
  }
}
