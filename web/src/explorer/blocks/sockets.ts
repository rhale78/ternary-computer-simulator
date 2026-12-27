import { rowsHigh } from './ports';
import { count, wordText } from './text';
import type { Diagram, Pins } from './types';

/** The two sockets that lead to other computers, and the receiver of the clock chip. What is behind them is not part of the machine; these blocks tell what the server plays there. */

export interface SerialFacts {
  sense: number | null;
  rate: number | null;
  cable: { waiting: number; sent: number; received: number } | null;
}

const PLUG: Record<string, string> = { '-1': 'nothing', '0': 'a loopback plug', '1': 'a cable' };
const known = (value: number | undefined): string => wordText(value ?? null);

export const SERIAL_SOCKET: Diagram<SerialFacts> = {
  cell: 'SerialSocket',
  w: 860,
  h: 210,
  note: 'Behind this socket the simulated machine ends. The server plays the other end of the cable.',
  ports: { RX: ['N', 50], SENSE: ['N', 320], TX: ['N', 600], RATE: ['N', 810] },
  nets: {},
  blocks: {
    from_outside: { title: 'plays characters', about: 'Characters from outside wait here and go onto the wire one after the other, trit by trit.', at: [20, 90, 240, rowsHigh(2)], pins: { RX: ['N', 30] } },
    plug: { title: 'what is plugged in', about: 'One wire tells the chip whether nothing, a loopback plug or a cable is in the socket.', at: [300, 90, 240, rowsHigh(1)], pins: { SENSE: ['N', 20] } },
    to_outside: {
      title: 'listens to the wire',
      about: 'Puts the trits from the chip together to characters. It listens at the rate that the chip has.',
      at: [580, 90, 260, rowsHigh(2)],
      pins: { TX: ['N', 20], RATE: ['N', 230] },
    },
  },
  wires: [
    ['RX', 'from_outside.RX', 'RX'],
    ['SENSE', 'plug.SENSE', 'SENSE'],
    ['TX', 'TX', 'to_outside.TX'],
    ['RATE', 'RATE', 'to_outside.RATE'],
  ],
  derive: (pins, devices) => ({ sense: pins.value('SENSE'), rate: pins.value('RATE'), cable: devices?.serialCable ?? null }),
  drive: () => undefined,
  faces: ({ sense, rate, cable }) => ({
    from_outside: { kind: 'rows', rows: [['waiting', known(cable?.waiting)], ['played so far', known(cable?.received)]] },
    plug: { kind: 'rows', rows: [['in the socket', PLUG[String(sense)] ?? '?']] },
    to_outside: { kind: 'rows', rows: [['heard so far', known(cable?.sent)], ['cycles per trit', count(rate, 6)]] },
  }),
};

export interface NetworkFacts {
  station: number | null;
  sends: boolean;
  receives: boolean;
  cable: { waiting: number; sent: number; received: number } | null;
}

export const NETWORK_SOCKET: Diagram<NetworkFacts> = {
  cell: 'NetworkSocket',
  w: 860,
  h: 210,
  note: 'Behind this socket the simulated machine ends. The server plays the switch and the other computers.',
  ports: { RX: ['N', 50], RX_ON: ['N', 150], STATION: ['N', 430], TX: ['N', 720], TX_ON: ['N', 820] },
  nets: {},
  blocks: {
    from_the_switch: {
      title: 'plays frames',
      about: 'Frames from other computers wait here and go onto the wire one after the other. The second wire is plus as long as a frame lasts.',
      at: [20, 90, 240, rowsHigh(3)],
      pins: { RX: ['N', 30], RX_ON: ['N', 130] },
    },
    place: { title: 'the place on the switch', about: 'The number of the place that the cable is plugged into. It is the station number of this computer.', at: [300, 90, 240, rowsHigh(1)], pins: { STATION: ['N', 130] } },
    to_the_switch: { title: 'listens to the wire', about: 'Notes the frames that the chip sends and hands them to the switch.', at: [580, 90, 260, rowsHigh(2)], pins: { TX: ['N', 140], TX_ON: ['N', 240] } },
  },
  wires: [
    ['RX', 'from_the_switch.RX', 'RX'],
    ['RX_ON', 'from_the_switch.RX_ON', 'RX_ON'],
    ['STATION', 'place.STATION', 'STATION'],
    ['TX', 'TX', 'to_the_switch.TX'],
    ['TX_ON', 'TX_ON', 'to_the_switch.TX_ON'],
  ],
  derive: (pins, devices) => ({ station: pins.value('STATION'), sends: pins.on('TX_ON'), receives: pins.on('RX_ON'), cable: devices?.networkCable ?? null }),
  drive: () => undefined,
  faces: ({ station, sends, receives, cable }) => ({
    from_the_switch: { kind: 'rows', rows: [['now', receives ? 'plays a frame' : 'rests'], ['waiting', known(cable?.waiting)], ['played so far', known(cable?.received)]] },
    place: { kind: 'rows', rows: [['station', station === 0 ? 'no cable' : count(station, 6)]] },
    to_the_switch: { kind: 'rows', rows: [['now', sends ? 'hears a frame' : 'silence'], ['heard so far', known(cable?.sent)]] },
  }),
};

