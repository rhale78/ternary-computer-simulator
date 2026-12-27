import { useEffect, useState } from 'react';
import { XIcon } from '@phosphor-icons/react/dist/csr/X';
import { Button, formatHz, IconButton } from '../design';
import { connection } from '../net/client';
import { useMachine } from '../net/stores';
import { useConsent } from './consent';
import { useNavigation } from './navigation';
import { changeSettings, useSettings } from './settings';

/** Three first things to try, once. It waits for the privacy question, so that a first visit asks one thing at a time. */
export function Welcome() {
  const seen = useSettings((settings) => settings.welcomed);
  const asking = useConsent((state) => state.asking);
  const powered = useMachine((state) => state.status?.powered ?? false);
  const [tried, setTried] = useState<readonly number[]>([]);
  /** The clock before the third hint slowed it down. */
  const [before, setBefore] = useState<number | null>(null);
  const viewer = useMachine((state) => state.viewer);
  const show = !seen && !asking && !viewer;

  useEffect(() => {
    document.documentElement.toggleAttribute('data-welcome', show);
    return () => document.documentElement.removeAttribute('data-welcome');
  }, [show]);

  if (!show) {
    return null;
  }
  const things = [
    {
      title: 'Use it',
      text: 'It is a complete computer. Click its screen and type, or let this button type DIR for you.',
      button: 'Type DIR',
      run: () => {
        useNavigation.getState().show('screen');
        connection.send({ t: 'text', text: 'DIR\r' });
      },
    },
    {
      title: 'Look inside',
      text: 'The eight bands show one moment on eight levels, from the screen to the transistors. Click any of them.',
      button: 'Open the board',
      run: () => useNavigation.getState().showCircuit(''),
    },
    {
      title: 'Slow it down',
      text:
        before === null
          ? 'The clock goes down to one cycle per second, slow enough to watch electrons.'
          : 'Now the circuits are easy to follow, but TernDOS takes minutes for one key press.',
      button: before === null ? 'Set 10 Hz' : before === 0 ? 'Back to full speed' : `Back to ${formatHz(before)}`,
      run: () => {
        connection.send({ t: 'clock', hz: before ?? 10 });
        setBefore(before === null ? (useMachine.getState().status?.clockHz ?? 0) : null);
      },
    },
  ];
  return (
    <section className="welcome on-film" aria-label="Three things to try">
      <ol>
        {things.map((thing, i) => (
          <li key={thing.title} className={tried.includes(i) ? 'tried' : undefined}>
            <div>
              <strong>{thing.title}</strong>
              <p>{thing.text}</p>
            </div>
            <Button
              size="s"
              disabled={!powered}
              onClick={() => {
                thing.run();
                setTried([...new Set([...tried, i])]);
              }}
            >
              {thing.button}
            </Button>
          </li>
        ))}
      </ol>
      <IconButton size="s" label="Close these hints" icon={<XIcon size={14} />} onClick={() => changeSettings({ welcomed: true })} />
    </section>
  );
}
