/** Several characters in one tryte: docs/spec/09-packed-text.md. The same rules as PackedText.cs and pack.c, with the same test cases. */

/** The packings in the order of their numbers. */
export const PACKINGS = ['base64dense', 'base64', 'lower', 'upper', 'ascii', 'unicode', 'bytes', 'digits', 'symbols', 'wide'] as const;
export type Packing = (typeof PACKINGS)[number];

interface Kind {
  /** Characters that are packed together, and the trytes they take. */
  group: number;
  trytes: number;
  /** The characters in the order of their places, or null when the place is the code point. */
  set: string | null;
  /** Whether the codes above 16,384 are marks. */
  marks: boolean;
}

const BASE64 = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';
const KINDS: Record<Packing, Kind> = {
  base64dense: { group: 7, trytes: 3, set: BASE64, marks: true },
  base64: { group: 2, trytes: 1, set: BASE64, marks: true },
  lower: { group: 3, trytes: 1, set: ' abcdefghijklmnopqrstuvwxyz', marks: false },
  upper: { group: 3, trytes: 1, set: ' ABCDEFGHIJKLMNOPQRSTUVWXYZ', marks: false },
  ascii: { group: 2, trytes: 1, set: null, marks: true },
  unicode: { group: 1, trytes: 1, set: null, marks: false },
  bytes: { group: 7, trytes: 4, set: null, marks: true },
  digits: { group: 4, trytes: 1, set: '0123456789', marks: true },
  symbols: { group: 3, trytes: 1, set: ' 0123456789+-.,:;/*=()%$#&E', marks: false },
  wide: { group: 1, trytes: 2, set: null, marks: false },
};
const RANGES: Partial<Record<Packing, [number, number]>> = { ascii: [1, 127], bytes: [0, 255], unicode: [1, 9841], wide: [1, 0x10ffff] };

/** What people call them. */
export const PACKING_NAMES: Record<Packing, { name: string; help: string }> = {
  unicode: { name: 'Unicode', help: 'One character per tryte, as TernDOS and C strings have it' },
  wide: { name: 'Unicode, words', help: 'One character per word of two trytes, all of Unicode' },
  ascii: { name: 'ASCII, two per tryte', help: 'Two characters from 1 to 127' },
  upper: { name: 'Capitals, three per tryte', help: 'Blank and A to Z, three trits each' },
  lower: { name: 'Small letters, three per tryte', help: 'Blank and a to z, three trits each' },
  digits: { name: 'Digits, four per tryte', help: '0 to 9' },
  symbols: { name: 'Digits and signs, three per tryte', help: 'Blank, 0 to 9 and + - . , : ; / * = ( ) % $ # & E' },
  base64: { name: 'Base 64, two per tryte', help: 'A-Z a-z 0-9 + /' },
  base64dense: { name: 'Base 64, seven in three trytes', help: 'Also the start of every text that names its own packing' },
  bytes: { name: 'Bytes, seven in four trytes', help: 'Values of 8 bits, shown as Latin letters' },
};
/** The usual ones first. */
export const PACKING_CHOICE: readonly Packing[] = ['unicode', 'wide', 'ascii', 'upper', 'lower', 'digits', 'symbols', 'base64', 'base64dense', 'bytes'];

const CODES = 19683;
const HIGHEST = 9841;
const END = 16384;
const CHANGE = 16400;
const REPEAT = 17000;
const MOST_REPEATS = 2186;
/** A reader stops here: a repeat mark turns two trytes into thousands of characters. */
export const MOST_CHARACTERS = 1 << 20;

const toTryte = (code: number): number => (code > HIGHEST ? code - CODES : code);
const toCode = (tryte: number): number => (tryte < 0 ? tryte + CODES : tryte);
const isCharacter = (point: number): boolean => point >= 0 && point <= 0x10ffff && !(point >= 0xd800 && point <= 0xdfff);

/** Trytes that hold the first characters of a group. */
const trytesFor = (packing: Packing, count: number): number =>
  packing === 'base64dense' ? Math.min((count + 1) >> 1, 3) : packing === 'bytes' ? Math.floor((8 * count + 13) / 14) : KINDS[packing].trytes;

