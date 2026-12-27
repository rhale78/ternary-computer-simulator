import { useMachine } from '../net/stores';
import { Button } from '../design';
import { GatewayDialog } from './GatewayDialog';
import { closeGateway, describeGateway, openGateway, signOf, useGateway, useWatchedGateway } from './gateway';
import './gateway.css';

/** The sign at the bottom of the page: there as long as programs in the machine have a way out. */
export function GatewaySign() {
  // A computer that only watches may not know anything about it.
  return useMachine((state) => state.viewer) ? null : <Sign />;
}

function Sign() {
  useWatchedGateway();
  const { gateway, open } = useGateway();
  const sign = signOf(gateway);
  return (
    <>
      {gateway && sign && (
        <button type="button" className="gateway-sign" data-tip={describeGateway(gateway)} onClick={openGateway}>
          {sign}
        </button>
      )}
      <GatewayDialog open={open} onClose={closeGateway} />
    </>
  );
}

/** The part of the settings about the way out of the simulated network. */
export function GatewaySettings({ onOpen }: { onOpen: () => void }) {
  const gateway = useGateway((state) => state.gateway);
  if (!gateway) {
    return null;
  }
  return (
    <>
      <h3>Internet gateway</h3>
      <p className="help" role="status">
        {describeGateway(gateway)}
      </p>
      <Button
        size="s"
        onClick={() => {
          onOpen();
          openGateway();
        }}
      >
        Open the gateway
      </Button>
    </>
  );
}
