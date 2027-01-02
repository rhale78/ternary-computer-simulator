import type { DevicesBlock } from '../../net/protocol';
import { share, lower, upper } from './digits';
import { portFacts, rowsHigh, type PortFacts } from './ports';
import { count, tryteText } from './text';
import type { Diagram, Pins, WirePlan } from './types';

/** Middle of the video memory in the memory map, and the lines and columns of one of its banks. */
const CENTRE = 1_594_323;
const LINES = 243;
/** Dots before the zero of the counters: they have it in the middle of the picture. */
const HALF = { text: 364, blocks: 121 } as const;
const MODES = ['text', 'graphics', 'fine graphics'] as const;

/** The wires of the drawing, and the nets of the circuit that they are. */
const SAME: Readonly<Record<string, string>> = {
  line: 'beam.LINE', glyph_row: 'beam.GLYPH_ROW', address: 'address.ADDRESS', character: 'address.CELL', picture: 'memory.PICTURE', trytes: 'fetched', shape_of_letter: 'characters', here: 'fetched_cursor',
  letter: 'style', window: 'window', kind: 'kind', front: 'dot.FRONT', back: 'dot.BACK', level: 'dot.LEVEL', direct: 'dot.TRYTE', front_colour: 'palette.FRONT_COLOUR', back_colour: 'palette.BACK_COLOUR',
  mixed: 'mixer', start: 'registers.START', cursor: 'registers.CURSOR', shape: 'registers.SHAPE', reads: 'access.READS', written: 'data_amplifier', answer: 'registers.Q',
};

interface CircuitFacts {
  /** The levels of the wires in SAME. */
  wires: Record<string, number | null>;
  /** The counter of the mode that is set, as it stands. */
  counter: number | null;
  /** Dot of the picture, from the left. Less than 0 or past the end in the pause. */
  dot: number | null;
  /** 1 in graphics, 0 in text, -1 in fine graphics. */
  kind: number | null;
  mode: number | null;
  index: number | null;
  window: (number | null)[];
  fetched: (number | null)[];
  slot: number | null;
  seen: boolean;
  outputs: (number | null)[];
  port: PortFacts;
  palette: number[];
}

const trytesOf = (pins: Pins, net: string): (number | null)[] => [0, 1, 2].map((i) => pins.value(net, 9 * i, 9));