export interface Unpacked {
  text: string;
  /** Trytes that were read, the end included. */
  length: number;
  /** False when the memory ended before the text did, or when something stood there that has no meaning. */
  complete: boolean;
}

/** Reads a string. It never fails, because any memory can be looked at. A text that names its own packing starts in base64dense. */
export function unpack(trytes: ArrayLike<number>, packing: Packing): Unpacked {
  const pieces: string[] = [];
  let characters = 0;
  let at = 0;
  const add = (text: string): void => {
    pieces.push(text);
    characters += text.length;
  };
  /** end is where a counted run ends, or -1 for a text that ends with 0 or a mark. */
  const read = (start: Packing, end: number): boolean => {
    let now = start;
    let kind = KINDS[now];
    const limit = end < 0 ? trytes.length : end;
    let last = '';
    for (;;) {
      if (characters > MOST_CHARACTERS - MOST_REPEATS * 7) {
        return false;
      }
      if (at >= limit) {
        return end >= 0;
      }
      if (now === 'wide') {
        const point = at + 1 < limit ? trytes[at] + trytes[at + 1] * CODES : -1;
        if (!isCharacter(point)) {
          return false;
        }
        at += 2;
        if (point === 0 && end < 0) {
          return true;
        }
        add(String.fromCodePoint(point));
        continue;
      }
      const code = toCode(trytes[at]);
      if (code === 0 && end < 0) {
        at++;
        if (kind.group === 3 && last !== '') {
          // The blanks that filled up the last tryte are not part of the text.
          pieces.push(pieces.pop()!.trimEnd());
        }
        return true;
      }
      if (kind.marks && code > END) {
        if (code > REPEAT + 1 && code <= REPEAT + MOST_REPEATS && last !== '') {
          at++;
          add(last.repeat(code - REPEAT - 1));
          last = '';
          continue;
        }
        const next = PACKINGS[code - CHANGE];
        const count = trytes[at + 1];
        if (end >= 0 || next === undefined || at + 1 >= limit || count < 0 || at + 2 + count > limit) {
          return false;
        }
        at += 2;
        last = '';
        if (count === 0) {
          // To the end: this same loop reads on, so that a chain of changes does not use up the stack.
          now = next;
          kind = KINDS[now];
        } else if (!read(next, at + count)) {
          return false;
        }
        continue;
      }
      const group = readGroup(trytes, at, limit, now, end >= 0);
      if (!group) {
        return false;
      }
      last = group.text;
      add(last);
      at += group.size;
      if (group.ends) {
        at++;
        return end < 0 || at === end;
      }
    }
  };
  const complete = read(packing, -1);
  return { text: pieces.join(''), length: at, complete };
}

/** One group: as many trytes as it needs, and whether an end mark behind it says that it is not full. */
function readGroup(trytes: ArrayLike<number | null>, at: number, limit: number, packing: Packing, counted: boolean): { text: string; size: number; ends: boolean } | null {
  const kind = KINDS[packing];
  const codes: number[] = [];
  while (codes.length < kind.trytes && at + codes.length < limit) {
    const code = toCode(trytes[at + codes.length] ?? 0);
    if ((kind.marks && code > END) || (code === 0 && !counted)) {
      break;
    }
    codes.push(code);
  }
  const behind = at + codes.length;
  const left = kind.marks && behind < limit ? toCode(trytes[behind] ?? 0) - END : 0;
  const ends = left >= 1 && left < kind.group && trytesFor(packing, left) === codes.length;
  if (!ends && codes.length < kind.trytes) {
    return null;
  }
  const text = takeApart(codes, packing, ends ? left : kind.group);
  return text === null ? null : { text, size: codes.length, ends };
}

