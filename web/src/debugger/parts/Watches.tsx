import { useState } from 'react';
import { XIcon } from '@phosphor-icons/react/dist/csr/X';
import { load, save } from '../../app/storage';
import { Button, Empty, IconButton, TritText, ValueText } from '../../design';
import { api } from '../../net/api';
import type { EvaluateResult } from '../../net/protocol';
import { isFast, useCalm } from '../calm';
import { explainError } from '../model/expression';
import { useAtStops } from './useAtStops';
import { VariableRow } from './VariableRow';

const evaluate = (expression: string): Promise<EvaluateResult> => api.get<EvaluateResult>(`/evaluate?watch=true&expression=${encodeURIComponent(expression)}`);

export function Watches() {
  const [list, setList] = useState(() => load('watches', { list: [] as string[] }).list);
  const [text, setText] = useState('');
  const change = (next: string[]): void => {
    setList(next);
    save('watches', { list: next });
  };
  const add = (): void => {
    const wanted = text.trim();
    if (wanted) {
      change([...list.filter((item) => item !== wanted), wanted]);
      setText('');
    }
  };
  return (
    <div className="watches">
      <form
        className="view-tools"
        onSubmit={(event) => {
          event.preventDefault();
          add();
        }}
      >
        <input className="field field-s code watch-field" aria-label="New watch" placeholder="total, p->next, v[i] * 3, [SP+2]" value={text} spellCheck={false} onChange={(event) => setText(event.target.value)} />
        <Button size="s" type="submit" disabled={!text.trim()}>
          Watch
        </Button>
      </form>
      {list.length === 0 ? (
        <Empty title="Nothing watched yet">
          Type the name of a variable, a member such as p-&gt;next, an element such as v[i], a register, or a sum. Names of local variables mean those of the function that runs now. Square brackets without a name before them mean the word at an address: [SP+2]. The value is read again at every stop.
        </Empty>
      ) : (
        <table className="watch-table">
          <tbody>
            {list.map((item) => (
              <Watch key={item} expression={item} onRemove={() => change(list.filter((other) => other !== item))} />
            ))}
          </tbody>
        </table>
      )}
    </div>
  );
}

function Watch({ expression, onRemove }: { expression: string; onRemove: () => void }) {
  const fast = useCalm((state) => isFast(state.status));
  const result = useAtStops(() => evaluate(expression), expression);
  const remove = (
    <td className="watch-remove">
      <IconButton size="s" label={`Stop watching ${expression}`} icon={<XIcon size={13} />} onClick={onRemove} />
    </td>
  );
  if (result?.variable) {
    const { variable } = result;
    const note = variable.code === 'i' && variable.value !== null ? <TritText value={variable.value} /> : undefined;
    return <VariableRow variable={variable} label={expression} old={fast} note={note} end={remove} />;
  }
  return (
    <tr>
      <th scope="row" className="code">
        {expression}
      </th>
      {result?.error ? (
        <td colSpan={2} className="wrong">
          {explainError(result.error)}
        </td>
      ) : (
        <>
          <td className={fast ? undefined : 'watch-value'}>{result?.value != null && <ValueText value={result.value} />}</td>
          <td>{result?.value != null && <TritText value={result.value} />}</td>
        </>
      )}
      {remove}
    </tr>
  );
}
