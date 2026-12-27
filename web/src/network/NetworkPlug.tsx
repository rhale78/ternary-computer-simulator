import { useState } from 'react';
import { Button, Choice, NumberField } from '../design';
import './network.css';
import { describeFrames, describeNetwork, useNetwork, type NetworkKind } from './network';

/** The part of the settings that says what is plugged into the network socket. */
export function NetworkPlug() {
  const { network, problem, choose } = useNetwork();
  /** The user wants to plug in and has not said yet where to. */
  const [asking, setAsking] = useState(false);
  if (!network) {
    return null;
  }
  const kind: NetworkKind = asking ? 'plug' : network.kind;
  // The first TernarySim, which usually is the switch, runs one port below the second.
  const port = network.port ?? network.ownPort - 1;
  const change = (wanted: NetworkKind): void => {
    setAsking(wanted === 'plug');
    if (wanted !== 'plug') {
      choose({ kind: wanted });
    }
  };
  const connect = (to: number): void => {
    setAsking(false);
    choose({ kind: 'plug', port: to });
  };
  return (
    <>
      <h3>Network</h3>
      <Choice
        label="In the network socket"
        value={kind}
        onChange={change}
        options={[
          { value: 'none', label: 'Nothing' },
          { value: 'switch', label: 'Be the switch', tip: 'The others on this computer plug in here' },
          { value: 'plug', label: 'Plug in', tip: 'To another TernarySim on this computer that is the switch' },
        ]}
      />
      {kind === 'plug' && <SwitchPort key={port} port={port} connected={!asking} onConnect={connect} />}
      <p className="help" role="status">
        {asking ? 'The number stands in the address of the page that is the switch.' : describeNetwork(network)}
      </p>
      {problem && (
        <p className="help" role="alert">
          {problem}
        </p>
      )}
      <p className="help">{describeFrames(network)}. In TernDOS, NET shows who is there. This network ends at this computer; only the internet gateway leads out of it.</p>
    </>
  );
}

function SwitchPort({ port, connected, onConnect }: { port: number; connected: boolean; onConnect: (port: number) => void }) {
  const [to, setTo] = useState(port);
  return (
    <div className="network-port">
      <NumberField label="Port of the switch" showLabel size="s" value={to} min={1} max={65535} onChange={setTo} />
      <Button size="s" disabled={connected && to === port} onClick={() => onConnect(to)}>
        Plug in
      </Button>
    </div>
  );
}