/** Null when a code has no meaning in this packing. */
function takeApart(codes: readonly number[], packing: Packing, count: number): string | null {
  const [code] = codes;
  const places: number[] = [0, 0, 0, 0, 0, 0, 0];
  let wanted = count;
  switch (packing) {
    case 'base64dense':
      if (codes.includes(0)) {
        return null;
      }
      codes.forEach((value, i) => {
        const piece = value - 1;
        places[2 * i] = (piece >> 6) & 63;
        places[2 * i + 1] = piece & 63;
        places[6] |= (piece >> 12) << (4 - 2 * i);
      });
      break;
    case 'bytes': {
      if (codes.includes(0)) {
        return null;
      }
      // 56 bits are more than a number holds exactly, so the bytes are cut out of neighbouring pieces.
      const piece = (i: number): number => (i < codes.length ? codes[i] - 1 : 0);
      for (let i = 0; i < 7; i++) {
        const first = Math.floor((8 * i) / 14);
        places[i] = (((piece(first) << 14) | piece(first + 1)) >> (20 - (8 * i - 14 * first))) & 255;
      }
      break;
    }
    case 'base64':
      if (code < 1 || code > 4096) {
        return null;
      }
      places[0] = (code - 1) >> 6;
      places[1] = (code - 1) & 63;
      break;
    case 'ascii':
      places[0] = code >> 7;
      places[1] = code & 127;
      if (places[0] < 1 || places[0] > 127) {
        return null;
      }
      wanted = places[1] === 0 ? 1 : count;
      break;
    case 'digits':
      if (code < 1 || code > 10_000) {
        return null;
      }
      return String(code - 1)
        .padStart(4, '0')
        .slice(0, count);
    case 'unicode':
      if (code > HIGHEST || !isCharacter(code)) {
        return null;
      }
      places[0] = code;
      break;
    default:
      places[0] = code % 27;
      places[1] = Math.floor(code / 27) % 27;
      places[2] = Math.floor(code / 729);
  }
  const { set } = KINDS[packing];
  return places
    .slice(0, wanted)
    .map((place) => (set === null ? String.fromCharCode(place) : set[place]))
    .join('');
}

/** A string in one packing, with its end. */
export function pack(text: string, packing: Packing): number[] {
  const { set, group, marks } = KINDS[packing];
  const [low, high] = RANGES[packing] ?? [0, 0];
  const places = Array.from(text, (character) => {
    const point = character.codePointAt(0)!;
    const place = set === null ? (point >= low && point <= high ? point : -1) : set.indexOf(character);
    if (place < 0) {
      const shown = point > 32 && point < 127 ? `'${character}'` : `U+${point.toString(16).toUpperCase().padStart(4, '0')}`;
      throw new Error(`${PACKING_NAMES[packing].name}: there is no character ${shown}.`);
    }
    return place;
  });
  const trytes: number[] = [];
  for (let i = 0; i < places.length; i += group) {
    const c = [...places.slice(i, i + group), 0, 0, 0, 0, 0, 0].slice(0, 7);
    const count = Math.min(group, places.length - i);
    switch (packing) {
      case 'base64dense':
        for (let k = 0; k < trytesFor(packing, count); k++) {
          trytes.push(toTryte(1 + 64 * c[2 * k] + c[2 * k + 1] + 4096 * ((c[6] >> (4 - 2 * k)) & 3)));
        }
        break;
      case 'bytes':
        for (let k = 0; k < trytesFor(packing, count); k++) {
          const first = Math.floor((14 * k) / 8);
          const bits = (c[first] << 16) | ((c[first + 1] ?? 0) << 8) | (c[first + 2] ?? 0);
          trytes.push(toTryte(1 + ((bits >> (10 - (14 * k - 8 * first))) & 16383)));
        }
        break;
      case 'base64':
        trytes.push(1 + 64 * c[0] + c[1]);
        break;
      case 'ascii':
        trytes.push(toTryte(128 * c[0] + c[1]));
        break;
      case 'digits':
        trytes.push(toTryte(1 + 1000 * c[0] + 100 * c[1] + 10 * c[2] + c[3]));
        break;
      case 'unicode':
        trytes.push(c[0]);
        break;
      case 'wide': {
        const high = Math.round(c[0] / CODES);
        trytes.push(c[0] - high * CODES, high);
        break;
      }
      default:
        if (c[0] + c[1] + c[2] === 0) {
          throw new Error('Three blanks fall into one tryte, and that would end the text.');
        }
        trytes.push(toTryte(c[0] + 27 * c[1] + 729 * c[2]));
    }
    if (count < group && marks && packing !== 'ascii') {
      return [...trytes, toTryte(END + count)];
    }
  }
  return [...trytes, ...(packing === 'wide' ? [0, 0] : [0])];
}

