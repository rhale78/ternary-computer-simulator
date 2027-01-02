import { browserKeep, type Keep } from './keep';

/**
 * Reports of a page without a server. There is nobody to send them to: they stay in this browser, for a fault that the user wants to describe. Only
 * app/diagnostics.ts makes them, and only after Accept; Reject deletes them (app/consent.ts).
 */
const REPORTS = 'diagnostics';
/** So many stay, the newest ones. */
const MOST = 50;

export async function keepReport(report: object, keep: Keep = browserKeep): Promise<void> {
  const before = ((await keep.get(REPORTS)) ?? []) as unknown[];
  await keep.put(REPORTS, [...before, { at: new Date().toISOString(), ...report }].slice(-MOST));
}

export async function forgetReports(keep: Keep = browserKeep): Promise<void> {
  if (await keep.get(REPORTS)) {
    await keep.put(REPORTS, null);
  }
}