/** The second view of U8 when it is made of gates. */
export const VIDEO_CIRCUIT: Diagram<CircuitFacts> = {
  cell: 'VideoChip',
  w: 1000,
  h: 1010,
  source: 'The same circuit as blocks. The values are levels of its real wires.',
  note: 'The counters are two cycles ahead of the monitor. SLOT is 0 on this board: you see the first dot of each cycle.',
  ports: {
    ROW0: ['W', 80], ROW1: ['W', 104], ROW2: ['W', 128], BANK_D: ['W', 175], Q0: ['W', 220], Q1: ['W', 244], Q2: ['W', 268], BANK_SELECT: ['W', 300], READ: ['W', 322], WRITE: ['W', 344],
    SYNC: ['E', 80], RED: ['E', 919], GREEN: ['E', 935], BLUE: ['E', 951],
    SELECT: ['S', 130], REG: ['S', 180], READY: ['S', 230], RW: ['S', 280], D: ['S', 350], SLOT: ['S', 395], RST: ['S', 500], CLK: ['S', 580],
  },
  nets: {
    place: { width: 7, about: 'The dot that the beam will reach in two cycles, in the picture of the mode. The middle of the picture is 0.' },
    line: { width: 6, about: 'The line that the beam draws, with 0 for line 364.' },
    glyph_row: { width: 3, role: 'address', about: 'The row of dots inside the character, from -13 at the top to 2.' },
    address: { width: 11, role: 'address', about: 'The first of the three trytes that are needed there, counted from the middle of the video memory.' },
    character: { width: 11, about: 'Number of the character on the screen, from 0 to 1,999.' },
    picture: { width: 27, about: 'Three trytes in a row, one from each bank.' },
    trytes: { width: 27, about: 'The same three trytes one cycle later. In the text mode they are a character, its colours, and the next character.' },
    shape_of_letter: { width: 9, about: 'Nine dots of the character: dark, half or full.' },
    here: { width: 1, role: 'control', about: 'Plus while the character with the cursor is fetched.' },
    letter: { width: 9, about: 'The nine dots with underline, bold, inverse and cursor.' },
    window: { width: 27, about: 'All that is needed for the dots of this cycle. It waits here while the beam goes over it.' },
    kind: { width: 1, role: 'control', about: 'The lowest trit of the mode: minus is fine graphics, zero is text, plus is graphics.' },
    front: { width: 3, about: 'Colour number of the character, or of the pixel.' },
    back: { width: 3, about: 'Colour number of the ground.' },
    level: { width: 1, about: 'How much of the character this dot has: none, half or all.' },
    direct: { width: 9, about: 'The tryte under the beam. In the graphics mode it is a colour itself.' },
    front_colour: { width: 9, about: 'Red, green and blue of the front colour.' },
    back_colour: { width: 9, about: 'Red, green and blue of the back colour.' },
    mixed: { width: 9, about: 'The colour of the dot. A half dot is halfway between front and back.' },
    start: { width: 18, about: 'Where the picture begins in the video memory.' },
    cursor: { width: 18, about: 'The character with the cursor, from 0 to 1,999.' },
    shape: { width: 1, role: 'control', about: 'Minus hides the cursor, zero is a line, plus a block.' },
    reads: { width: 1, role: 'control', about: 'Plus while the processor reads a port of this chip.' },
    written: { width: 18, about: 'The word on its way from the bus to a register.' },
    answer: { width: 18, about: 'The register on its way to the bus.' },
  },
  blocks: {
    video_memory: {
      title: 'three banks',
      about: 'The processor uses it like any other memory. At the same time the picture reads three trytes in a row, through selecting gates of its own.',
      at: [120, 60, 220, 300],
      pins: {
        ROW0: ['W', 20], ROW1: ['W', 44], ROW2: ['W', 68], BANK_D: ['W', 115], Q0: ['W', 160], Q1: ['W', 184], Q2: ['W', 208], BANK_SELECT: ['W', 240], READ: ['W', 262], WRITE: ['W', 284],
        ADDRESS: ['E', 50], PICTURE: ['E', 160],
      },
    },
    beam_counter: {
      title: 'line and dot',
      about: 'Counts dots for each mode, and lines. It also makes the pulses for the monitor and the blinking of the cursor.',
      at: [700, 50, 220, rowsHigh(3)],
      pins: { PLACE: ['S', 60], LINE: ['S', 140], ROW: ['W', 40], SYNC: ['E', 30] },
    },
    address_former: {
      title: 'from the dot to the tryte',
      about: 'Three adders make the address of the tryte out of line and dot, for all three modes, and add the beginning of the picture.',
      at: [700, 175, 220, rowsHigh(2)],
      pins: { PLACE: ['N', 60], LINE: ['N', 140], ADDRESS: ['W', 25], CHARACTER: ['S', 140], START: ['E', 40] },
    },
    cursor_comparison: { title: 'equal?', about: 'Compares the number of the character with the place of the cursor, trit by trit.', at: [700, 430, 220, 48], pins: { CHARACTER: ['N', 140], CURSOR: ['N', 60], HERE: ['W', 27] } },
    registers: {
      title: 'what programs set',
      about: 'Mode, beginning of the picture, cursor and place in the palette. The orders to take a word come from the port decoder and are not drawn.',
      at: [100, 550, 230, rowsHigh(5) + 5],
      pins: { START: ['N', 150], CURSOR: ['N', 200], SHAPE: ['E', 40], KIND: ['E', 95], ANSWER: ['S', 60], WRITTEN: ['S', 150] },
    },
    bus_driver: { title: 'to and from the bus', about: 'Drives the data bus while a port is read, and amplifies the word from the bus.', at: [100, 740, 230, 48], pins: { ANSWER: ['N', 60], WRITTEN: ['N', 150], BUS: ['E', 24], ENABLE: ['S', 110] }, both: ['BUS'] },
    port_decoder: { title: 'which port', about: 'Tells reads from writes, and finds the register that is meant.', at: [100, 850, 230, rowsHigh(2)], pins: { READS: ['N', 110], SELECT: ['S', 30], REG: ['S', 80], READY: ['S', 130], RW: ['S', 180] } },
    clock_amplifiers: { title: 'to all registers', about: 'Clock and reset go to every register of the chip. Those wires are in the view Circuit and not drawn here.', at: [440, 952, 200, 44], pins: { RST: ['S', 60], CLK: ['S', 140] } },
    fetched_trytes: { title: '27 flip-flops', about: 'Keep the three trytes that came out of the memory at the last clock edge.', at: [430, 185, 170, rowsHigh(3)], pins: { IN: ['W', 35], OUT: ['S', 85] } },
    character_memory: { title: 'the shapes of the letters', about: 'Gives one row of nine dots for the character. This is an array, not a circuit.', at: [430, 310, 170, rowsHigh(2)], pins: { CHARACTER: ['N', 85], ROW: ['E', 30], DOTS: ['S', 85] } },
    style: { title: 'cursor and underline', about: 'Leans, hides, thickens, underlines or inverts the nine dots, and draws the cursor.', at: [430, 415, 170, rowsHigh(2)], pins: { DOTS: ['N', 85], STYLE: ['W', 25], SHAPE: ['W', 45], HERE: ['E', 20], OUT: ['S', 85] } },
    window: { title: '27 flip-flops', about: 'In the text mode the first tryte is replaced by the nine dots. Then all three wait here for the beam.', at: [430, 530, 170, rowsHigh(3)], pins: { LETTER: ['N', 85], TRYTES: ['W', 25], KIND: ['W', 65], OUT: ['S', 85] } },
    dot_picker: {
      title: 'one dot of the window',
      about: 'Five or six dots go by in one clock cycle. SLOT says which of them is meant, and three-way selectors take it out of the window.',
      at: [430, 655, 170, rowsHigh(3)],
      pins: { WINDOW: ['N', 85], KIND: ['W', 25], SLOT: ['W', 60], TRYTE: ['E', 20], LEVEL: ['E', 45], FRONT: ['S', 45], BACK: ['S', 100] },
    },
    palette: { title: '27 colours', about: 'Looks up two colours at the same time, and a third one for the processor. The mark is the front colour.', at: [430, 785, 170, 108], pins: { FRONT: ['N', 45], BACK: ['N', 100], NEW: ['W', 50], FRONT_COLOUR: ['E', 40], BACK_COLOUR: ['E', 65] } },
    colour_mixer: { title: 'the shades between', about: 'Gives the front colour, the back colour, or the middle of both for a half dot.', at: [700, 785, 170, rowsHigh(3)], pins: { FRONT: ['W', 40], BACK: ['W', 65], LEVEL: ['N', 60], OUT: ['S', 60] } },
    path_selector: {
      title: 'which way is used',
      about: 'In the graphics mode the tryte itself is the colour. Outside the picture the three outputs are at their darkest.',
      at: [700, 905, 220, 60],
      pins: { MIXED: ['N', 60], DIRECT: ['N', 200], KIND: ['W', 35], RED: ['E', 14], GREEN: ['E', 30], BLUE: ['E', 46] },
    },
  },
  wires: [
    ...['ROW0', 'ROW1', 'ROW2', 'BANK_D', 'BANK_SELECT', 'READ', 'WRITE'].map((pin): WirePlan => [pin, pin, `video_memory.${pin}`]),
    ...['Q0', 'Q1', 'Q2'].map((pin): WirePlan => [pin, `video_memory.${pin}`, pin]),
    ['CLK', 'CLK', 'clock_amplifiers.CLK'],
    ['RST', 'RST', 'clock_amplifiers.RST'],
    ['SYNC', 'beam_counter.SYNC', 'SYNC'],
    ['place', 'beam_counter.PLACE', 'address_former.PLACE'],
    ['line', 'beam_counter.LINE', 'address_former.LINE'],
    ['glyph_row', 'beam_counter.ROW', 670, 340, 'character_memory.ROW'],
    ['address', 'address_former.ADDRESS', 650, 110, 'video_memory.ADDRESS'],
    ['character', 'address_former.CHARACTER', 'cursor_comparison.CHARACTER'],
    ['here', 'cursor_comparison.HERE', 625, 435, 'style.HERE'],
    ['cursor', 'registers.CURSOR', 402, 760, 'cursor_comparison.CURSOR'],
    ['start', 'registers.START', 390, 950, 215, 'address_former.START'],
    ['shape', 'registers.SHAPE', 365, 460, 'style.SHAPE'],
    ['kind', 'registers.KIND', 410, 940, 'path_selector.KIND'],
    ['kind', [380, 645], 595, 'window.KIND'],
    ['kind', [410, 680], 'dot_picker.KIND'],
    ['picture', 'video_memory.PICTURE', 'fetched_trytes.IN'],
    ['trytes', 'fetched_trytes.OUT', 'character_memory.CHARACTER'],
    ['trytes', [515, 290], 390, 555, 'window.TRYTES'],
    ['trytes', [390, 440], 'style.STYLE'],
    ['shape_of_letter', 'character_memory.DOTS', 'style.DOTS'],
    ['letter', 'style.OUT', 'window.LETTER'],
    ['window', 'window.OUT', 'dot_picker.WINDOW'],
    ['SLOT', 'SLOT', 715, 'dot_picker.SLOT'],
    ['front', 'dot_picker.FRONT', 'palette.FRONT'],
    ['back', 'dot_picker.BACK', 'palette.BACK'],
    ['level', 'dot_picker.LEVEL', 760, 'colour_mixer.LEVEL'],
    ['direct', 'dot_picker.TRYTE', 900, 'path_selector.DIRECT'],
    ['front_colour', 'palette.FRONT_COLOUR', 'colour_mixer.FRONT'],
    ['back_colour', 'palette.BACK_COLOUR', 'colour_mixer.BACK'],
    ['mixed', 'colour_mixer.OUT', 'path_selector.MIXED'],
    ...['RED', 'GREEN', 'BLUE'].map((pin): WirePlan => [pin, `path_selector.${pin}`, pin]),
    ['written', 'bus_driver.WRITTEN', 'registers.WRITTEN'],
    ['written[0..8]', [250, 710], 370, 835, 'palette.NEW'],
    ['answer', 'registers.ANSWER', 'bus_driver.ANSWER'],
    ['D', 'D', 764, 'bus_driver.BUS'],
    ['reads', 'port_decoder.READS', 'bus_driver.ENABLE'],
    ...['REG', 'RW', 'READY', 'SELECT'].map((pin): WirePlan => [pin, pin, `port_decoder.${pin}`]),
  ],
  derive(pins, devices: DevicesBlock | null) {
    const kind = pins.value('kind');
    const counter = pins.value(kind === 1 ? 'beam.BLOCK' : kind === -1 ? 'beam.FINE' : 'beam.TEXT');
    return {
      wires: Object.fromEntries(Object.entries(SAME).map(([wire, net]) => [wire, pins.value(net)])),
      counter,
      dot: counter === null ? null : counter + (kind === 1 ? HALF.blocks : HALF.text),
      kind,
      mode: pins.value('registers.MODE'),
      index: pins.value('registers.INDEX'),
      window: trytesOf(pins, 'window'),
      fetched: trytesOf(pins, 'fetched'),
      slot: pins.value('SLOT'),
      seen: pins.on('dot.SEEN'),
      outputs: ['RED', 'GREEN', 'BLUE'].map((pin) => pins.value(pin)),
      port: portFacts(pins, [['SELECT', 45]], devices, []),
      palette: devices?.video.palette ?? [],
    };
  },
  drive(facts, wires) {
    for (const [wire, value] of Object.entries(facts.wires)) {
      wires.value(wire, value);
    }
    wires.value('place', facts.counter);
  },
  faces({ wires, dot, kind, mode, index, window, fetched, slot, seen, port, palette }) {
    const { line, address, front, back, level, start, cursor, shape, here } = wires as Record<string, number | null>;
    const middle = address === null ? null : upper(address!, 3);
    const names = kind === 0 ? ['character', 'colours', 'next one'] : ['first', 'second', 'third'];
    return {
      video_memory: {
        kind: 'cells',
        reach: [0, 0],
        row: middle === null ? null : share(upper(middle, LINES), LINES),
        column: middle === null ? null : share(lower(middle, LINES), LINES),
        way: 'read',
        text: `[${count(address === null ? null : CENTRE + address!, 9)}]`,
      },
      beam_counter: { kind: 'rows', rows: [['line of 525', count(line === null ? null : line! + HALF.text, 3)], ['dot', count(dot, 3)], ['mode', kind === null ? '?' : MODES[(kind + 3) % 3]!]] },
      address_former: { kind: 'rows', rows: [['picture from', count(start!, 7)], ['this tryte', count(address!, 7)]] },
      cursor_comparison: { kind: 'driver', on: here === 1 },
      registers: {
        kind: 'rows',
        rows: [
          ['45 mode', MODES[mode ?? -1] ?? '?'],
          ['46 start', count(start!, 7)],
          ['47 cursor', count(cursor!, 7)],
          ['48 shape', ['hidden', 'line', 'block'][(shape ?? 9) + 1] ?? '?'],
          ['44 palindex', count(index, 3)],
        ],
      },
      bus_driver: { kind: 'driver', on: port.reads },
      port_decoder: { kind: 'rows', rows: [['port', port.port === null ? 'none' : String(port.port)], ['now', port.port === null ? 'nothing' : port.writes ? 'takes a word' : port.reads ? 'answers' : 'waits']] },
      clock_amplifiers: { kind: 'rows', rows: [] },
      fetched_trytes: { kind: 'rows', rows: fetched.map((tryte, i): [string, string] => [names[i]!, tryteText(tryte)]) },
      character_memory: { kind: 'rows', rows: [['row', count(wires['glyph_row'] == null ? null : wires['glyph_row'] + 13, 3)], ['gives', tryteText(wires['shape_of_letter']!)]] },
      style: { kind: 'rows', rows: [['cursor', here === 1 ? 'here' : 'elsewhere'], ['gives', tryteText(wires['letter']!)]] },
      window: { kind: 'rows', rows: window.map((tryte, i): [string, string] => [kind === 0 && i === 0 ? 'dots' : names[i]!, tryteText(tryte)]) },
      dot_picker: { kind: 'rows', rows: [['dot of cycle', count(slot, 2)], ['front, back', `${count(front!, 3)},${count(back!, 3)}`], ['now', seen ? 'draws' : 'pause']] },
      palette: { kind: 'colours', list: palette, at: front === null ? null : front! + 13, text: `colour ${count(front!, 3)}` },
      colour_mixer: { kind: 'rows', rows: [['front', tryteText(wires['front_colour']!)], ['back', tryteText(wires['back_colour']!)], ['takes', level === 1 ? 'front' : level === 0 ? 'half' : 'back']] },
      path_selector: { kind: 'rows', rows: [['colour', kind === 1 ? 'memory' : 'palette']] },
    };
  },
};
