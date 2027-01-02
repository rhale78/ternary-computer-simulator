import { useEffect, useState } from 'react';
import { ArrowClockwiseIcon } from '@phosphor-icons/react/dist/csr/ArrowClockwise';
import { CopyIcon } from '@phosphor-icons/react/dist/csr/Copy';
import { FlipHorizontalIcon } from '@phosphor-icons/react/dist/csr/FlipHorizontal';
import { TrashIcon } from '@phosphor-icons/react/dist/csr/Trash';
import { useSettings } from '../../app/settings';
import { Button, Choice, classes, IconButton, KeyHint, Select, Slider, Toggle, TritText } from '../../design';
import { LEVEL_PLUS } from '../../net/protocol';
import { JOINT, partOf, type Part } from '../model/circuit';
import { CONTACTS, contactWords } from '../model/contacts';
import { flopKind, flopType, isInstrument, MAX_WIDTH, type FlopKind } from '../model/library';
import { callPart, noun } from '../sim/problems';
import { levelWords, list, signOf } from '../sim/words';
import type { Bench } from '../work/bench';
import { useSession } from '../work/session';
import { Inside } from './Inside';

export function DetailsPanel({ bench }: { bench: Bench }) {
  const chosen = bench.chosen;
  if (chosen) {
    return <PartDetails key={chosen.id} bench={bench} part={chosen} />;
  }
  const { parts, wires } = bench.selection;
  if (parts.size > 1) {
    return <GroupDetails bench={bench} />;
  }
  const wire = [...wires][0];
  return wire === undefined ? <CircuitDetails bench={bench} /> : <WireDetails bench={bench} wire={wire} />;
}

function Tools({ bench }: { bench: Bench }) {
  return (
    <div className="lab-tools">
      <IconButton label="Turn" tip="Turn by a quarter (R)" icon={<ArrowClockwiseIcon size={16} />} onClick={() => bench.turn('turn')} />
      <IconButton label="Mirror" tip="Mirror (M)" icon={<FlipHorizontalIcon size={16} />} onClick={() => bench.turn('mirror')} />
      <IconButton label="Duplicate" tip="Duplicate (Ctrl+D)" icon={<CopyIcon size={16} />} onClick={() => bench.duplicate()} />
      <IconButton label="Delete" tip="Delete (Del)" icon={<TrashIcon size={16} />} onClick={() => bench.remove()} />
    </div>
  );
}

function PartDetails({ bench, part }: { bench: Bench; part: Part }) {
  const { library } = bench;
  const cell = library.cell(part.type);
  const flop = flopKind(part.type);
  return (
    <div className="lab-details">
      <header>
        <h3>{library.title(part.type)}</h3>
        <Tools bench={bench} />
      </header>
      <p>{library.summary(part.type)}</p>
      <NameField bench={bench} part={part} />
      <Settings bench={bench} part={part} />
      {flop && <FlopSettings bench={bench} part={part} kind={flop} />}
      {cell && <Pins bench={bench} part={part} />}
      {cell?.kind === 'gate' && <GateTable bench={bench} part={part} />}
      {cell && <Inside bench={bench} part={part} />}
    </div>
  );
}

function NameField({ bench, part }: { bench: Bench; part: Part }) {
  const [text, setText] = useState(part.name);
  useEffect(() => {
    setText(part.name);
  }, [part.name]);
  const keep = (): void => {
    const name = text.trim();
    if (name !== part.name && (part.type !== 'text' || name !== '')) {
      bench.alter(part.id, { name });
    } else {
      setText(part.name);
    }
  };
  const twin = isInstrument(part.type) && part.type !== 'text' && part.name !== '' && bench.circuit.parts.some((other) => other.id !== part.id && other.name === part.name);
  return (
    <div className="lab-name">
      <label className="labelled">
        {part.type === 'text' ? 'Text' : 'Name'}
        <input
          className="field"
          data-name-field
          value={text}
          maxLength={60}
          placeholder={part.type === 'text' ? 'Note' : noun(part.type)}
          onChange={(event) => setText(event.target.value)}
          onBlur={keep}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              keep();
              document.querySelector<HTMLElement>('.lab-board canvas')?.focus();
            } else if (event.key === 'Escape') {
              setText(part.name);
            }
          }}
        />
      </label>
      {twin && <p className="lab-note">Another part is called {part.name} too.</p>}
    </div>
  );
}

