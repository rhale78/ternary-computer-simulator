import { useMemo } from 'react';
import { Slot, TritText } from '../design';
import type { PictureBuffer } from '../screen/picture';
import { WIRES } from './Traces';
import { FRAME_MS, frameSums, LINES, lineDots, partOf, PICTURE_LINES, placeAt, voltsOf } from './model';
import type { Beam, Span } from './SignalsView';

interface Props {
  span: Span;
  buffer: PictureBuffer;
  version: number;
  line: number;
  at: number;
}

const BLACK = -9841;
const SYNC = { '-1': 'end of the line', 0: 'the picture is drawn', 1: 'end of the picture' } as const;
const signed = (part: number): string => (part > 0 ? `+${part}` : part < 0 ? `−${-part}` : '0');

/** The four outputs of U8 in the cycle on show, as the circuits have them too. */
export const Wires = ({ beam }: { beam: Beam | null }) => (
  <table className="signals-readout signals-wires">
    <caption>On the wires in this cycle</caption>
    <tbody>
      <tr>
        {[...WIRES, 'SYNC'].map((name) => (
          <th key={name}>{name}</th>
        ))}
      </tr>
      <tr>
        {beam === null ? (
          <td colSpan={4}>changes too fast to be read</td>
        ) : (
          [beam.red, beam.green, beam.blue].map((part, wire) => (
            <td key={WIRES[wire]} className="signals-trits">
              <TritText value={part} width={3} />
            </td>
          ))
        )}
        {beam && (
          <td className="signals-trits">
            <TritText value={beam.sync} width={1} />
          </td>
        )}
      </tr>
    </tbody>
  </table>
);

/** What the cable carries at the place the reader points at. Every value has a room of its own size. */
export function Readout({ span, buffer, version, line, at }: Props) {
  // The buffer stays the same object; `version` says that its content is new.
  const sums = useMemo(() => (span === 'frame' ? frameSums(buffer) : []), [span, buffer, version]);
  const here = span === 'line' ? line : Math.min(LINES - 1, Math.floor(at * LINES));
  const place = placeAt(here, span === 'line' ? at : 0, buffer.width);
  const colour = span === 'line' && place.dot !== null ? (lineDots(buffer, line)?.[place.dot] ?? BLACK) : BLACK;
  return (
    <table className="signals-readout">
      <caption>{span === 'line' ? 'Where you point' : 'The line you point at'}</caption>
      <tbody>
        <tr>
          <th>Time</th>
          <td colSpan={3}>
            {span === 'line' ? (
              <>
                <Slot ch={5} align="end">{place.us.toFixed(2)}</Slot> µs, cycle <Slot ch={5}>{place.cycles.toFixed(1)}</Slot>
              </>
            ) : (
              <>
                <Slot ch={5} align="end">{(at * FRAME_MS).toFixed(2)}</Slot> ms, line <Slot ch={4}>{here}</Slot>
              </>
            )}
          </td>
        </tr>
        <tr>
          <th>Dot</th>
          <td colSpan={3}>{span === 'frame' ? (here < PICTURE_LINES ? `all ${buffer.width}, mean values` : 'none, pause') : place.dot === null ? 'none, pause' : `${place.dot} of ${buffer.width}`}</td>
        </tr>
        {WIRES.map((name, wire) => {
          const part = span === 'line' ? partOf(colour, wire) : (sums[here]?.mean[wire] ?? -13);
          return (
            <tr key={name}>
              <th>{name}</th>
              <td className="signals-trits">{span === 'line' ? <TritText value={part} width={3} /> : ''}</td>
              <td className="signals-number">{span === 'line' ? signed(part) : signed(Math.round(part * 10) / 10)}</td>
              <td className="signals-number">{voltsOf(part).toFixed(3)} V</td>
            </tr>
          );
        })}
        <tr>
          <th>SYNC</th>
          <td className="signals-trits">
            <TritText value={place.sync} width={1} />
          </td>
          <td colSpan={2} className="signals-number">
            {SYNC[place.sync]}
          </td>
        </tr>
      </tbody>
    </table>
  );
}
