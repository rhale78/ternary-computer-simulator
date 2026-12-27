import { useRef, useState, type ReactNode } from 'react';
import { CaretDownIcon } from '@phosphor-icons/react/dist/csr/CaretDown';
import { CaretRightIcon } from '@phosphor-icons/react/dist/csr/CaretRight';
import { Button, classes, IconButton, toast } from '../../design';
import { api } from '../../net/api';
import { connection } from '../../net/client';
import type { Parts, Variable } from '../../net/protocol';
import { useStops } from '../calm';
import { parseTyped } from '../model/typed';
import { changeOf, kindOf, PAGE, pageOf, placeText, valueOf, whereParts } from '../model/variables';
import { useAtStops } from './useAtStops';

export interface VariableRowProps {
  variable: Variable;
  /** Instead of its name. */
  label?: string;
  depth?: number;
  /** The machine runs, and the value is that of the last stop. */
  old: boolean;
  /** Instead of its type. */
  note?: ReactNode;
  /** Cells behind the three of the variable. */
  end?: ReactNode;
}

/** A variable with its value and type. Below it, when it is open, its members, its elements, or what it points to. */
export function VariableRow({ variable, label, depth = 0, old, note, end }: VariableRowProps) {
  const [open, setOpen] = useState(false);
  // The words for an unknown value need the room of the type, which is in the tip of the name.
  const known = variable.state === 'known';
  const value = valueOf(variable);
  const before = useBefore(variable);
  const change = old ? null : changeOf(before, variable);
  const where = whereParts(variable);
  const name = label ?? variable.name;
  const role = variable.role === 'parameter' || variable.role === 'static' ? `, ${variable.role}` : '';
  return (
    <>
      <tr className={classes(change !== null && 'reg-changed', !known && 'variable-unknown')}>
        <th scope="row" className="code" style={{ paddingLeft: 6 + 14 * depth }} data-tip={[`${name}: ${variable.type}`, placeText(variable)].filter(Boolean).join(', ')}>
          {where === null ? (
            <span className="variable-caret" />
          ) : (
            <IconButton
              size="s"
              className="variable-caret"
              label={`${open ? 'Close' : 'Open'} ${name}`}
              aria-expanded={open}
              disabled={old && !open}
              icon={open ? <CaretDownIcon size={12} /> : <CaretRightIcon size={12} />}
              onClick={() => setOpen(!open)}
            />
          )}
          {name}
        </th>
        <td className={known ? 'code' : undefined} colSpan={known ? 1 : 2} data-tip={change ?? (value.length > 14 ? value : undefined)}>
          <Value variable={variable} name={name} text={value} fixed={old} />
        </td>
        {known && (
          <td className="variable-type" data-tip={variable.type.length + role.length > 16 ? variable.type + role : undefined}>
            {note ?? variable.type}
            {role}
          </td>
        )}
        {end}
      </tr>
      {open && where !== null && <PartRows variable={variable} address={where} depth={depth + 1} old={old} />}
    </>
  );
}

function PartRows({ variable, address, depth, old }: { variable: Variable; address: number; depth: number; old: boolean }) {
  const [from, setFrom] = useState(0);
  const { first, last, before, after } = pageOf(variable.parts, from);
  const query = new URLSearchParams({ image: variable.image, type: variable.code, address: String(address), from: String(first), count: String(PAGE) }).toString();
  const answer = useAtStops(async () => ({ query, parts: await api.get<Parts>(`/variable?${query}`) }), query, true);
  // While the answer for another place is on its way, the old parts would be wrong ones.
  if (answer?.query !== query) {
    return null;
  }
  return (
    <>
      {answer.parts.items.map((part) => (
        <VariableRow key={part.name} variable={part} depth={depth} old={old} />
      ))}
      {variable.parts > PAGE && variable.code[0] === '[' && (
        <tr>
          <td colSpan={4} style={{ paddingLeft: 6 + 14 * depth }}>
            <Button size="s" variant="quiet" disabled={old || before === null} onClick={() => setFrom(before ?? 0)}>
              Before
            </Button>
            <Button size="s" variant="quiet" disabled={old || after === null} onClick={() => setFrom(after ?? 0)}>
              After
            </Button>{' '}
            {first} to {last} of {variable.parts} elements
          </td>
        </tr>
      )}
    </>
  );
}

/** What stood here at the stop before this one; null when the row is new. */
function useBefore(value: Variable): Variable | null {
  const stop = useStops((state) => state.count);
  const seen = useRef<{ stop: number; now: Variable; before: Variable | null }>({ stop, now: value, before: null });
  if (seen.current.stop !== stop) {
    seen.current = { stop, now: value, before: seen.current.now };
  } else if (seen.current.now !== value) {
    seen.current = { ...seen.current, now: value };
  }
  return seen.current.before;
}

/** A click changes the value, as with the registers. Only where it stands in memory or in a register now. */
function Value({ variable, name, text, fixed }: { variable: Variable; name: string; text: string; fixed: boolean }) {
  const [draft, setDraft] = useState<string | null>(null);
  const kind = kindOf(variable.code);
  const { address, register, value } = variable;
  if (fixed || kind === null || variable.state !== 'known' || value === null || (address === null && register === null)) {
    return text;
  }
  if (draft === null) {
    return (
      <button type="button" className="variable-value code" aria-label={`Change ${name}, now ${text}`} onClick={() => setDraft(kind === 'char' ? /^'(.*)' /.exec(text)![1] : kind === 'pointer' ? String(value) : text)}>
        {text}
      </button>
    );
  }
  const write = (): void => {
    const trytes = parseTyped(kind, draft);
    // Several characters do not fit into one char.
    if (trytes === null || (kind === 'char' && trytes.length !== 1)) {
      toast({ text: `'${draft}' is no value for ${variable.type}.`, level: 'warning' });
      return;
    }
    if (address !== null) {
      connection.send({ t: 'setMemory', address, values: trytes });
    } else if (register !== null) {
      connection.send({ t: 'setRegister', name: register, value: trytes[0] + (trytes[1] ?? 0) * 19683 });
    }
    setDraft(null);
  };
  return (
    <input
      className="field field-s code variable-edit"
      aria-label={`New value of ${name}`}
      autoFocus
      value={draft}
      spellCheck={false}
      onFocus={(event) => event.target.select()}
      onChange={(event) => setDraft(event.target.value)}
      onBlur={() => setDraft(null)}
      onKeyDown={(event) => {
        event.stopPropagation();
        if (event.key === 'Enter') {
          write();
        } else if (event.key === 'Escape') {
          setDraft(null);
        }
      }}
    />
  );
}
