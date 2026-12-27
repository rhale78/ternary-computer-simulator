import { useEffect } from 'react';
import { create } from 'zustand';
import { api } from '../net/api';

/** One line of the list: a host name, *.name, or an address. Without ports: all except those for sending mail. */
export interface GatewayEntry {
  host: string;
  ports: number[] | null;
}

export interface GatewayRules {
  on: boolean;
  anyPublic: boolean;
  entries: GatewayEntry[];
}

/** GET and PUT /api/gateway, see docs/spec/06-web.md. */
export interface GatewayStatus extends GatewayRules {
  /** On and in effect. At a plug the gateway of the switch counts instead. */
  works: boolean;
  /** Started with -NoInternet: the server refuses to switch it on. */
  locked: boolean;
  connections: number;
  flows: number;
  limits: GatewayLimits;
}

export interface GatewayLimits {
  connections: number;
  flows: number;
  newPerSecond: number;
  newBurst: number;
  pingsPerSecond: number;
  bytesPerSecond: number;
  silenceSeconds: number;
}

/** GET /api/gateway/log, the newest first. */
export interface LogEntry {
  id: number;
  at: string;
  station: number;
  protocol: 'tcp' | 'udp' | 'ping' | 'dns';
  name: string | null;
  address: string | null;
  port: number;
  allowed: boolean;
  reason: string | null;
  sent: number;
  received: number;
  times: number;
  open: boolean;
}

const REFRESH = 3000;
const LOG_REFRESH = 2000;
const MAX_PORT = 65535;

const count = (value: number, one: string, many: string): string => `${value.toLocaleString('en')} ${value === 1 ? one : many}`;

/** Null when it is not a list of ports. */
export function readPorts(text: string): number[] | null {
  const parts = text.split(/[\s,;]+/).filter((part) => part !== '');
  const ports = parts.map((part) => (/^\d{1,5}$/.test(part) ? Number(part) : 0));
  return ports.length > 0 && ports.every((port) => port >= 1 && port <= MAX_PORT) ? ports : null;
}

export const describePorts = (ports: number[] | null): string => ports?.join(', ') ?? 'all, except for sending mail';

export function describeGateway(gateway: GatewayStatus): string {
  if (gateway.locked) {
    return (
      'Locked off. TernarySim was started with -NoInternet, so programs in the machine cannot reach the internet or your home network until it is started again without that. ' +
      'Machines that are joined with NET or LINK still reach each other.'
    );
  }
  if (!gateway.on) {
    return 'Off. Programs in the machine cannot reach the internet or your home network.';
  }
  if (!gateway.works) {
    return 'On, but without effect: this computer is plugged into the switch of another TernarySim, and the gateway there counts.';
  }
  const open = gateway.connections > 0 ? ` ${count(gateway.connections, 'connection is', 'connections are')} open.` : '';
  if (gateway.anyPublic) {
    return `On. Programs in the machine can reach every public address on the internet.${open}`;
  }
  return gateway.entries.length === 0
    ? 'On, but nothing is in the list yet, so nothing can be reached.'
    : `On. Programs in the machine can reach the ${count(gateway.entries.length, 'entry', 'entries')} of the list.${open}`;
}

/** What the page shows at the bottom as long as the gateway is on. */
export function signOf(gateway: GatewayStatus | null): string | null {
  if (!gateway?.on) {
    return null;
  }
  return !gateway.works ? 'Internet on at the switch only' : gateway.anyPublic ? 'Internet on: any address' : 'Internet on';
}

export function describeLimits(limits: GatewayLimits): string {
  return (
    `All programs together: ${limits.connections} connections and ${limits.flows} pairs of UDP ports at a time, ` +
    `${limits.newPerSecond} new ones a second (${limits.newBurst} at once after a pause), ${limits.pingsPerSecond} pings a second, ` +
    `${limits.bytesPerSecond / 1024} KB a second in each direction. A connection ends after ${limits.silenceSeconds / 60} minutes of silence.`
  );
}

export function describeTarget(entry: LogEntry): string {
  const where = entry.name && entry.address ? `${entry.name} (${entry.address})` : (entry.name ?? entry.address ?? 'no usable name');
  return entry.port > 0 ? `${where}, port ${entry.port}` : where;
}

export function describeEnd(entry: LogEntry): string {
  if (entry.open) {
    return 'open';
  }
  const times = entry.times > 1 ? ` ${entry.times.toLocaleString('en')} times` : '';
  return `${entry.allowed ? 'allowed' : 'refused'}${times}${entry.reason ? `. ${entry.reason}` : ''}`;
}

interface GatewayState {
  gateway: GatewayStatus | null;
  problem: string | null;
  /** The dialog. Anything in the app may open it. */
  open: boolean;
}

export const useGateway = create<GatewayState>(() => ({ gateway: null, problem: null, open: false }));

export const openGateway = (): void => useGateway.setState({ open: true });
export const closeGateway = (): void => useGateway.setState({ open: false, problem: null });

/** Counts the orders, so that an answer to an older question does not undo what the user has changed meanwhile. */
let orders = 0;

/** Sends the whole of the settings. False when the server refuses; then `problem` says why and nothing has changed. */
export async function setGateway(change: Partial<GatewayRules>): Promise<boolean> {
  const now = useGateway.getState().gateway;
  if (!now) {
    return false;
  }
  orders++;
  const { on, anyPublic, entries } = { ...now, ...change };
  try {
    const gateway = await api.put<GatewayStatus>('/gateway', { on, anyPublic, entries });
    orders++;
    useGateway.setState({ gateway, problem: null });
    return true;
  } catch (error) {
    useGateway.setState({ problem: error instanceof Error ? error.message : String(error) });
    return false;
  }
}

/** Calls at once and then again and again until the component is gone. */
function useRepeated(call: () => void, pause: number): void {
  useEffect(() => {
    call();
    const timer = setInterval(call, pause);
    return () => clearInterval(timer);
  }, [call, pause]);
}

function refresh(): void {
  const asked = orders;
  api.get<GatewayStatus>('/gateway').then(
    (gateway) => {
      if (asked === orders) {
        useGateway.setState({ gateway });
      }
    },
    // The page says elsewhere that the server is gone.
    () => undefined,
  );
}

/** Keeps the state fresh. The sign at the bottom uses it, which is always there. */
export const useWatchedGateway = (): void => useRepeated(refresh, REFRESH);

export const useGatewayLog = create<{ log: LogEntry[] }>(() => ({ log: [] }));

function refreshLog(): void {
  api.get<LogEntry[]>('/gateway/log').then(
    (log) => useGatewayLog.setState({ log }),
    () => undefined,
  );
}

/** Reads the log while somebody looks at it. */
export function useWatchedLog(): LogEntry[] {
  useRepeated(refreshLog, LOG_REFRESH);
  return useGatewayLog((state) => state.log);
}