const TRITS = [
  { value: -1, label: '-' },
  { value: 0, label: '0' },
  { value: 1, label: '+' },
];
/** Speeds of a clock in cycles per second. */
const SPEEDS = [0.2, 0.5, 1, 2, 4, 8, 15, 30, 60, 120, 250];

function Settings({ bench, part }: { bench: Bench; part: Part }) {
  switch (part.type) {
    case 'level':
      return <Choice label="Level" value={part.value ?? 0} options={TRITS} onChange={(value) => bench.alter(part.id, { value })} />;
    case 'switch':
      return <Choice label="Position" value={bench.sim.input(part.id)} options={TRITS} onChange={(value) => bench.setInput(part.id, value)} />;
    case 'frompin':
    case 'topin':
      return <ContactSetting bench={bench} part={part} />;
    case 'trits':
    case 'decimal': {
      const width = part.width ?? 3;
      return (
        <div className="lab-setting">
          <span>{width} trits</span>
          <Slider label="Trits" min={1} max={MAX_WIDTH} value={width} onChange={(next) => bench.alter(part.id, { width: next }, `width:${part.id}`)} />
          <p className="help">
            Shows {((3 ** width - 1) / -2).toLocaleString('en-US')} to {((3 ** width - 1) / 2).toLocaleString('en-US')}.
          </p>
        </div>
      );
    }
    case 'clock': {
      const hz = part.hz ?? 1;
      const at = SPEEDS.reduce((best, speed, i) => (Math.abs(speed - hz) < Math.abs(SPEEDS[best]! - hz) ? i : best), 0);
      const words = hz < 1 ? `one cycle in ${1 / hz} seconds` : `${hz} ${hz === 1 ? 'cycle' : 'cycles'} per second`;
      return (
        <div className="lab-setting">
          <span>{words.charAt(0).toUpperCase() + words.slice(1)}</span>
          <Slider label="Speed" min={0} max={SPEEDS.length - 1} value={at} valueText={words} onChange={(next) => bench.alter(part.id, { hz: SPEEDS[next]! }, `hz:${part.id}`)} />
          {bench.late && <p className="lab-note">This computer cannot keep up with that speed. The clock runs as fast as it can.</p>}
          <p className="help">Each cycle has four steps: -, 0, +, 0. The stops at 0 give every signal time to arrive before the next flip-flop opens.</p>
        </div>
      );
    }
    default:
      return null;
  }
}

function ContactSetting({ bench, part }: { bench: Bench; part: Part }) {
  const contact = part.value ?? 0;
  const from = part.type === 'frompin';
  const twin = !from && bench.circuit.parts.some((other) => other.id !== part.id && other.type === 'topin' && (other.value ?? 0) === contact);
  return (
    <div className="lab-setting">
      <Select
        label="On the header J10"
        showLabel
        value={contact}
        options={Array.from({ length: CONTACTS }, (_, value) => ({ value, label: contactWords(value, part.type) }))}
        onChange={(value) => bench.alter(part.id, { value }, `contact:${part.id}`)}
      />
      {twin && <p className="lab-note">Another part is on this pin, too. While they differ, nothing is on it.</p>}
      <p className="help">
        {from ? 'A program sets the pin with pin_write, or a counter does.' : 'A program reads the pin with pin_read. While the wire floats, nothing is connected and the program reads 0.'} The lab looks about 30 times in a second,
        and only while it is open.
      </p>
    </div>
  );
}

