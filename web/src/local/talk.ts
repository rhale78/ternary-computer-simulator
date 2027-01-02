/** What the page and the worker with the machine say to each other. */
export type ToWorker =
  | { t: 'message'; json: string }
  | { t: 'ask'; id: number; method: string; address: string; body: string }
  | { t: 'download'; id: number; path: string; form: string }
  /** The page goes away or into the background: save now. */
  | { t: 'save' }
  | { t: 'takeMoment'; id: number }
  | { t: 'loadMoment'; id: number; moment: Uint8Array; run: boolean };

export type FromWorker =
  /** Under way to a running machine: a word about it, and how much is there, from 0 to 1. */
  | { t: 'progress'; text: string; done: number }
  | { t: 'open' }
  | { t: 'failed'; text: string }
  /** Files of this visit are not saved, for this reason, or null: they are again. */
  | { t: 'unsaved'; text: string | null }
  | { t: 'event'; json: string }
  | { t: 'frame'; bytes: ArrayBuffer }
  | { t: 'answer'; id: number; status: number; body: unknown }
  | { t: 'file'; id: number; trits: boolean; bytes: ArrayBuffer };
