import { useEffect, useState } from 'react';
import { Choice, classes, Empty, TritText } from '../../design';
import { cells } from '../../net/api';
import type { CellDto } from '../../net/protocol';
import { gateIndex, SIGNS, type Level } from './logic';
import { TritKey } from './TritKey';

const LEVELS: readonly Level[] = [-1, 0, 1];
const YES_NO: readonly Level[] = [-1, 1];

/** Try a gate from the library of the machine: set its inputs, read its output and find the case in its table. */
export function GateBench({ names }: { names: string[] }) {
  const [name, setName] = useState(names[0]);
  const [gates, setGates] = useState<CellDto[] | null>(null);
  const [failed, setFailed] = useState(false);
  const [inputs, setInputs] = useState<Level[]>([1, 1, 1]);
  const wanted = names.join();
  useEffect(() => {
    let gone = false;
    Promise.all(wanted.split(',').map((gate) => cells.cell(gate))).then(
      (loaded) => !gone && setGates(loaded),
      () => !gone && setFailed(true),
    );
    return () => {
      gone = true;
    };
  }, [wanted]);
  if (failed) {
    return <Empty title="The gates did not arrive">They come from the running machine. Reload this page when the server answers again.</Empty>;
  }
  const gate = gates?.find((candidate) => candidate.name === name);
  if (!gate) {
    return <div className="widget gate-bench" aria-busy="true" />;
  }
  const ports = gate.ports.filter((port) => port.direction === 'in');
  const at = ports.map((port, i) => (port.binary && inputs[i] === 0 ? 1 : inputs[i])) as Level[];
  const output = (levels: readonly Level[]): Level => ((gate.table?.[gateIndex(levels)] ?? 1) - 1) as Level;
  return (
    <div className="widget gate-bench">
      {names.length > 1 && (
        <Choice label="Gate" value={name} onChange={setName} options={names.map((option) => ({ value: option, label: option }))} />
      )}
      <div className="gate-body">
        <div className="gate-try">
          <div className="gate-inputs">
            {ports.map((port, i) => (
              <TritKey
                key={port.name}
                label={`Input ${port.name}`}
                binary={port.binary}
                value={at[i]}
                onChange={(level) => setInputs(inputs.map((old, j) => (j === i ? level : old)))}
              />
            ))}
          </div>
          <div className="gate-box">{gate.name}</div>
          <output className="gate-output" aria-label="Output">
            <TritText value={SIGNS[output(at)]} />
          </output>
        </div>
        <GateTable gate={gate} at={at} output={output} />
      </div>
      <p className="widget-note">
        {gate.summary} It takes {gate.totals.transistors} transistors.
      </p>
    </div>
  );
}

function GateTable({ gate, at, output }: { gate: CellDto; at: readonly Level[]; output: (levels: readonly Level[]) => Level }) {
  const [a, b] = gate.ports.filter((port) => port.direction === 'in');
  const across = a.binary ? YES_NO : LEVELS;
  const down: readonly (Level | null)[] = b ? (b.binary ? YES_NO : LEVELS) : [null];
  return (
    <table className="gate-table">
      <caption>{b ? `${a.name} across, ${b.name} down` : `${a.name} across`}</caption>
      <thead>
        <tr>
          {b && <td />}
          {across.map((level) => (
            <th key={level} scope="col">
              <TritText value={SIGNS[level]} />
            </th>
          ))}
        </tr>
      </thead>
      <tbody>
        {down.map((row) => (
          <tr key={row ?? 'only'}>
            {row !== null && (
              <th scope="row">
                <TritText value={SIGNS[row]} />
              </th>
            )}
            {across.map((column) => {
              const levels = row === null ? [column] : [column, row];
              const here = levels.every((level, i) => level === at[i]);
              return (
                <td key={column} className={classes(here && 'is-here')} aria-current={here || undefined}>
                  <TritText value={SIGNS[output(levels)]} />
                </td>
              );
            })}
          </tr>
        ))}
      </tbody>
    </table>
  );
}
