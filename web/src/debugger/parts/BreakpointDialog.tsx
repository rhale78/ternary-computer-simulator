import { useEffect, useState } from 'react';
import { Button, Dialog, Toggle } from '../../design';
import type { Breakpoint } from '../../net/protocol';
import { useMachine } from '../../net/stores';
import { times } from '../model/words';
import { addBreakpoint, changeBreakpoint, removeBreakpoint } from '../breakpoints';

/** The breakpoint of one address: condition, on or off, remove. */
export function BreakpointDialog({ place, onClose }: { place: { address: number; file: string | null; line: number | null; name: string } | null; onClose: () => void }) {
  const known = useMachine((state) => state.breakpoints.find((item) => item.kind === 'code' && item.address === place?.address));
  const [condition, setCondition] = useState('');
  const [enabled, setEnabled] = useState(true);
  const [failed, setFailed] = useState<string | null>(null);
  useEffect(() => {
    setCondition(known?.condition ?? '');
    setEnabled(known?.enabled ?? true);
    setFailed(known?.error ?? null);
  }, [place]);
  if (!place) {
    return null;
  }
  const save = async (): Promise<void> => {
    const wanted: Partial<Breakpoint> = { condition: condition.trim(), enabled, address: place.address, file: place.file, line: place.line };
    await (known ? changeBreakpoint(known.id, wanted) : addBreakpoint(wanted));
    const now = useMachine.getState().breakpoints.find((item) => item.kind === 'code' && item.address === place.address);
    if (now?.error) {
      setFailed(now.error);
    } else {
      onClose();
    }
  };
  return (
    <Dialog
      open
      onClose={onClose}
      title={`Breakpoint at ${place.name}`}
      actions={
        <>
          {known && (
            <Button
              variant="danger"
              onClick={() => {
                void removeBreakpoint(known.id);
                onClose();
              }}
            >
              Remove
            </Button>
          )}
          <Button variant="main" onClick={() => void save()}>
            {known ? 'Save' : 'Set breakpoint'}
          </Button>
        </>
      }
    >
      <div className="stop-form">
        <label>
          Stop only if
          <input
            className="field code"
            value={condition}
            placeholder="always"
            spellCheck={false}
            autoFocus
            aria-invalid={failed !== null}
            onChange={(event) => {
              setCondition(event.target.value);
              setFailed(null);
            }}
            onKeyDown={(event) => event.key === 'Enter' && void save()}
          />
        </label>
        {failed && (
          <p role="alert" className="wrong">
            {failed}
          </p>
        )}
        <p className="help">
          Registers, numbers and the operators of C. The name of a variable is its address; in square brackets it is what the variable holds. For example{' '}
          <code>A &gt; 5 &amp;&amp; [swaps] == 3</code>
        </p>
        <Toggle label="Switched on" checked={enabled} onChange={setEnabled} />
        {known && <p className="help">Stopped here {times(known.hits)}.</p>}
      </div>
    </Dialog>
  );
}
