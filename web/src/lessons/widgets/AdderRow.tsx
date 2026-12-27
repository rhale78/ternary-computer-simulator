import { Fragment, useState } from 'react';
import { classes, TritText } from '../../design';
import { addTrits, SIGNS, valueOf, type Level } from './logic';
import { TritKey } from './TritKey';

const START: [Level[], Level[]] = [
  [0, 1, -1, 1],
  [0, 0, 1, 1],
];

/** Two numbers to add by hand, with the carries that run from right to left. */
export function AdderRow({ trits, goal, onSolved }: { trits: number; goal?: [number, number]; onSolved: () => void }) {
  const empty = (): Level[] => Array.from({ length: trits }, () => 0);
  const [[a, b], setNumbers] = useState<[Level[], Level[]]>(() => (goal || trits !== 4 ? [empty(), empty()] : START));
  const { sum, carries } = addTrits(a, b);
  const change = (number: 0 | 1, place: number, level: Level): void => {
    const next: [Level[], Level[]] = [[...a], [...b]];
    next[number][place] = level;
    setNumbers(next);
    if (goal && valueOf(next[0]) === goal[0] && valueOf(next[1]) === goal[1]) {
      onSolved();
    }
  };
  const worth = a.map((_, i) => 3 ** (trits - 1 - i));
  const row = (number: 0 | 1, levels: Level[], name: string) => (
    <Fragment>
      <span className="adder-name">{name}</span>
      <span />
      {levels.map((level, i) => (
        <TritKey key={i} value={level} label={`${name}, place worth ${worth[i]}`} onChange={(next) => change(number, i, next)} />
      ))}
      <span className="adder-value">{valueOf(levels)}</span>
    </Fragment>
  );
  return (
    <div className="widget adder" style={{ gridTemplateColumns: `auto repeat(${trits + 1}, 38px) minmax(48px, auto)` }}>
      <span className="adder-name">Carry</span>
      {carries.map((carry, i) => (
        <span key={i} className={classes('adder-carry', carry !== 0 && 'is-carried')}>
          <TritText value={SIGNS[carry]} />
        </span>
      ))}
      <span />
      <span />
      {row(0, a, 'First')}
      {row(1, b, 'Second')}
      <span className="adder-line" />
      <span className="adder-name">Sum</span>
      <span className="adder-trit">
        <TritText value={SIGNS[carries[0]]} />
      </span>
      {sum.map((trit, i) => (
        <span key={i} className="adder-trit">
          <TritText value={SIGNS[trit]} />
        </span>
      ))}
      <output className="adder-value" aria-label="Sum">
        {valueOf(a) + valueOf(b)}
      </output>
    </div>
  );
}
