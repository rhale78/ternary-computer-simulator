import { memo } from 'react';
import { classes, formatBase27, NumberField, toTrits } from '../../design';
import { connection } from '../../net/client';
import { REGISTER_NAMES, type CpuBlock } from '../../net/protocol';
import { isFast, useCalm, useStops } from '../calm';
import { explainFlags } from '../model/flags';

const USES: Record<string, string> = {
  A: 'Results of functions, and most sums',
  B: 'Free for any use',
  C: 'Free for any use',
  D: 'Free for any use',
  E: 'Free for any use',
  X: 'Often holds an address. Functions give it back unchanged',
  Y: 'Often holds an address. Functions give it back unchanged',
  FP: 'Frame pointer: the variables of the present function lie around this address',
  SP: 'Stack pointer: the last thing put on the stack lies here',
  PC: 'Program counter: address of the next instruction',
};
const SPECIAL: Record<string, string> = {
  EPC: 'Where the program goes on after the last interrupt or trap',
  EFL: 'The flags at that moment',
  IVEC: 'Address of the interrupt vectors',
  CFG: 'Switches for pipeline, forwarding, prediction, caches, page guard and virtual addresses',
  CAUSE: 'The low four trits: number of the last interrupt or trap. From place 6 up: the page that was refused',
  CYC: 'Counts clock cycles',
  SCR0: 'Scratch paper of the kernel',
  SCR1: 'Scratch paper of the kernel',
};
const READ_ONLY = new Set(['CYC', 'CAUSE']);
const SIGNS = ['-', '0', '+'];
const TONES = ['t-minus', 't-zero', 't-plus'];

const set = (name: string, value: number): void => connection.send({ t: 'setRegister', name, value });

export function Registers() {
  const cpu = useCalm((state) => state.cpu);
  const fast = useCalm((state) => isFast(state.status));
  const before = useStops((state) => state.before);
  if (!cpu) {
    return <p className="quiet-note">The registers appear when the machine is on.</p>;
  }
  const old = fast ? null : (before?.cpu ?? null);
  return (
    <div className="registers">
      <table className="register-table">
        <thead>
          <tr>
            <th scope="col">
              <span className="only-spoken">Register</span>
            </th>
            <th scope="col">Trits</th>
            <th scope="col">Decimal</th>
            <th scope="col">Base 27</th>
          </tr>
        </thead>
        <tbody>
          {REGISTER_NAMES.map((name) => (
            <Register key={name} name={name} use={USES[name]} value={cpu.registers[name]} old={old?.registers[name]} />
          ))}
          <Register name="PC" use={USES.PC} value={cpu.pc} old={old?.pc} />
        </tbody>
      </table>
      <Flags cpu={cpu} old={old} />
      <details className="special">
        <summary>Special registers</summary>
        <table className="register-table">
          <tbody>
            {Object.entries(SPECIAL).map(([name, use]) => {
              const key = name as keyof CpuBlock['special'];
              return <Register key={name} name={name} use={use} value={cpu.special[key]} old={name === 'CYC' ? undefined : old?.special[key]} fixed={READ_ONLY.has(name)} />;
            })}
          </tbody>
        </table>
      </details>
    </div>
  );
}

const Register = memo(function Register({ name, use, value, old, fixed }: { name: string; use: string; value: number; old?: number; fixed?: boolean }) {
  const changed = old !== undefined && old !== value;
  return (
    <tr className={classes(changed && 'reg-changed')}>
      <th scope="row" data-tip={use}>
        {name}
      </th>
      <td>
        <TritCells value={value} onChange={fixed ? undefined : (next) => set(name, next)} label={name} />
      </td>
      <td className="reg-decimal" data-tip={changed ? `Was ${old}` : undefined}>
        {fixed ? <span className="value reg-fixed">{value}</span> : <NumberField size="s" label={`${name} in decimal`} value={value} onChange={(next) => set(name, next)} />}
      </td>
      <td className="value reg-base27">{formatBase27(value, 6)}</td>
    </tr>
  );
});

/** Eighteen trits in groups of three. A click moves one trit on: -, 0, +. The number field does the same for the keyboard. */
function TritCells({ value, label, onChange }: { value: number; label: string; onChange?: (value: number) => void }) {
  const trits = toTrits(value, 18);
  return (
    <span className={classes('trit-cells', onChange && 'trit-cells-live')} role="img" aria-label={`${label} in trits: ${trits.map((trit) => SIGNS[trit + 1]).join('')}`}>
      {trits.map((trit, i) => {
        const place = 17 - i;
        const weight = 3 ** place;
        return (
          <span
            key={i}
            className={TONES[trit + 1]}
            data-tip={`Place ${place}, worth ${weight.toLocaleString('en')}\n${trit === 0 ? 'Adds nothing' : trit > 0 ? 'Added' : 'Subtracted'} here`}
            onClick={() => onChange?.(value + (trit === 1 ? -2 : 1) * weight)}
          >
            {SIGNS[trit + 1]}
          </span>
        );
      })}
    </span>
  );
}

function Flags({ cpu, old }: { cpu: CpuBlock; old: CpuBlock | null }) {
  const before = old ? [old.s, old.c, old.i, old.mode] : null;
  return (
    <ul className="flags" aria-label="Flags">
      {explainFlags(cpu.s, cpu.c, cpu.i, cpu.mode).map((flag, i) => (
        <li key={flag.name} className={classes(before !== null && before[i] !== flag.value && 'reg-changed')}>
          <span className={classes('flag-trit', TONES[flag.value + 1])}>{SIGNS[flag.value + 1]}</span>
          <strong>{flag.title}</strong>
          <span>{flag.meaning}</span>
        </li>
      ))}
    </ul>
  );
}
