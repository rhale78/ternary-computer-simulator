import { useEffect, useState, type ComponentType } from 'react';
import { toast } from '../design/Toast';
import { closeSavedMoments, useSavedMoments } from './open';

/** Fetches the dialog when it is opened for the first time. */
export function SavedMoments() {
  const open = useSavedMoments((state) => state.open);
  const [Dialog, setDialog] = useState<ComponentType<{ open: boolean; onClose: () => void }> | null>(null);
  useEffect(() => {
    if (open && !Dialog) {
      import('./MomentsDialog').then(
        (module) => setDialog(() => module.default),
        () => {
          closeSavedMoments();
          toast({ level: 'error', text: 'The saved moments could not be opened. Reload the page and try again.' });
        },
      );
    }
  }, [open, Dialog]);
  return Dialog && <Dialog open={open} onClose={closeSavedMoments} />;
}
