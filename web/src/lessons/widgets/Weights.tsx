import { useState } from 'react';
import { Balance } from './Balance';
import { valueOf, type Level } from './logic';
import { TritKey } from './TritKey';

const signed = (value: number): string => (value > 0 ? `+${value}` : String(value));

/** Build a number from the weights 1, 3, 9, 27 ... on a balance scale. */
export function Weights({ trits, goal, onSolved }: { trits: number; goal?: number; onSolved: () => void }) {
  const [levels, setLevels] = useState<Level[]>(() => Array.from({ length: trits }, () => 0));
  const weights = levels.map((_, i) => 3 ** (trits - 1 - i));
  const value = valueOf(levels);
  const change = (place: number, level: Level): void => {
    const next = levels.map((old, i) => (i === place ? level : old));
    setLevels(next);
    if (goal !== undefined && valueOf(next) === goal) {
      onSolved();
    }
  };
  return (
    <div className="widget weights">
      <div className="weights-row">
        {levels.map((level, i) => (
          <div key={weights[i]} className="weights-place">
            <span className="weights-worth">{weights[i]}</span>
            <TritKey value={level} label={`Place worth ${weights[i]}`} onChange={(next) => change(i, next)} />
            <span className="weights-part">{level === 0 ? 0 : signed(level * weights[i])}</span>
          </div>
        ))}
        <output className="weights-sum" aria-label="Value">
          = {value}
        </output>
      </div>
      <Balance levels={levels} weights={weights} goal={goal} />
    </div>
  );
}
