import { Button, Dialog, KeyHint, TritText } from '../design';
import { openBare } from '../debugger/bare/bare';
import { changeSettings } from './settings';

const KEYS: [string, string][] = [
  ['F8', 'Run or pause'],
  ['F9', 'One step, as long as the step menu says'],
  ['Shift+F9', 'One instruction back'],
  ['Alt+1', 'Go to level 1, the screen; Alt+8 goes to the transistors'],
  ['Ctrl+Alt', 'Leave the TernDOS screen, which otherwise gets every key'],
  ['Ctrl+Shift+C', 'Copy the text of the whole TernDOS screen'],
  ['Shift+drag', 'Copy a rectangle of it'],
  ['Ctrl+Shift+V', 'Type the clipboard into TernDOS'],
  ['F1', 'This help'],
];

export function HelpDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  return (
    <Dialog open={open} onClose={onClose} title="Help" wide>
      <div className="help-page">
        <section>
          <h3>What this is</h3>
          <p>
            TERN-1 is a computer that counts in threes. Its smallest unit, the trit, is a voltage below, at or above zero, written -, 0 and +. Everything you
            see comes from one simulated machine: the operating system on its screen, the processor it runs on, the gates of that processor and the transistors
            of those gates.
          </p>
          <p>
            The line at the bottom always says what was really computed. A whole processor computed gate by gate is much slower than its programs need, so
            programs normally run on a fast engine and the circuits you look at are computed for real moments of the running program.
          </p>
          <h3>Colours</h3>
          <dl className="legend">
            <dt>
              <TritText value="+" />
            </dt>
            <dd>plus, 5 volts</dd>
            <dt>
              <TritText value="0" />
            </dt>
            <dd>zero, 0 volts</dd>
            <dt>
              <TritText value="-" />
            </dt>
            <dd>minus, 5 volts below zero</dd>
            <dt>
              <TritText value="~" />
            </dt>
            <dd>floating, nothing drives the wire</dd>
            <dt>
              <TritText value="!" />
            </dt>
            <dd>conflict, two drivers disagree</dd>
          </dl>
          <p>Red and blue mean a live value everywhere. Gold marks what is selected.</p>
        </section>
        <section>
          <h3>Keys</h3>
          <table className="key-table">
            <tbody>
              {KEYS.map(([keys, text]) => (
                <tr key={keys}>
                  <th scope="row">
                    <KeyHint keys={keys} />
                  </th>
                  <td>{text}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <h3>Numbers</h3>
          <p>
            Every number field reads <code>42</code>, trits as <code>0t1T0</code> or <code>0t+-0</code>, base 27 as <code>0z01M</code>, hexadecimal as{' '}
            <code>0x1F</code> and characters as <code>'A'</code>.
          </p>
          <h3>Your own machine code</h3>
          <p>A program can have the computer to itself, without TernDOS, so that you can step through it from the first instruction.</p>
          <p>
            <Button
              size="s"
              onClick={() => {
                onClose();
                openBare();
              }}
            >
              Open the bare machine
            </Button>
          </p>
          <Button
            size="s"
            onClick={() => {
              changeSettings({ welcomed: false });
              onClose();
            }}
          >
            Show the three first things to try
          </Button>
        </section>
      </div>
    </Dialog>
  );
}
