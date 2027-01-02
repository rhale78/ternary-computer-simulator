import { useEffect, useRef, useState } from 'react';
import { useNavigation } from '../app/navigation';
import { changeSettings, useSettings } from '../app/settings';
import { PaneActions } from '../app/Workspace';
import { Button, Toggle } from '../design';
import { perform } from '../lessons/run';
import { connection } from '../net/client';
import type { Trit } from '../net/protocol';
import { useBlocks, useMachine } from '../net/stores';
import { Bank } from './Bank';
import { Counters } from './Counters';
import { PAD_PINS } from './gamepad';
import { add, BANK, CONTACTS, moved, pinName, type Outside, type Sample } from './model';
import './pins.css';

/** What the strips show: so many seconds at the clock that was set, but never less than a few cycles. */
const SECONDS = 6;
const NOMINAL_HZ = 5_000_000;
const FEWEST_CYCLES = 27;

const open = (path: string): void => useNavigation.getState().showCircuit(path, true);
const start = (program: string): void => void perform([{ do: 'type', text: `\\SAMPLES\\${program}` }]);

/** The test bench at the header J10: switches and lamps on 18 pins, and what the three counters do on theirs. */
export default function PinsView() {
  useBlocks(['devices', 'status'], 30);
  const devices = useMachine((state) => state.devices);
  const viewer = useMachine((state) => state.viewer);
  const powered = useMachine((state) => state.status?.powered ?? true);
  const clockHz = useMachine((state) => state.status?.clockHz ?? 0);
  const [springs, setSprings] = useState(false);
  const gamepad = useSettings((state) => state.gamepad);
  const span = Math.max(FEWEST_CYCLES, SECONDS * (clockHz > 0 ? clockHz : NOMINAL_HZ));
  const samples = useSamples(span);

  // Two switches can move before the server has answered to the first.
  const latest = useRef<Outside | undefined>(undefined);
  useEffect(() => {
    latest.current = devices?.pins.outside;
  }, [devices]);
  const move = (contact: number, level: Trit | null): void => {
    const levels = moved(latest.current, contact, level);
    latest.current = levels;
    connection.send({ t: 'pins', levels });
  };
  const outside = devices?.pins.outside;

  return (
    <div className="on-film pins-view">
      <PaneActions>
        <Button size="s" onClick={() => open('u18')} tip="U18, the chip behind the 18 pins">
          Open the pins chip
        </Button>
        <Button size="s" onClick={() => open('u17')} tip="U17, three counters">
          Open the counters chip
        </Button>
      </PaneActions>
      <div className="pins-try">
        <h2>Try this</h2>
        <ul>
          <li>
            <Button size="s" disabled={viewer || !powered} onClick={() => start('LIGHTS')}>
              Start LIGHTS
            </Button>
            <p>A light runs along bank A. Put B0 on - and it runs the other way, on + and it turns again. B1 makes it faster or slower.</p>
          </li>
          <li>
            <Button size="s" disabled={viewer || !powered} onClick={() => start('PULSE')}>
              Start PULSE
            </Button>
            <p>Counter 0 makes two pulses in a second and the program only changes their width. Counter +1 counts them.</p>
          </li>
          <li>
            <Button size="s" disabled={viewer || !powered} onClick={() => connection.send({ t: 'text', text: ' ' })}>
              Press the space bar
            </Button>
            <p>Any key ends both programs. Their pins are inputs again then, and their counters stand still.</p>
          </li>
        </ul>
        <p className="pins-note">
          The pins stand on the header J10 at the right edge of the board. The switches are outside the computer, so they keep their place when it starts again.
        </p>
      </div>
      <div className="on-board pins-bench">
        <div className="pins-tools">
          <Toggle label="Switches spring back" checked={springs} onChange={setSprings} />
          <Toggle label="Gamepad on bank B" checked={gamepad} onChange={(on) => changeSettings({ gamepad: on })} />
          <Button size="s" disabled={viewer || !outside?.some((level) => level !== null)} onClick={() => connection.send({ t: 'pins', levels: new Array(CONTACTS).fill(null) })}>
            Take all wires off
          </Button>
          <p>
            {springs
              ? 'A switch keeps its level only as long as you hold it, then it goes back.'
              : 'A switch stays where you put it. With no wire, an input is pulled to 0.'}
          </p>
        </div>
        {gamepad && (
          <div className="pins-pad">
            <p>Plug a gamepad into your computer and press one of its buttons. Until then the browser does not say that it is there.</p>
            <dl>
              {PAD_PINS.map((what, i) => (
                <div key={what}>
                  <dt>{pinName(BANK + i)}</dt>
                  <dd>{what}</dd>
                </div>
              ))}
            </dl>
          </div>
        )}
        <div className="pins-banks">
          <Bank first={0} registers={devices?.pins.banks[0]} outside={outside} springs={springs} disabled={viewer} onMove={move} />
          <Bank first={BANK} registers={devices?.pins.banks[1]} outside={outside} springs={springs} disabled={viewer} onMove={move} />
        </div>
        <Counters registers={devices?.counters} outside={outside} samples={samples} span={span} springs={springs} disabled={viewer} onMove={move} />
      </div>
    </div>
  );
}

/** The pins of the counters at every look, as many as fit into the strips. */
function useSamples(span: number): Sample[] {
  const [samples, setSamples] = useState<Sample[]>([]);
  useEffect(
    () =>
      useMachine.subscribe((state, last) => {
        if (state.devices && state.devices !== last.devices) {
          const sample: Sample = { cycles: state.status?.cycles ?? 0, list: state.devices.counters.list };
          setSamples((before) => add(before, sample, span));
        }
      }),
    [span],
  );
  return samples;
}
