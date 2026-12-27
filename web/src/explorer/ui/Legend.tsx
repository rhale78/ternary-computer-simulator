import { InfoIcon } from '@phosphor-icons/react/dist/csr/Info';
import type { ReactNode } from 'react';
import { KeyHint, Popover } from '../../design';
import { DRAWN, outlineOf } from './drawn';

function Line({ kind }: { kind: 'plus' | 'zero' | 'minus' | 'faint' | 'floating' | 'conflict' | 'bus' | 'electrons' | 'selected' }) {
  const color = `var(--t-${kind})`;
  return (
    <svg className="legend-line" viewBox="0 0 56 16" aria-hidden>
      {(kind === 'plus' || kind === 'minus') && <path d="M2 8H54" stroke={color} strokeWidth="3" />}
      {kind === 'zero' && <path d="M2 8H54" stroke={color} strokeWidth="1.5" />}
      {kind === 'faint' && (
        <>
          <path d="M2 4H54" stroke="var(--t-plus)" strokeWidth="1.8" opacity="0.5" />
          <path d="M2 12H54" stroke="var(--t-minus)" strokeWidth="1.8" opacity="0.5" />
        </>
      )}
      {kind === 'floating' && <path d="M2 8H54" stroke={color} strokeWidth="1.5" strokeDasharray="5 4" />}
      {kind === 'conflict' && <path d="M2 8l4-5 6 10 6-10 6 10 6-10 6 10 6-10 6 10 4-5" fill="none" stroke={color} strokeWidth="2" />}
      {kind === 'bus' && (
        <>
          <path d="M2 8H28" stroke="var(--t-zero)" strokeWidth="9" />
          <path d="M28 4.5H54" stroke="var(--t-plus)" strokeWidth="2.4" />
          <path d="M28 8H54" stroke="var(--t-zero)" strokeWidth="1.4" />
          <path d="M28 11.5H54" stroke="var(--t-minus)" strokeWidth="2.4" />
        </>
      )}
      {kind === 'electrons' && (
        <>
          <path d="M2 8H54" stroke="var(--t-minus)" strokeWidth="3" />
          {[8, 20, 32, 44].map((x) => (
            <circle key={x} cx={x} cy="8" r="2.6" fill="var(--silk)" stroke="var(--mask-deep)" />
          ))}
        </>
      )}
      {kind === 'selected' && (
        <>
          <path d="M2 8H54" stroke="var(--gold)" strokeWidth="9" opacity="0.6" />
          <path d="M2 8H54" stroke="var(--t-zero)" strokeWidth="1.5" />
        </>
      )}
    </svg>
  );
}

/** A transistor on its side as in the drawing: what its channel says. */
function Channel({ passes }: { passes: '+' | '0' | '-' | 'between' | 'off' }) {
  const color = { '+': 'var(--t-plus)', '0': 'var(--t-zero)', '-': 'var(--t-minus)' };
  const ends = passes === 'between' ? ([color['+'], color['0']] as const) : passes === 'off' ? (['var(--silk-dim)', 'var(--silk-dim)'] as const) : ([color[passes], color[passes]] as const);
  return (
    <svg className="legend-mark" viewBox="0 0 56 28" aria-hidden fill="none" stroke="var(--silk)" strokeWidth="1.4">
      <path d="M28 1V6M17 6H39" strokeWidth="1.8" />
      <path d="M2 24H12V18" stroke={ends[0]} strokeWidth="2.2" />
      <path d="M54 24H44V18" stroke={ends[1]} strokeWidth="2.2" />
      {passes === 'off' ? (
        <path d="M9 13H18M24 13H32M38 13H47" stroke="var(--silk-dim)" />
      ) : (
        <>
          <path d="M9 9H28V20H9z" fill={ends[0]} stroke="none" />
          <path d="M28 9H47V20H28z" fill={ends[1]} stroke="none" />
          <path d="M9 9H47V20H9z" />
          {passes !== 'between' && (
            <text x="28" y="18.6" textAnchor="middle" fontSize="12" fontWeight="700" fill="var(--ink)" stroke="none">
              {passes}
            </text>
          )}
        </>
      )}
    </svg>
  );
}

