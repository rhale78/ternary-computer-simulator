import { classes } from '../design/classes';
import type { DevicesBlock, Trit } from '../net/protocol';
import { BANK, levelAt, pinName, type Outside } from './model';
import { Switch } from './Switch';

export type BankRegisters = DevicesBlock['pins']['banks'][number];

const NOTHING: BankRegisters = { levels: 0, latch: 0, direction: 0, changed: 0, enable: 0 };
const SIGN = { 1: '+', 0: '0', [-1]: '-' } as const;
const COLOUR = { 1: 'is-plus', 0: 'is-zero', [-1]: 'is-minus' } as const;

/** An output is a lamp: dark at 0. An input only says what is on it. */
export const Lamp = ({ level, lit, name }: { level: Trit; lit: boolean; name: string }) => (
  <span className={classes('pin-lamp', lit ? 'is-lamp' : 'is-input', COLOUR[level])} role="img" aria-label={`${name} is ${SIGN[level]}`}>
    {SIGN[level]}
  </span>
);

interface BankProps {
  /** Number of its first pin, 0 or 9. */
  first: number;
  registers: BankRegisters | undefined;
  outside: Outside | undefined;
  springs: boolean;
  disabled: boolean;
  onMove: (pin: number, level: Trit | null) => void;
}

export function Bank({ first, registers = NOTHING, outside, springs, disabled, onMove }: BankProps) {
  const letter = pinName(first)[0];
  return (
    <section className="pin-bank" aria-label={`Bank ${letter}`}>
      <h3>Bank {letter}</h3>
      <ol>
        {Array.from({ length: BANK }, (_, i) => {
          const name = pinName(first + i);
          const isOutput = levelAt(registers.direction, i) > 0;
          const isWatched = !isOutput && levelAt(registers.enable, i) > 0;
          return (
            <li key={name}>
              <span className="pin-contact" aria-hidden />
              <strong>{name}</strong>
              <Lamp level={levelAt(registers.levels, i)} lit={isOutput} name={name} />
              <span className="pin-way" data-tip={isWatched ? 'A program sleeps until this pin changes' : undefined}>
                {isOutput ? 'output' : isWatched ? 'input, awaited' : 'input'}
              </span>
              <Switch name={name} level={outside?.[first + i] ?? null} springs={springs} disabled={disabled || isOutput} onMove={(level) => onMove(first + i, level)} />
            </li>
          );
        })}
      </ol>
    </section>
  );
}
