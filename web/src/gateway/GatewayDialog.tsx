import { useId, useState, type FormEvent } from 'react';
import { Button, Choice, Dialog, Toggle } from '../design';
import {
  describeEnd,
  describeGateway,
  describeLimits,
  describePorts,
  describeTarget,
  readPorts,
  setGateway,
  useGateway,
  useWatchedLog,
  type GatewayEntry,
  type GatewayStatus,
} from './gateway';

/** Everything about the gateway: the switch, the list, the limits and the log. */
export function GatewayDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const gateway = useGateway((state) => state.gateway);
  const problem = useGateway((state) => state.problem);
  return (
    <Dialog open={open} onClose={onClose} title="Internet gateway" wide>
      {gateway ? (
        <div className="gateway">
          <Toggle
            label="Let programs in the machine out of the simulated network"
            help="They then use the network connection of this computer. The programs of all TernarySims that are plugged into this switch can do the same. A sign at the bottom of the page stays there as long as this is on."
            checked={gateway.on}
            disabled={gateway.locked}
            onChange={(on) => void setGateway({ on })}
          />
          <p role="status">{describeGateway(gateway)}</p>
          {problem && (
            <p className="gateway-problem" role="alert">
              {problem}
            </p>
          )}
          <List gateway={gateway} />
          <h3>Every public address</h3>
          <Toggle
            label="Any public address"
            help="Every program that runs in the machine, also one that somebody else wrote, can then connect to any computer on the internet, and it looks there as if you had done it. Your home network and this computer stay closed, and so do the ports 25, 465 and 587 for sending mail, unless an entry above opens them. The list is the safer way."
            checked={gateway.anyPublic}
            disabled={gateway.locked}
            onChange={(anyPublic) => void setGateway({ anyPublic })}
          />
          <h3>Limits</h3>
          <p className="help">{describeLimits(gateway.limits)}</p>
          <Log />
        </div>
      ) : (
        <p className="help">The simulator does not answer.</p>
      )}
    </Dialog>
  );
}

function List({ gateway }: { gateway: GatewayStatus }) {
  const remove = (gone: GatewayEntry): void => void setGateway({ entries: gateway.entries.filter((entry) => entry !== gone) });
  return (
    <>
      <h3>What may be reached</h3>
      {gateway.entries.length > 0 && (
        <table className="gateway-table">
          <thead>
            <tr>
              <th scope="col">Name or address</th>
              <th scope="col">Ports</th>
              <th scope="col">
                <span className="gateway-hidden">Remove</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {gateway.entries.map((entry, i) => (
              <tr key={`${i} ${entry.host}`}>
                <td>{entry.host}</td>
                <td>{describePorts(entry.ports)}</td>
                <td>
                  <Button size="s" variant="quiet" aria-label={`Remove ${entry.host}`} onClick={() => remove(entry)}>
                    Remove
                  </Button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <NewEntry entries={gateway.entries} />
      <p className="help">
        A name such as example.org, all names below one as *.example.org, or one address. A name opens the public addresses it leads to. An address in your home network or of this
        computer has to stand here itself; list only what every program in the machine may use.
      </p>
      <p className="help">
        Only list a port of this computer whose program may take orders from anybody: many programs trust whoever comes from the computer they run on. The ports of TernarySim itself stay
        closed always.
      </p>
    </>
  );
}

function NewEntry({ entries }: { entries: GatewayEntry[] }) {
  const id = useId();
  const [host, setHost] = useState('');
  const [all, setAll] = useState(false);
  const [text, setText] = useState('80');
  const ports = readPorts(text);
  const usable = host.trim() !== '' && (all || ports !== null);
  const add = async (event: FormEvent): Promise<void> => {
    event.preventDefault();
    if (usable && (await setGateway({ entries: [...entries, { host: host.trim(), ports: all ? null : ports }] }))) {
      setHost('');
    }
  };
  return (
    <form className="gateway-new" onSubmit={(event) => void add(event)}>
      <label htmlFor={`${id}-host`}>Name or address</label>
      <input id={`${id}-host`} className="field gateway-host" value={host} spellCheck={false} autoComplete="off" onChange={(event) => setHost(event.target.value)} />
      <Choice
        label="Which ports"
        value={all ? 'all' : 'some'}
        onChange={(which) => setAll(which === 'all')}
        options={[
          { value: 'some', label: 'These ports' },
          { value: 'all', label: 'All ports', tip: 'Except 25, 465 and 587 for sending mail, which have to be named' },
        ]}
      />
      {!all && (
        <input className="field gateway-ports" aria-label="Ports" aria-invalid={ports === null} value={text} spellCheck={false} autoComplete="off" onChange={(event) => setText(event.target.value)} />
      )}
      <Button type="submit" disabled={!usable}>
        Add
      </Button>
    </form>
  );
}

function Log() {
  const log = useWatchedLog();
  return (
    <>
      <h3>Log</h3>
      <p className="help">The last 500 connections and refusals. The log stays in the memory of the server on this computer, is sent nowhere, and is gone when the server ends.</p>
      {log.length > 0 && (
        <div className="gateway-log" tabIndex={0} role="region" aria-label="Log of the gateway">
          <table className="gateway-table">
            <thead>
              <tr>
                <th scope="col">Time</th>
                <th scope="col">Station</th>
                <th scope="col">Kind</th>
                <th scope="col">Where to</th>
                <th scope="col">Result</th>
                <th scope="col" className="gateway-number">Sent</th>
                <th scope="col" className="gateway-number">Received</th>
              </tr>
            </thead>
            <tbody>
              {log.map((entry) => (
                <tr key={entry.id} className={entry.allowed ? undefined : 'gateway-refused'}>
                  <td>{new Date(entry.at).toLocaleTimeString('en-GB')}</td>
                  <td>{entry.station}</td>
                  <td>{entry.protocol === 'dns' ? 'name' : entry.protocol.toUpperCase()}</td>
                  <td className="gateway-where">{describeTarget(entry)}</td>
                  <td>{describeEnd(entry)}</td>
                  <td className="gateway-number">{entry.sent.toLocaleString('en')}</td>
                  <td className="gateway-number">{entry.received.toLocaleString('en')}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </>
  );
}