function FlopSettings({ bench, part, kind }: { bench: Bench; part: Part; kind: FlopKind }) {
  const alter = (change: Partial<FlopKind>): void => bench.alter(part.id, { type: flopType({ ...kind, ...change }) });
  const memory = bench.sim.memory(part.id);
  return (
    <div className="lab-setting">
      {memory && (
        <p>
          Holds <TritText value={signOf(memory.slave)} />. The next trit, <TritText value={signOf(memory.master)} />, waits in the first latch.
        </p>
      )}
      <Toggle label="Enable input" help="Takes a new trit only while EN is +." checked={kind.enable} onChange={(enable) => alter({ enable })} />
      <Toggle label="Reset input" help="Goes to a fixed trit with the clock while RST is +." checked={kind.reset !== null} onChange={(reset) => alter({ reset: reset ? 0 : null })} />
      {kind.reset !== null && <Choice label="Resets to" value={kind.reset} options={TRITS} onChange={(value) => alter({ reset: value as -1 | 0 | 1 })} />}
    </div>
  );
}

function Pins({ bench, part }: { bench: Bench; part: Part }) {
  const { netlist } = bench.sim;
  return (
    <table className="lab-pins">
      <tbody>
        {bench.library.shape(part).pins.map((pin) => {
          const end = { part: part.id, pin: pin.name };
          const free = netlist.nets[netlist.at(end)]?.wires.length === 0;
          const level = bench.sim.level(end);
          return (
            <tr key={pin.name}>
              <th>{pin.name}</th>
              <td>
                <TritText value={signOf(level)} />
              </td>
              <td className="help">{pin.direction === 'out' ? (free ? 'not connected' : 'output') : free ? 'not connected, reads 0' : pin.binary ? 'takes only - and +' : ''}</td>
            </tr>
          );
        })}
      </tbody>
    </table>
  );
}