/** Marks of the drawing that are no wires. */
function Mark({ kind }: { kind: 'joint' | 'split' | 'busy' | 'path' | 'arrows' | 'n' | 'p' | 'high' | 'flop' | 'signs' | 'number' | 'changed' | 'through' | 'bundle' | 'supply' }) {
  const wire = 'var(--t-plus)';
  return (
    <svg className="legend-mark" viewBox="0 0 56 28" aria-hidden fill="none" stroke="var(--silk)" strokeWidth="1.4">
      {kind === 'joint' && (
        <g stroke={wire} strokeWidth="2.4">
          <path d="M2 14H54M28 14V27" />
          <path d="M25 11h6v6h-6z" fill={wire} stroke="none" />
        </g>
      )}
      {kind === 'split' && (
        <g stroke="var(--t-zero)">
          <path d="M2 14H26" strokeWidth="5" />
          <path d="M28 5V23" stroke="var(--silk-dim)" strokeWidth="3" />
          <path d="M30 8H54M30 14H54M30 20H54" />
        </g>
      )}
      {kind === 'signs' && (
        <g strokeWidth="5">
          <path d="M2 6H54" stroke="var(--t-plus)" />
          <path d="M2 14H54" stroke="var(--t-minus)" />
          <path d="M2 22H54" stroke="var(--t-zero)" />
        </g>
      )}
      {(kind === 'number' || kind === 'changed') && (
        <>
          <path d="M0 14H56" stroke="var(--t-minus)" strokeWidth="5" />
          <path d="M10 6h36v16H10z" fill="var(--mask-deep)" stroke="none" />
          {kind === 'changed' && <path d="M10 6h36v16H10z" fill="var(--gold)" fillOpacity="0.3" stroke="var(--gold)" />}
          <text x="28" y="18" textAnchor="middle" fontSize="11" fill="var(--silk)" stroke="none">
            -364
          </text>
        </>
      )}
      {kind === 'through' && (
        <>
          <path d="M8 2h40v24H8z" />
          <path d="M0 8H42V20H56" stroke="var(--t-minus)" strokeWidth="3" />
          <path d="M0 18H13M13 15v6" stroke="var(--silk-dim)" />
        </>
      )}
      {kind === 'bundle' && <path d="M2 6H12M2 14H54M2 22H12M12 4v20M44 6H54M44 22H54M44 4v20" stroke="var(--silk-dim)" strokeWidth="2.4" />}
      {kind === 'supply' && <path d="M2 14H12M12 7v14M16 10v8M20 12.5v3M34 14H44M44 7v14" />}
      {kind === 'busy' && (
        <>
          <path d="M3 5h22v18H3z" fill="var(--mask-deep)" />
          <path d="M31 5h22v18H31z" fill="#4b8f76" />
        </>
      )}
      {kind === 'path' && <path d="M12 5h32v18H12z" fill="var(--gold)" fillOpacity="0.32" stroke="var(--gold)" />}
      {kind === 'arrows' && (
        <>
          <path d="M2 14H54" stroke="var(--t-minus)" strokeWidth="3" />
          {[10, 26, 42].map((x) => (
            <path key={x} d={`M${x + 6} 14l-9 -5v10z`} fill="var(--silk)" stroke="none" />
          ))}
        </>
      )}
      {(kind === 'n' || kind === 'p' || kind === 'high') && (
        <>
          <path d={kind === 'p' ? 'M8 14h7' : 'M8 14h14'} />
          {kind === 'p' && <circle cx="18.5" cy="14" r="3" />}
          <path d="M23 6V22" strokeWidth={kind === 'high' ? 5 : 1.8} />
          <path d="M30 3v5M30 11.5v5M30 20v5M30 5h8V1M30 23h8v4" />
        </>
      )}
      {kind === 'flop' && <path d="M12 3h32v22H12zM20 25l4 -6l4 6" />}
    </svg>
  );
}

function Drawn({ symbol, ternary }: { symbol: string; ternary: boolean }) {
  const { body, detail, w, h } = outlineOf(symbol, ternary);
  return (
    <svg className="legend-gate" viewBox={`0 0 ${w} ${h}`} aria-hidden fill="none" stroke="var(--silk)" strokeWidth="1.6">
      <path d={body} />
      <path d={detail} />
    </svg>
  );
}

const Item = ({ sign, children }: { sign: ReactNode; children: ReactNode }) => (
  <>
    <dt>{sign}</dt>
    <dd>{children}</dd>
  </>
);

