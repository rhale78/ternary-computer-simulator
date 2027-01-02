import { create } from 'zustand';
import type { NumberFormat } from '../design/number';
import type { Wheel } from '../design/pan';
import { PACKINGS, type Packing } from '../text/packed';
import type { ScopeChoice } from '../scope/store';
import { load, save, whenSavedElsewhere } from './storage';

export interface Settings {
  /** Notation used wherever a view does not have its own choice. */
  numberFormat: NumberFormat;
  /** How the memory view reads text. */
  memoryPacking: Packing;
  /** Curved light, scan lines and glow on the TernDOS screen. */
  tube: boolean;
  /** auto: whole pixels when they fill the pane well, otherwise the full pane. */
  scaling: 'auto' | 'whole' | 'fill';
  /** What the mouse wheel does over a drawing. */
  wheel: Wheel;
  sound: boolean;
  /** 0 to 1. */
  volume: number;
  railOpen: boolean;
  /** Pane sizes per arrangement, such as "screen,explorer". */
  paneSizes: Record<string, number[]>;
  /** The three first things to try were closed. */
  welcomed: boolean;
  /** The card under the listing that explains the present instruction. */
  instructionCard: boolean;
  /** Signals and event of the logic analyser; null until the user changes something there. */
  scope: ScopeChoice | null;
  /** A gamepad moves the pins of bank B at the header J10. */
  gamepad: boolean;
}

const DEFAULTS: Settings = {
  numberFormat: 'decimal',
  memoryPacking: 'unicode',
  tube: false,
  scaling: 'auto',
  wheel: 'zoom',
  sound: true,
  volume: 0.5,
  railOpen: true,
  paneSizes: {},
  welcomed: false,
  instructionCard: true,
  scope: null,
  gamepad: false,
};

const ALLOWED: { [K in keyof Settings]: (value: Settings[K]) => boolean } = {
  numberFormat: (value) => ['decimal', 'trits', 'base27'].includes(value),
  memoryPacking: (value) => PACKINGS.includes(value),
  tube: (value) => typeof value === 'boolean',
  scaling: (value) => ['auto', 'whole', 'fill'].includes(value),
  wheel: (value) => ['zoom', 'scroll'].includes(value),
  sound: (value) => typeof value === 'boolean',
  volume: (value) => typeof value === 'number' && value >= 0 && value <= 1,
  railOpen: (value) => typeof value === 'boolean',
  paneSizes: (value) => typeof value === 'object' && value !== null && Object.values(value).every((sizes) => Array.isArray(sizes) && sizes.every((size) => size > 0)),
  welcomed: (value) => typeof value === 'boolean',
  instructionCard: (value) => typeof value === 'boolean',
  scope: (value) =>
    value === null ||
    (typeof value === 'object' &&
      Array.isArray(value.signals) &&
      value.signals.every((signal) => typeof signal?.path === 'string' && typeof signal.port === 'string') &&
      typeof value.trigger?.kind === 'string' &&
      typeof value.cycles === 'number' &&
      typeof value.before === 'number'),
  gamepad: (value) => typeof value === 'boolean',
};

/** What is stored may be old or damaged; every value that makes no sense goes back to its default. */
function read(): Settings {
  const found = load('settings', DEFAULTS);
  const keep = <K extends keyof Settings>(key: K): void => {
    if (!ALLOWED[key](found[key])) {
      found[key] = DEFAULTS[key];
    }
  };
  (Object.keys(DEFAULTS) as (keyof Settings)[]).forEach(keep);
  return found;
}

export const useSettings = create<Settings>(read);
whenSavedElsewhere('settings', () => useSettings.setState(read()));

export function changeSettings(change: Partial<Settings>): void {
  useSettings.setState(change);
  save('settings', useSettings.getState());
}
