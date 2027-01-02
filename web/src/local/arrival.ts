import { create } from 'zustand';

/** How far the machine is, for the first moments of a page that has it in itself. null: it runs. */
export const useArrival = create<{ text: string; done: number; failed: boolean } | null>(() => ({ text: 'Loading the machine', done: 0, failed: false }));

/** What the visitor has to know about their files as long as it is so. asides: drives that did not fit onto a new version. */
export const useDriveState = create<{ unsaved: string | null; asides: number }>(() => ({ unsaved: null, asides: 0 }));
