import { formatBase27 } from '../../design/number';
import type { ImageDto, NetRole } from '../../net/protocol';
import { placeOfAddress } from '../../debugger/model/regions';
import { textValue } from '../ui/nets';
import { carriesInstruction, instructionText } from './instruction';

/** A value on a wire, ready to be written down. */
export interface ValueFacts {
  signs: string;
  /** Null while some trit has no valid level. */
  decimal: string | null;
  base27: string | null;
  /** One trit: its voltage. Otherwise what is wrong with the levels. */
  note: string | null;
  /** Numbers within the number: the trytes of a word, the instruction, the place of an address. The names depend on the wire only, not on its levels. */
  parts: { name: string; text: string }[];
}

const VOLTS: Readonly<Record<string, string>> = { '+': '+5 V', '0': '0 V', '-': '-5 V', '~': 'floating: nobody drives it', '!': 'conflict: two parts fight over it', '?': 'has a value that this page does not know' };

/** Trits, lowest first, of which a test is true, as words: "trits 9 to 17". */
function which(signs: string, test: (sign: string) => boolean): string {
  const at = [...signs].reverse().flatMap((sign, i) => (test(sign) ? [i] : []));
  const together = at.at(-1)! - at[0]! === at.length - 1;
  return at.length === 1 ? `trit ${at[0]!}` : together ? `trits ${at[0]!} to ${at.at(-1)!}` : `${at.length} of ${signs.length} trits`;
}

/** @param about What the wire is, as far as it changes how the value is read. */
export function valueFacts(signs: string, about: { own: string; role: NetRole; whole: boolean }, images: readonly ImageDto[] = []): ValueFacts {
  const value = textValue(signs);
  if (signs.length === 1) {
    return { signs, decimal: null, base27: null, note: VOLTS[signs] ?? null, parts: [] };
  }
  const facts: ValueFacts = {
    signs,
    decimal: value === null ? null : value.toLocaleString('en-US'),
    base27: value === null ? null : formatBase27(value, Math.ceil(signs.length / 3)),
    note: null,
    parts: [],
  };
  if (signs.includes('!')) {
    facts.note = `conflict on ${which(signs, (sign) => sign === '!')}: two parts drive it against each other`;
  } else if (signs.includes('?')) {
    facts.note = VOLTS['?']!;
  } else if (signs.includes('~')) {
    facts.note = /^~+$/.test(signs) ? 'floating: nobody drives it' : `${which(signs, (sign) => sign === '~')} floating: nobody drives ${signs.split('~').length === 2 ? 'it' : 'them'}`;
  }
  const trytes = signs.length / 9;
  if (about.whole && signs.length === 27) {
    const tryte = (i: number): string => textValue(signs.slice(27 - 9 * (i + 1), 27 - 9 * i))?.toLocaleString('en-US') ?? 'floating';
    const word = textValue(signs.slice(9));
    facts.parts.push({ name: 'Trytes 0, 1, 2', text: [0, 1, 2].map(tryte).join(' | ') });
    if (carriesInstruction(about.own)) {
      const text = instructionText(signs);
      facts.parts.push({ name: 'Instruction', text: text ?? (value === null ? 'none' : 'not an instruction') });
    } else {
      facts.parts.push({ name: 'As a word', text: word?.toLocaleString('en-US') ?? 'floating' });
    }
  } else if (about.whole && trytes === 2) {
    if (about.role === 'address') {
      facts.parts.push({ name: 'Points at', text: value === null ? 'nothing' : placeOfAddress(value, images, null, 0) });
    } else {
      facts.parts.push({ name: 'Trytes 0, 1', text: [signs.slice(9), signs.slice(0, 9)].map((s) => textValue(s)?.toLocaleString('en-US') ?? 'floating').join(' | ') });
    }
  }
  return facts;
}