/** What colours, line styles and dots mean, and why most of the picture stands still. */
export function Legend() {
  return (
    <Popover size="s" variant="quiet" icon={<InfoIcon size={16} />} trigger={<span className="wide-only">Legend</span>} label="Legend" tip="What the colours, lines and dots mean" panelClass="legend-sheet">
      {() => (
        <div className="circuit-legend">
          <dl className="on-board">
            <Item sign={<Line kind="plus" />}>
              <b>+</b> &nbsp;+5 V, a thick line
            </Item>
            <Item sign={<Line kind="zero" />}>
              <b>0</b> &nbsp;0 V, a thin line. It is a value like the others, not "off"
            </Item>
            <Item sign={<Line kind="minus" />}>
              <b>-</b> &nbsp;-5 V, a thick line
            </Item>
            <Item sign={<Line kind="faint" />}>Single wires at rest, in a crowded part seen from far away. They light up when they change, and closer up</Item>
            <Item sign={<Line kind="floating" />}>Nobody drives this wire at the moment</Item>
            <Item sign={<Line kind="conflict" />}>Two parts drive it against each other: a fault</Item>
            <Item sign={<Line kind="bus" />}>Several trits side by side. Closer up they separate</Item>
            <Item sign={<Mark kind="signs" />}>A whole bus has the colour of its sign: red above 0, blue below 0, white for 0</Item>
            <Item sign={<Mark kind="number" />}>The number on a bus, or in a register</Item>
            <Item sign={<Mark kind="changed" />}>It changed with the last step</Item>
            <Item sign={<Mark kind="through" />}>A selector: the line inside shows which input is connected through</Item>
            <Item sign={<Line kind="selected" />}>What you selected, on every level it reaches</Item>
            <Item sign={<Line kind="electrons" />}>Electrons on the move</Item>
            <Item sign={<Mark kind="arrows" />}>The same, when your system asks for less motion</Item>
            <Item sign={<Mark kind="joint" />}>A joint. Lines that cross without a dot do not touch</Item>
            <Item sign={<Mark kind="split" />}>Here a bus is taken apart or put together</Item>
            <Item sign={<Mark kind="bundle" />}>A bundle of separate control wires, with its name. It has no number of its own</Item>
            <Item sign={<Mark kind="supply" />}>On the schematic, the supply: three bars for 0 V, one bar with its voltage for the others</Item>
            <Item sign={<Mark kind="busy" />}>The lighter a part, the more of its wires change</Item>
            <Item sign={<Mark kind="path" />}>On the slowest path, when that is shown</Item>
          </dl>
          <h4>Electrons</h4>
          <p>
            They are negative, so they run from the - side to the + side. When a wire falls, its driver pushes electrons into it; when it rises, the driver pulls them out.
          </p>
          <p>
            Dots move only while a wire charges or discharges. <strong>At rest nothing moves</strong>, because CMOS gates draw no steady current: a wire that keeps its value costs nothing.
          </p>
          <p>Time is stretched. In the real circuit a gate needs about two billionths of a second. At a high clock rate single electrons would be a blur, so you see a calm shimmer instead.</p>
          <h4>Gates</h4>
          <dl className="on-board">
            {DRAWN.map(({ symbol, ternary, text }) => (
              <Item key={symbol} sign={<Drawn symbol={symbol} ternary={ternary} />}>
                {text}
              </Item>
            ))}
            <Item sign={<Mark kind="flop" />}>A flip-flop. The wedge is its clock pin: it takes over its input when the clock rises</Item>
          </dl>
          <h4>Inside a gate</h4>
          <dl className="on-board">
            <Item sign={<Channel passes="+" />}>This transistor conducts and passes +. The bar has the colour and the sign of the level</Item>
            <Item sign={<Channel passes="0" />}>It conducts and passes 0</Item>
            <Item sign={<Channel passes="-" />}>It conducts and passes -</Item>
            <Item sign={<Channel passes="between" />}>It conducts between two different levels, so current flows. This happens when a gate made for two levels gets a 0</Item>
            <Item sign={<Channel passes="off" />}>It does not conduct: three thin strokes instead of a bar</Item>
            <Item sign={<Mark kind="n" />}>N transistor: conducts when its gate is high enough above its lower end</Item>
            <Item sign={<Mark kind="p" />}>P transistor, with a bubble: conducts when its gate is far enough below its upper end</Item>
            <Item sign={<Mark kind="high" />}>Thick plate: a high threshold</Item>
          </dl>
          <p>A thick gate plate marks a transistor with a high threshold: it only reacts to a full step of two levels, which is how a gate tells three levels apart.</p>
          <h4>Moving about</h4>
          <dl className="legend-keys">
            <Item sign="Wheel, pinch">Closer or farther, toward the pointer</Item>
            <Item sign="Double-click">Dive into a part</Item>
            <Item sign={<KeyHint keys="Esc" />}>One level up</Item>
            <Item sign="Arrow keys">Next part; with Shift the picture moves</Item>
            <Item sign={<KeyHint keys="Enter" />}>Into the selected part</Item>
            <Item sign={<KeyHint keys="/" />}>Find a part</Item>
            <Item sign={<KeyHint keys="Alt+←" />}>Back to the place before</Item>
          </dl>
        </div>
      )}
    </Popover>
  );
}
