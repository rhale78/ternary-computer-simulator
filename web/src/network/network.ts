import { useCallback, useEffect, useState } from 'react';
import { api } from '../net/api';

export type NetworkKind = 'none' | 'switch' | 'plug';

/** GET and PUT /api/network, see docs/spec/06-web.md. */
export interface NetworkStatus {
  kind: NetworkKind;
  /** For a plug: where the switch is. */
  port: number | null;
  state: 'none' | 'switch' | 'connecting' | 'connected';
  /** 0 while this computer is not on the network. */
  station: number;
  ownPort: number;
  /** Who has plugged in here. Only the switch knows. */
  others: { station: number; port: number }[];
  sent: number;
  received: number;
  errors: number;
  note: string | null;
}

export type NetworkChoice = { kind: 'none' | 'switch' } | { kind: 'plug'; port: number };

const REFRESH = 1000;

export function describeNetwork(network: NetworkStatus): string {
  switch (network.state) {
    case 'switch': {
      const others = network.others.map((o) => `station ${o.station} (port ${o.port})`).join(', ');
      return `This is the switch, and station 1. ${others ? `Plugged in: ${others}` : `Nobody has plugged in yet: choose the plug on the others, with port ${network.ownPort}`}.`;
    }
    case 'connected':
      return `Connected to the switch at port ${network.port}. This is station ${network.station}.`;
    case 'connecting':
      return network.note ? `${network.note} It is called again every few seconds.` : `Calling port ${network.port}.`;
    case 'none':
      if (network.station > 0) {
        return `Nothing is plugged in. Because the internet gateway is on, this computer is station ${network.station} of a network of its own.`;
      }
      return network.note ? `Nothing is plugged in. ${network.note}` : 'Nothing is plugged in.';
  }
}

export function describeFrames(network: NetworkStatus): string {
  const number = (value: number): string => value.toLocaleString('en');
  const errors = network.errors > 0 ? `, ${number(network.errors)} lost` : '';
  return `${number(network.sent)} frame${network.sent === 1 ? '' : 's'} sent, ${number(network.received)} received${errors}`;
}

/** What is plugged in, refreshed while somebody looks. */
export function useNetwork(): { network: NetworkStatus | null; problem: string | null; choose: (choice: NetworkChoice) => void } {
  const [network, setNetwork] = useState<NetworkStatus | null>(null);
  const [problem, setProblem] = useState<string | null>(null);

  useEffect(() => {
    let gone = false;
    const refresh = (): void => {
      api.get<NetworkStatus>('/network').then(
        (now) => {
          if (!gone) {
            setNetwork(now);
          }
        },
        // The page says elsewhere that the server is gone.
        () => undefined,
      );
    };
    refresh();
    const timer = setInterval(refresh, REFRESH);
    return () => {
      gone = true;
      clearInterval(timer);
    };
  }, []);

  const choose = useCallback((choice: NetworkChoice): void => {
    api.put<NetworkStatus>('/network', choice).then(
      (now) => {
        setProblem(null);
        setNetwork(now);
      },
      (error: unknown) => setProblem(error instanceof Error ? error.message : String(error)),
    );
  }, []);

  return { network, problem, choose };
}
