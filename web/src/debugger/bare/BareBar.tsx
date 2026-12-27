import { useEffect, useState, type ComponentType } from 'react';
import { Button } from '../../design';
import { toast } from '../../design/Toast';
import { useMachine } from '../../net/stores';
import { closeBare, leaveBare, loadAgain, openBare, useBare } from './bare';
import { placeOf } from './model';
import './bare.css';

/** Stands above the work as long as a program has the machine to itself. */
export function BareBar() {
  // The place of the program only changes with the program, so the text can stand for the whole object.
  const place = useMachine(({ status }) => (status?.bare ? placeOf(status.bare) : null));
  const name = useMachine(({ status }) => status?.bare?.name);
  const wasOn = useMachine(({ status }) => status?.bare?.wasOn ?? true);
  const viewer = useMachine((state) => state.viewer);
  if (place === null) {
    return null;
  }
  return (
    <section className="bare-bar on-film" aria-label="Bare machine">
      <p>
        <strong>Bare machine.</strong> {name} has the computer to itself: {place}.{' '}
        <span className="bare-bar-rest">{wasOn ? 'TernDOS waits as you left it.' : 'TernDOS was switched off.'}</span>
      </p>
      {!viewer && (
        <>
          <Button size="s" tip="Empty the memory, load the program again and stand before its first instruction" onClick={() => void loadAgain()}>
            Load again
          </Button>
          <Button size="s" onClick={openBare}>
            Change program
          </Button>
          <Button size="s" variant="main" onClick={() => void leaveBare()}>
            Back to TernDOS
          </Button>
        </>
      )}
    </section>
  );
}

/** Fetches the dialog when it is opened for the first time. */
export function BareMachine() {
  const open = useBare((state) => state.open);
  const [Dialog, setDialog] = useState<ComponentType<{ open: boolean; onClose: () => void }> | null>(null);
  useEffect(() => {
    if (open && !Dialog) {
      import('./BareDialog').then(
        (module) => setDialog(() => module.default),
        () => {
          closeBare();
          toast({ level: 'error', text: 'The dialog could not be opened. Reload the page and try again.' });
        },
      );
    }
  }, [open, Dialog]);
  return Dialog && <Dialog open={open} onClose={closeBare} />;
}