/** The scripts and signs that the screen can show, without marks that would sit on the letter before. Other numbers are no text. */
const CHARACTER = /[\u0020-\u007e\u00a0-\u02ff\u0370-\u0482\u048a-\u052f\u2010-\u2027\u2030-\u205e\u20a0-\u20c0\u2100-\u22ff\u2500-\u2671]/;
export const NO_CHARACTER = '·';

export function characterOf(point: number): string {
  const text = point < 0 ? '' : String.fromCodePoint(point);
  return CHARACTER.test(text) ? text : NO_CHARACTER;
}
/** In one line and with every character visible. */
export const visible = (text: string): string => Array.from(text, (character) => (/[\p{C}\p{M}]/u.test(character) ? NO_CHARACTER : character)).join('');

/** Trytes that are read together. */
export const trytesPerGroup = (packing: Packing): number => KINDS[packing].trytes;

/** Most characters that one tryte shows in a packing. */
export const mostPerTryte = (packing: Packing): number => (packing === 'wide' ? 2 : packing === 'base64dense' ? 3 : packing === 'bytes' ? 2 : KINDS[packing].group);

/**
 * What each tryte carries, for cells side by side. Where several trytes make a group, a group begins at `anchor`, the place where the
 * reader stands, and again behind every end. Null stands for a tryte that is not known.
 */
export function cellTexts(trytes: ArrayLike<number | null>, packing: Packing, anchor = 0): string[] {
  const kind = KINDS[packing];
  const cells: string[] = Array.from({ length: trytes.length }, () => '');
  const size = kind.trytes;
  const first = ((anchor % size) + size) % size;
  for (let at = 0; at < trytes.length; ) {
    const tryte = trytes[at];
    const behind = at < first ? first : at < anchor && at + size > anchor ? anchor : at + size;
    if (tryte === null) {
      at++;
    } else if (packing === 'wide') {
      if (behind - at === size) {
        const point = tryte + (trytes[at + 1] ?? 0) * CODES;
        cells[at] = point === 0 ? '' : isCharacter(point) ? visible(String.fromCodePoint(point)) : NO_CHARACTER;
      }
      at = behind;
    } else if (tryte === 0) {
      at++;
    } else if (kind.marks && toCode(tryte) > END) {
      cells[at] = markText(tryte, null) === null ? NO_CHARACTER : '#';
      at++;
    } else {
      const group = behind - at === size ? readGroup(trytes, at, trytes.length, packing, false) : null;
      if (group) {
        for (let i = 0; i < group.size; i++) {
          const part = size === 1 ? group.text : group.text.slice(2 * i, packing === 'base64dense' && i === 2 ? 7 : 2 * i + 2);
          cells[at + i] = Array.from(part, (character) => (kind.set === null ? characterOf(character.charCodeAt(0)) : character)).join('');
        }
        at += group.size;
      } else {
        cells[at++] = NO_CHARACTER;
        while (at < Math.min(behind, trytes.length) && trytes[at] !== 0 && trytes[at] !== null && !(kind.marks && toCode(trytes[at]!) > END)) {
          cells[at++] = NO_CHARACTER;
        }
      }
    }
  }
  return cells;
}

const SHORT: Record<Packing, string> = {
  base64dense: 'dense base 64',
  base64: 'base 64',
  lower: 'small letters',
  upper: 'capital letters',
  ascii: 'ASCII',
  unicode: 'Unicode',
  bytes: 'bytes',
  digits: 'digits',
  symbols: 'digits and signs',
  wide: 'Unicode in words',
};

/** What a mark says, or null for a tryte that is none. `next` is the tryte behind it. */
export function markText(tryte: number, next: number | null): string | null {
  const code = toCode(tryte);
  if (code > END && code <= END + 6) {
    return `Mark: the end, the last group has only ${code - END} ${code === END + 1 ? 'character' : 'characters'}`;
  }
  const packing = PACKINGS[code - CHANGE];
  if (packing) {
    return `Mark: ${SHORT[packing]} ${next === null || next < 0 ? 'from here' : next === 0 ? 'until the end' : next === 1 ? 'in the next tryte' : `in the next ${next} trytes`}`;
  }
  return code > REPEAT + 1 && code <= REPEAT + MOST_REPEATS ? `Mark: the group before it, ${code - REPEAT} times` : null;
}
