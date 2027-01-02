import { useBlocks, useMachine } from '../net/stores';
import { GatewaySign } from '../gateway/GatewaySign';
import { classes, Button, Slot } from '../design';
import { IN_PAGE } from '../local/mode';
import { askAgain, decide, useConsent } from './consent';
import { honestLine, inSlots } from './moment';
import { useSnapshot } from './rail/useMoment';

/** Says how much of what is on the screen was really computed, and by what. */
export function Footer({ onHelp }: { onHelp: () => void }) {
  useBlocks(['status'], 4);
  const connected = useMachine((state) => state.connected);
  const snapshot = useSnapshot();
  const line = honestLine(snapshot?.status ?? null, connected);
  return (
    <footer className="foot">
      <p className={classes('honest', !connected && 'honest-lost')}>
        {inSlots(line).map(({ text, room }, i) => (room === 0 ? text : <Slot key={i} ch={room} align="end">{text}</Slot>))}
      </p>
      <GatewaySign />
      <button type="button" className="link" onClick={askAgain}>
        Privacy choices
      </button>
      <button type="button" className="link" onClick={onHelp}>
        Help
      </button>
    </footer>
  );
}

export function ConsentBar() {
  const { asking, signal, record } = useConsent();
  if (!asking) {
    return null;
  }
  return (
    <section className="consent on-film" aria-label="Privacy choice">
      <div>
        <strong>{IN_PAGE ? 'May this page keep a list of its frame rate and its errors?' : 'May this page report its frame rate and its errors?'}</strong>
        <p>
          {signal
            ? 'Your browser sends the Global Privacy Control signal, so this is already rejected and stays off.'
            : IN_PAGE
              ? 'They are only kept in this browser, so that you can look at them when you want to tell somebody about a fault. This page sends nothing to anybody. Reject deletes them.'
              : 'The reports go to the TernarySim server on your own computer and help to find what is slow or broken. No other data, no other place, no advertising.'}
        </p>
      </div>
      <Button onClick={() => decide(false)} pressed={signal || record?.categories.diagnostics === false}>
        Reject
      </Button>
      <Button onClick={() => decide(true)} disabled={signal} pressed={!signal && record?.categories.diagnostics === true}>
        Accept
      </Button>
    </section>
  );
}
