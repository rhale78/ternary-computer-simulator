import type { Level } from './logic';

const PIVOT = { x: 210, y: 26 };
const ARM = 118;
const HANG = 62;
const STEEPEST = 11;

interface Load {
  worth: number;
  /** The thing to be weighed instead of a weight. */
  goods?: boolean;
}

const sum = (loads: readonly Load[]): number => loads.reduce((all, load) => all + load.worth, 0);

/** Weights grow by a constant step from 1 to 27, not three times as large each. */
const sizeOf = (load: Load): number => (load.goods ? 40 : 20 + 6 * Math.round(Math.log(load.worth) / Math.log(3)));

/** Plus puts a weight on the right pan, minus on the left one, beside the goods. */
export function Balance({ levels, weights, goal }: { levels: readonly Level[]; weights: readonly number[]; goal?: number }) {
  const on = (level: Level): Load[] => weights.filter((_, i) => levels[i] === level).map((worth) => ({ worth }));
  const goods: Load[] = goal ? [{ worth: Math.abs(goal), goods: true }] : [];
  const left = [...(goal && goal > 0 ? goods : []), ...on(-1)];
  const right = [...(goal && goal < 0 ? goods : []), ...on(1)];
  const difference = sum(right) - sum(left);
  const angle = STEEPEST * Math.tanh(difference / 5);
  const story = difference === 0 ? 'The scale is level.' : `The ${difference > 0 ? 'right' : 'left'} pan is heavier.`;
  return (
    <svg className="balance" viewBox="0 0 420 158" role="img" aria-label={story}>
      <path className="balance-stand" d={`M${PIVOT.x} ${PIVOT.y}V150M${PIVOT.x - 46} 150h92`} />
      <g className="balance-beam" style={{ transform: `rotate(${angle}deg)`, transformOrigin: `${PIVOT.x}px ${PIVOT.y}px` }}>
        <path d={`M${PIVOT.x - ARM} ${PIVOT.y}h${2 * ARM}`} />
        <path d={`M${PIVOT.x} ${PIVOT.y}v26`} />
      </g>
      <circle className="balance-pivot" cx={PIVOT.x} cy={PIVOT.y} r="5" />
      <Pan side={-1} angle={angle} loads={left} />
      <Pan side={1} angle={angle} loads={right} />
    </svg>
  );
}

function Pan({ side, angle, loads }: { side: -1 | 1; angle: number; loads: readonly Load[] }) {
  const turn = (angle * Math.PI) / 180;
  const x = PIVOT.x + side * ARM * Math.cos(turn);
  const y = PIVOT.y + side * ARM * Math.sin(turn);
  const wide = loads.reduce((all, load) => all + sizeOf(load) + 3, -3);
  let at = -wide / 2;
  return (
    <g className="balance-pan" style={{ transform: `translate(${x}px, ${y}px)` }}>
      <path className="balance-string" d={`M0 0L-62 ${HANG}M0 0L62 ${HANG}`} />
      <path className="balance-dish" d={`M-70 ${HANG}h140c-6 11-20 13-34 13h-72c-14 0-28-2-34-13z`} />
      {loads.map((load) => {
        const size = sizeOf(load);
        const left = at;
        at += size + 3;
        return (
          <g key={load.goods ? 'goods' : load.worth} className={load.goods ? 'balance-goods' : 'balance-weight'}>
            {load.goods ? (
              <rect x={left} y={HANG - 34} width={size} height="34" />
            ) : (
              <path d={`M${left} ${HANG}v${-size + 5}h${size / 2 - 4}v-5h8v5h${size / 2 - 4}v${size - 5}z`} />
            )}
            <text x={left + size / 2} y={HANG - (load.goods ? 12 : size / 2 - 6)}>
              {load.worth}
            </text>
          </g>
        );
      })}
    </g>
  );
}
