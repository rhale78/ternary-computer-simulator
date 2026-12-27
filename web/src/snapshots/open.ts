import { create } from 'zustand';

/** Whether the dialog is open. Anything in the app may open it. */
export const useSavedMoments = create<{ open: boolean }>(() => ({ open: false }));

export const openSavedMoments = (): void => useSavedMoments.setState({ open: true });
export const closeSavedMoments = (): void => useSavedMoments.setState({ open: false });