/** Second, minute, hour; day, weekday, month, year: the widths of the fields that stand side by side. */
const TIME_FIELDS = [5, 5, 4];
const DATE_FIELDS = [4, 3, 3, 8];

const fieldsOf = (pins: Pins, name: string, widths: readonly number[]): (number | null)[] =>
  widths.map((width, i) => pins.value(name, widths.slice(0, i).reduce((sum, w) => sum + w, 0), width));

const two = (value: number | null | undefined): string => (value === null || value === undefined ? '??' : String(value).padStart(2, '0'));

/** "13:45:09" from the 14 trits of a time. */
export function clockText(pins: Pins, name: string): string {
  const [second, minute, hour] = fieldsOf(pins, name, TIME_FIELDS);
  return `${two(hour)}:${two(minute)}:${two(second)}`;
}

/** "2026-12-25" from the 18 trits of a date. */
export function dateText(pins: Pins, name: string): string {
  const [day, , month, year] = fieldsOf(pins, name, DATE_FIELDS);
  return `${year ?? '????'}-${two(month)}-${two(day)}`;
}

export interface ReceiverFacts {
  chip: [time: string, date: string];
  host: [time: string, date: string];
  now: string;
  leads: boolean;
  loads: boolean;
  millis: number | null;
}

export const TIME_RECEIVER: Diagram<ReceiverFacts> = {
  cell: 'TimeReceiver',
  w: 624,
  h: 564,
  note: 'Behind this part the simulated machine ends. The server plays the transmitter.',
  nets: {
    difference: { width: 1, about: 'How far a program has set the clock from the real time. The server keeps this number, and no register of the chip has it.' },
  },
  blocks: {
    listens: {
      title: 'the time on the chip',
      about: 'When a program has set the clock and lets it go, this part notes how far that is from the real time.',
      at: [60, 120, 288, rowsHigh(3) + 200],
      pins: { HOLD: ['N', 96], TOUCHED: ['N', 252], FOLLOW: ['N', 272], TIME: ['W', 68], DATE: ['W', 256], DIFFERENCE: ['E', 200] },
    },
    real_time: {
      title: 'the real time',
      about: 'Your computer tells what time it is. The difference is added, and the chip takes the sum over in one clock cycle.',
      at: [370, 60, 220, 340],
      pins: { DIFFERENCE: ['W', 260], LEADS: ['E', 34], LOAD: ['E', 128], HOST_TIME: ['E', 222], HOST_DATE: ['E', 316] },
    },
    milliseconds: { title: 'milliseconds', about: 'Counts the thousandths of a second of real time since the machine was switched on.', at: [370, 430, 220, rowsHigh(1)], pins: { MILLIS: ['E', 40] } },
  },
  wires: [
    ['HOLD', 'HOLD', 'listens.HOLD'],
    ['TOUCHED', 'TOUCHED', 'listens.TOUCHED'],
    ['FOLLOW', 'FOLLOW', 30, 'listens.FOLLOW'],
    ['TIME', 'TIME', 'listens.TIME'],
    ['DATE', 'DATE', 'listens.DATE'],
    ['difference', 'listens.DIFFERENCE', 'real_time.DIFFERENCE'],
    ['LEADS', 'real_time.LEADS', 'LEADS'],
    ['LOAD', 'real_time.LOAD', 'LOAD'],
    ['HOST_TIME', 'real_time.HOST_TIME', 'HOST_TIME'],
    ['HOST_DATE', 'real_time.HOST_DATE', 'HOST_DATE'],
    ['MILLIS', 'milliseconds.MILLIS', 'MILLIS'],
  ],
  derive: (pins) => ({
    chip: [clockText(pins, 'TIME'), dateText(pins, 'DATE')],
    host: [clockText(pins, 'HOST_TIME'), dateText(pins, 'HOST_DATE')],
    now: pins.on('FOLLOW') ? 'forgets the difference' : pins.on('HOLD') ? 'a program sets it' : pins.on('TOUCHED') ? 'notes the difference' : 'only listens',
    leads: pins.on('LEADS'),
    loads: pins.on('LOAD'),
    millis: pins.value('MILLIS'),
  }),
  drive: (_facts, wires) => wires.unknown('difference'),
  faces: ({ chip, host, now, leads, loads, millis }) => ({
    listens: { kind: 'rows', rows: [['time', chip[0]], ['date', chip[1]], ['now', now]] },
    real_time: { kind: 'rows', rows: [['brings', leads ? 'every second' : 'now and then'], ['time', loads ? host[0] : 'nothing new'], ['date', loads ? host[1] : '']] },
    milliseconds: { kind: 'rows', rows: [['since the start', wordText(millis)]] },
  }),
};
