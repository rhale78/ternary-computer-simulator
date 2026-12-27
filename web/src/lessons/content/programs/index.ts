import type { BareRequest } from '../../../net/protocol';
import carry from './CARRY.ASM?raw';

/** Programs for the bare machine that belong to a lesson. The samples of os/bare come from the server. */
export const PROGRAMS: Record<string, Pick<BareRequest, 'text' | 'from'>> = {
  // It needs a disk, and only a machine that starts from one has it.
  'CARRY.ASM': { text: carry, from: 'disk' },
};
