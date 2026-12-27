import { useEffect, useMemo, useRef, useState } from 'react';
import { useNavigation } from '../app/navigation';
import { PaneActions } from '../app/Workspace';
import { Button, Choice, Empty, formatHz, NumberField, Toggle } from '../design';
import type { DevicesBlock, Status } from '../net/protocol';
import { useBlocks, useMachine } from '../net/stores';
import { onPicture, latestPicture } from '../screen/feed';
import { PictureBuffer } from '../screen/picture';
import { MiniScreen } from './MiniScreen';
import { blinkIsOn, CYCLES_PER_FRAME, duration, LINES, PICTURE_LINES } from './model';
import { Readout, Wires } from './Readout';
import { Traces } from './Traces';
import './signals.css';

export type Beam = DevicesBlock['video']['beam'];
export type Span = 'line' | 'frame';

/** Up to this clock a line takes a third of a second or longer, and the eye can go along with the beam. */
const READABLE_HZ = 500;
/** Pictures per second while the machine runs fast. A whole frame is more work, and nobody can compare 30 of them per second. */
const PACE = { line: 30, frame: 4 };

export const canFollow = (status: Status | null): boolean => status !== null && (!status.running || (status.clockHz > 0 && status.clockHz <= READABLE_HZ));

/** The monitor cable as an oscilloscope shows it: three colours and SYNC, over one line or over a whole frame. */
export default function SignalsView() {
  useBlocks(['screen', 'devices', 'status'], 30);
  const [span, setSpan] = useState<Span>('line');
  const [chosen, setChosen] = useState(100);
  const [follow, setFollow] = useState(true);
  /** Where the reader looks: part of the time on show, 0 to 1. */
  const [at, setAt] = useState(0.2);
  const powered = useMachine((state) => state.status?.powered ?? true);
  // While the machine runs fast the beam is somewhere else in every block. It would only flicker.
  const beam = useMachine((state) => (canFollow(state.status) ? (state.devices?.video.beam ?? null) : null));
  const clockHz = useMachine((state) => state.status?.clockHz ?? 0);
  const { buffer, version } = usePicture(PACE[span]);

  const following = follow && beam !== null;
  const line = following ? beam.line : chosen;
  // When the machine runs on, the line on which it stood stays on show.
  useEffect(() => {
    if (following) {
      setChosen(line);
    }
  }, [following, line]);

  const choose = (next: number): void => {
    setFollow(false);
    setChosen(Math.max(0, Math.min(LINES - 1, next)));
  };

  if (!powered) {
    return (
      <div className="on-film signals">
        <Empty title="No signal">The computer is switched off, so nothing drives the monitor cable.</Empty>
      </div>
    );
  }
  return (
    <div className="on-film signals">
      <PaneActions>
        <Button size="s" onClick={() => useNavigation.getState().showCircuit('u8', true)} tip="U8 on the board, and the way from its memory to these wires">
          Open the video chip
        </Button>
      </PaneActions>
      <div className="signals-tools">
        <Choice
          size="s"
          label="Time on show"
          value={span}
          onChange={setSpan}
          options={[
            { value: 'line', label: 'One line', tip: '31.8 microseconds' },
            { value: 'frame', label: 'Whole frame', tip: '525 lines, 16.7 milliseconds' },
          ]}
        />
        <NumberField size="s" className="signals-line" label="Line" showLabel min={0} max={LINES - 1} value={line} onChange={choose} />
        <Toggle label="Follow the beam" checked={follow} onChange={setFollow} />
        <p className="signals-hint">
          {span === 'line'
            ? 'Choose another line in the small screen below, or with the arrow keys up and down.'
            : 'Every line of the picture is one narrow column here. The band reaches from its darkest to its brightest dot, the curve is the mean. A click opens the line.'}
        </p>
      </div>
      <Traces span={span} buffer={buffer} version={version} line={line} at={at} beam={beam} onAt={setAt} onLine={choose} onOpen={() => setSpan('line')} />
      <div className="signals-below">
        <div className="signals-side">
          <MiniScreen buffer={buffer} version={version} line={line} beam={beam} onLine={choose} />
          <p className="signals-now" role="status">
            {beam === null
              ? tooFast(clockHz)
              : `${beam.line === line ? `The beam is on this line, line ${line}` : `The beam is on line ${beam.line}, on show is line ${line}`}. ${
                  beam.sync === 0 ? 'It draws the picture.' : beam.sync < 0 ? 'It runs back to the left edge.' : 'It runs back to the top.'
                }`}
          </p>
        </div>
        <div>
          <Readout span={span} buffer={buffer} version={version} line={line} at={at} />
          <Wires beam={beam} />
        </div>
        <Explanation />
      </div>
    </div>
  );
}