/** Two inputs make a square, one input a row. Selectors would need more than a page, so their rule is said in the summary. */
function GateTable({ bench, part }: { bench: Bench; part: Part }) {
  const cell = bench.library.cell(part.type)!;
  const inputs = cell.inputs!;
  const levels = inputs.map((name) => Math.min(3, bench.sim.level({ part: part.id, pin: name }))).map((level) => (level === 3 ? 1 : level));
  const allowed = cell.ports[0]!.binary ? [0, 2] : [0, 1, 2];
  if (inputs.length > 2) {
    return (
      <Button size="s" onClick={() => useSession.setState({ panel: 'table' })}>
        Show the truth table
      </Button>
    );
  }
  if (inputs.length === 1) {
    return (
      <table className="lab-square">
        <tbody>
          <tr>
            <th>{inputs[0]}</th>
            {allowed.map((a) => (
              <th key={a}>
                <TritText value={signOf(a)} />
              </th>
            ))}
          </tr>
          <tr>
            <th>Y</th>
            {allowed.map((a) => (
              <td key={a} className={classes(a === levels[0] && 'lab-here')}>
                <TritText value={signOf(cell.table![a]!)} />
              </td>
            ))}
          </tr>
        </tbody>
      </table>
    );
  }
  return (
    <table className="lab-square">
      <thead>
        <tr>
          <th className="lab-corner">
            <span>{inputs[1]}</span>
            <span>{inputs[0]}</span>
          </th>
          {allowed.map((b) => (
            <th key={b}>
              <TritText value={signOf(b)} />
            </th>
          ))}
        </tr>
      </thead>
      <tbody>
        {allowed.map((a) => (
          <tr key={a}>
            <th>
              <TritText value={signOf(a)} />
            </th>
            {allowed.map((b) => (
              <td key={b} className={classes(a === levels[0] && b === levels[1] && 'lab-here')}>
                <TritText value={signOf(cell.table![a + 3 * b]!)} />
              </td>
            ))}
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function WireDetails({ bench, wire }: { bench: Bench; wire: number }) {
  const { sim, circuit } = bench;
  const index = sim.netlist.ofWire(wire);
  const net = sim.netlist.nets[index];
  if (!net) {
    return null;
  }
  const level = sim.levels[index]!;
  const names = (out: boolean): string[] =>
    net.pins
      .filter(({ pin }) => pin.direction === (out ? 'out' : 'in'))
      .map(({ end }) => {
        const part = partOf(circuit, end.part)!;
        return isInstrument(part.type) ? callPart(part) : `${end.pin} of ${callPart(part)}`;
      });
  const [drivers, readers] = [names(true), names(false)];
  const remarks = bench.problems.filter((problem) => problem.net === index);
  return (
    <div className="lab-details">
      <header>
        <h3>Wire</h3>
        <div className="lab-tools">
          <IconButton label="Delete" tip="Delete (Del)" icon={<TrashIcon size={16} />} onClick={() => bench.remove()} />
        </div>
      </header>
      <p>
        Level <TritText value={signOf(level)} />
        {level > LEVEL_PLUS ? `: ${levelWords(level)}.` : `${levelWords(level).slice(1)}.`}
      </p>
      {drivers.length > 0 && <p>Driven by {list(drivers)}.</p>}
      <p>{readers.length > 0 ? `Read by ${list(readers)}.` : 'Nobody reads it.'}</p>
      {remarks.map((problem) => (
        <p key={problem.key} className="lab-note">
          <strong>{problem.title}.</strong> {problem.text}
        </p>
      ))}
    </div>
  );
}

function count(bench: Bench, ids?: ReadonlySet<number>): string {
  let [gates, flops, transistors] = [0, 0, 0];
  for (const part of bench.circuit.parts) {
    const cell = !ids || ids.has(part.id) ? bench.library.cell(part.type) : undefined;
    gates += cell && cell.kind !== 'flop' ? 1 : 0;
    flops += cell?.kind === 'flop' ? 1 : 0;
    transistors += cell?.totals.transistors ?? 0;
  }
  const words = [gates > 0 && `${gates} ${gates === 1 ? 'gate' : 'gates'}`, flops > 0 && `${flops} ${flops === 1 ? 'flip-flop' : 'flip-flops'}`].filter((word) => word !== false);
  return words.length === 0 ? '' : `${list(words)}, made of ${transistors.toLocaleString('en-US')} transistors.`;
}

function GroupDetails({ bench }: { bench: Bench }) {
  const parts = bench.circuit.parts.filter((part) => bench.selection.parts.has(part.id) && part.type !== JOINT);
  return (
    <div className="lab-details">
      <header>
        <h3>{parts.length} parts</h3>
        <Tools bench={bench} />
      </header>
      <p>{count(bench, bench.selection.parts)}</p>
      <Button size="s" onClick={() => useSession.setState({ panel: 'table' })}>
        Show the truth table of this piece
      </Button>
    </div>
  );
}

const KEYS: [string, string][] = [
  ['Space', 'work the selected switch'],
  ['R', 'turn'],
  ['M', 'mirror'],
  ['F2', 'rename'],
  ['Del', 'delete'],
  ['Ctrl+Z', 'undo'],
  ['Ctrl+D', 'duplicate'],
  ['W', 'draw a wire with the arrow keys'],
  [', .', 'previous and next part'],
  ['F', 'show everything'],
];

function CircuitDetails({ bench }: { bench: Bench }) {
  const wheel = useSettings((settings) => settings.wheel);
  const about = useSession((state) => state.about);
  const size = count(bench);
  const remarks = bench.problems.filter((problem) => problem.weight === 'fault').length;
  return (
    <div className="lab-details">
      <h3>{bench.file.name}</h3>
      {about && <p>{about}</p>}
      {size !== '' && <p>{size}</p>}
      {remarks > 0 && <p className="lab-note">{remarks === 1 ? 'One place needs' : `${remarks} places need`} attention. The notes on the board say why.</p>}
      <section className="lab-keys">
        <h4>Mouse</h4>
        <p className="help">Pull from pin to pin for a wire. Pull on the free board to select several parts. {wheel === 'zoom' ? 'The wheel zooms' : 'The wheel scrolls, with Ctrl it zooms'}, the right button or the scroll bars move the board.</p>
        <h4>Keys</h4>
        <dl>
          {KEYS.map(([keys, what]) => (
            <div key={keys}>
              <dt>
                <KeyHint keys={keys} />
              </dt>
              <dd>{what}</dd>
            </div>
          ))}
        </dl>
      </section>
    </div>
  );
}
