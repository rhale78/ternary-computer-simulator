import { create } from 'zustand';
import { IN_PAGE } from '../local/mode';
import { startDiagnostics } from './diagnostics';

/**
 * The gate for everything this page does that the user did not ask for. Rules: docs/spec/06-web.md, "Diagnostics and consent".
 * Raise the version when a category gets a new meaning; everybody is then asked again.
 */
const KEY = 'ternarysim.consent';
const VERSION = 1;
const DAY = 86_400_000;
const LIFETIME = 365 * DAY;

export type Category = 'diagnostics' | 'advertising';

interface ConsentRecord {
  version: number;
  decidedAt: string;
  categories: Record<Category, boolean>;
}

interface Consent {
  record: ConsentRecord | null;
  /** The browser sends Global Privacy Control, which counts as Reject. */
  signal: boolean;
  /** The question is on the screen. */
  asking: boolean;
}

/** A date in the future would never expire, so it does not count. A day of tolerance covers a corrected clock. */
function isFresh(record: ConsentRecord): boolean {
  const age = Date.now() - Date.parse(record.decidedAt);
  return age > -DAY && age < LIFETIME;
}

function read(): ConsentRecord | null {
  try {
    const record = JSON.parse(localStorage.getItem(KEY) ?? 'null') as ConsentRecord | null;
    const complete = record?.version === VERSION && typeof record.categories?.diagnostics === 'boolean' && typeof record.categories.advertising === 'boolean';
    return complete && isFresh(record) ? record : null;
  } catch {
    return null;
  }
}

export const useConsent = create<Consent>(() => ({ record: null, signal: false, asking: false }));

export function allows(category: Category): boolean {
  const { record, signal } = useConsent.getState();
  return !signal && record?.categories[category] === true;
}

let stopDiagnostics: (() => void) | null = null;

function apply(): void {
  if (allows('diagnostics')) {
    stopDiagnostics ??= startDiagnostics();
  } else {
    stopDiagnostics?.();
    stopDiagnostics = null;
    if (IN_PAGE) {
      // There the reports lie in this browser, and Reject means those from before, too.
      void import('../local/reports').then(({ forgetReports }) => forgetReports()).catch(() => undefined);
    }
  }
}

function use(record: ConsentRecord | null): void {
  useConsent.setState({ record, asking: record === null });
  apply();
}

/** Reads the earlier answer and the privacy signal, and asks when there is no valid answer. Called once, before the first paint. */
export function startConsent(): void {
  useConsent.setState({ signal: 'globalPrivacyControl' in navigator && navigator.globalPrivacyControl === true });
  use(read());
  // One answer counts for every open tab at once: a Reject over there must stop the reports over here.
  window.addEventListener('storage', (event) => {
    if (event.key === KEY || event.key === null) {
      use(read());
    }
  });
  // A page may stay open for longer than its answer is valid.
  setInterval(() => {
    const { record } = useConsent.getState();
    if (record && !isFresh(record)) {
      use(null);
    }
  }, DAY / 24);
}

/** There is no advertising in this app, so accepting never turns that category on. */
export function decide(accepted: boolean): void {
  const diagnostics = accepted && !useConsent.getState().signal;
  const record: ConsentRecord = {
    version: VERSION,
    decidedAt: new Date().toISOString(),
    categories: { diagnostics, advertising: false },
  };
  try {
    localStorage.setItem(KEY, JSON.stringify(record));
  } catch {
    // Without storage the answer holds until the page closes, and the question comes back next time.
  }
  use(record);
}

export const askAgain = (): void => useConsent.setState({ asking: true });