/** Why the trace stands still although the beam runs. */
function tooFast(clockHz: number): string {
  const speed =
    clockHz > 0
      ? `At ${formatHz(clockHz)} the beam draws a line in ${duration(CYCLES_PER_FRAME / LINES / clockHz)} and is back on it after ${duration(CYCLES_PER_FRAME / clockHz)}`
      : 'The beam runs as fast as this computer can compute it';
  return `${speed}, too fast to follow. On show is what it draws each time. Pause or slow down to see where it is.`;
}

/** The picture of the machine in a buffer of its own. `version` counts its changes. */
function usePicture(perSecond: number): { buffer: PictureBuffer; version: number } {
  const [buffer] = useState(() => new PictureBuffer());
  const [version, setVersion] = useState(0);
  const last = useRef(0);
  useEffect(() => {
    let timer = 0;
    const draw = (): void => {
      timer = 0;
      last.current = performance.now();
      const picture = latestPicture();
      if (picture && buffer.draw(picture, blinkIsOn(useMachine.getState().status?.cycles ?? 0))) {
        setVersion((count) => count + 1);
      }
    };
    const soon = (): void => {
      // The blocks of a frame arrive one after the other; the picture belongs to the cycle count that comes with it.
      timer ||= window.setTimeout(draw, canFollow(useMachine.getState().status) ? 0 : Math.max(0, 1000 / perSecond - (performance.now() - last.current)));
    };
    const stopPicture = onPicture(soon);
    const stopClock = useMachine.subscribe((state, before) => {
      if (state.status !== before.status && buffer.blinks && blinkIsOn(state.status?.cycles ?? 0) !== blinkIsOn(before.status?.cycles ?? 0)) {
        soon();
      }
    });
    return () => {
      clearTimeout(timer);
      stopPicture();
      stopClock();
    };
  }, [buffer, perSecond]);
  return useMemo(() => ({ buffer, version }), [buffer, version]);
}

const Explanation = () => (
  <dl className="signals-words">
    <dt>What SYNC is for</dt>
    <dd>
      The beam of a tube sweeps from left to right and from top to bottom by itself. It cannot know where a picture begins, so the cable tells it. At − the
      beam goes back to the left edge and starts the next line; at + it goes back to the top and starts the next picture.
    </dd>
    <dt>Why there are pauses</dt>
    <dd>
      Magnets steer the beam, and they need time to bring it back. The colours are black meanwhile, or the way back would draw a bright streak. That costs 6.4
      of the 31.8 microseconds of a line, and {LINES - PICTURE_LINES} of the {LINES} lines of a frame.
    </dd>
    <dt>What is ternary here</dt>
    <dd>
      One wire with three states says &quot;draw&quot;, &quot;end of the line&quot; and &quot;end of the picture&quot;. A binary cable such as VGA has two wires for
      that. Each colour comes as three trits, and the monitor turns them into one of 27 voltages for its electron gun. The traces show that voltage.
    </dd>
    <dt>What is simplified</dt>
    <dd>
      The traces show the picture as the video memory holds it now; a real beam would show a change only from the dot on where it meets it. The pulse fills the
      whole pause, while a real cable rests a moment in front of it and behind it, the front and the back porch. While SYNC is + there are no pulses for the
      single lines. Real voltages do not jump, they climb. The coloured border is added by the Screen view and is not on these wires. All times are those of the
      5 MHz crystal of the board.
    </dd>
  </dl>
);
