import type { Circuit } from './circuit';

/** The contacts of the header J10 as the parts 'frompin' and 'topin' count them: A0 to A8, B0 to B8, then the counters -1, 0 and +1. */
export const BANK = 9;
export const PINS = 18;
export const CONTACTS = PINS + 3;

export const isContact = (type: string): boolean => type === 'frompin' || type === 'topin';

/** Short enough for the part itself. */
export const contactName = (contact: number): string => (contact < PINS ? `${contact < BANK ? 'A' : 'B'}${contact % BANK}` : `C${['\u22121', '0', '+1'][contact - PINS]}`);

/** In a sentence: the pin A0. */
export const contactCall = (contact: number): string => (contact < PINS ? `pin ${contactName(contact)}` : `counter ${['-1', '0', '+1'][contact - PINS]}`);

/** For the list to choose from. */
export function contactWords(contact: number, type: string): string {
  return contact < PINS ? `Pin ${contactName(contact)}` : `Counter ${['-1', '0', '+1'][contact - PINS]}, ${type === 'frompin' ? 'OUT' : 'IN'}`;
}

/** The next one that no part of this kind has yet: programs mostly write to bank A and read from bank B. */
export function freshContact(circuit: Circuit, type: string): number {
  const used = new Set(circuit.parts.filter((part) => part.type === type).map((part) => part.value));
  const first = type === 'topin' ? BANK : 0;
  for (let i = 0; i < CONTACTS; i++) {
    const contact = i < PINS ? (first + i) % PINS : i;
    if (!used.has(contact)) {
      return contact;
    }
  }
  return first;
}
