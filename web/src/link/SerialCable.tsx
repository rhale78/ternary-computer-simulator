import { useState } from 'react';
import { Button, Choice, NumberField } from '../design';
import './link.css';
import { countText, describeLink, useLink, type LinkKind } from './link';

/** The part of the settings that says what is plugged into the serial socket. */
export function SerialCable() {
  const { link, problem, choose } = useLink();
  /** The user wants a cable and has not said yet where to. */
  const [asking, setAsking] = useState(false);
  if (!link) {
    return null;
  }
  const kind: LinkKind = asking || (link.state === 'connected' && link.kind === 'none') ? 'cable' : link.kind;
  // The usual second TernarySim runs one port further on.
  const port = link.port ?? link.partner ?? link.ownPort + 1;
  const change = (wanted: LinkKind): void => {
    setAsking(wanted === 'cable');
    if (wanted !== 'cable') {
      choose({ kind: wanted });
    }
  };
  const connect = (to: number): void => {
    setAsking(false);
    choose({ kind: 'cable', port: to });
  };
  return (
    <>
      <h3>Serial cable</h3>
      <Choice
        label="In the serial socket"
        value={kind}
        onChange={change}
        options={[
          { value: 'none', label: 'Nothing' },
          { value: 'loopback', label: 'Loopback plug', tip: 'Joins the outgoing wire to the incoming one' },
          { value: 'cable', label: 'Cable', tip: 'To another TernarySim on this computer' },
        ]}
      />
      {kind === 'cable' && (
        <CablePort key={port} port={port} connected={!asking} onConnect={connect} />
      )}
      <p className="help" role="status">
        {asking ? `The number stands in the address of the other page. This one has port ${link.ownPort}.` : describeLink(link)}
      </p>
      {problem && (
        <p className="help" role="alert">
          {problem}
        </p>
      )}
      <p className="help">{countText(link)}. In TernDOS, LINK uses the line.</p>
    </>
  );
}

function CablePort({ port, connected, onConnect }: { port: number; connected: boolean; onConnect: (port: number) => void }) {
  const [to, setTo] = useState(port);
  return (
    <div className="link-port">
      <NumberField label="Port of the other TernarySim" showLabel size="s" value={to} min={1} max={65535} onChange={setTo} />
      <Button size="s" disabled={connected && to === port} onClick={() => onConnect(to)}>
        Plug in
      </Button>
    </div>
  );
}
