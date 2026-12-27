import { useEffect, useRef, useState } from 'react';
import { CaretDownIcon } from '@phosphor-icons/react/dist/csr/CaretDown';
import { CaretLeftIcon } from '@phosphor-icons/react/dist/csr/CaretLeft';
import { CaretRightIcon } from '@phosphor-icons/react/dist/csr/CaretRight';
import { CaretUpIcon } from '@phosphor-icons/react/dist/csr/CaretUp';
import { changeSettings, useSettings } from '../../app/settings';
import { Button, Choice, classes, IconButton, ValueText } from '../../design';
import { api } from '../../net/api';
import type { Change, Executed, Explained, PlaceValue } from '../../net/protocol';
import { useMachine } from '../../net/stores';
import { isFast, useCalm } from '../calm';
import { ageText, neighbour, outcomeOf, showValue } from '../model/card';
import { colourAssembly } from '../model/syntax';
import { useAtStops } from './useAtStops';

/** One sample in two seconds: time enough to read a sentence. */
const SAMPLES_PER_SECOND = 0.5;

export interface InstructionCardProps {
  /** The instruction at the marker. */
  address: number | null;
  /** An execution the reader has chosen, or null for the newest. */
  chosen: number | null;
  onChoose: (id: number | null) => void;
}

/** Under the listing: what the last instruction did, and what the next one will do, in plain words. Its height never changes. */
export function InstructionCard({ address, chosen, onChoose }: InstructionCardProps) {
  const open = useSettings((state) => state.instructionCard);
  const fast = useCalm((state) => isFast(state.status));
  const powered = useCalm((state) => state.status?.powered ?? false);
  const ended = useCalm((state) => state.status?.halted === true && state.status.stop?.kind === 'halt' && state.status.bare !== null);
  const [side, setSide] = useState<'done' | 'next'>('done');
  return (
    <section className={classes('instruction-card', !open && 'instruction-card-folded')} aria-label="Instruction explained">
      <header>
        <Button size="s" variant="quiet" icon={open ? <CaretDownIcon size={14} /> : <CaretUpIcon size={14} />} aria-expanded={open} onClick={() => changeSettings({ instructionCard: !open })}>
          Instruction explained
        </Button>
        {open && <Trail chosen={chosen} onChoose={onChoose} fast={fast} />}
        {open && (
          <Choice
            size="s"
            className="card-sides"
            label="Instruction"
            value={side}
            onChange={setSide}
            options={[
              { value: 'done', label: 'Done' },
              { value: 'next', label: 'Next' },
            ]}
          />
        )}
      </header>
      {open && (
        <div className={`card-body card-show-${side}`}>
          <Done chosen={chosen} fast={fast} />
          {!powered ? (
            <Side name="Next" className="card-next" note="The machine is off." />
          ) : fast ? (
            <Side name="Next" className="card-next" note="It changes too often to be read. Pause, step or choose a slower clock." />
          ) : ended ? (
            <Side name="Next" className="card-next" note="Nothing. The processor sleeps, and with interrupts held off nothing wakes it." />
          ) : (
            <Next address={address} />
          )}
        </div>
      )}
    </section>
  );
}

function Trail({ chosen, onChoose, fast }: { chosen: number | null; onChoose: (id: number | null) => void; fast: boolean }) {
  const entries = useCalm((state) => state.trace?.entries, 1);
  const older = fast || !entries ? null : neighbour(entries, chosen, -1);
  const newer = fast || !entries ? null : neighbour(entries, chosen, 1);
  const newest = entries?.at(-1)?.id ?? null;
  return (
    <span className="card-trail">
      <IconButton size="s" label="The one before" tip="The instruction executed before this one" icon={<CaretLeftIcon size={14} />} disabled={older === null} onClick={() => onChoose(older)} />
      <IconButton
        size="s"
        label="The one after"
        tip="The instruction executed after this one"
        icon={<CaretRightIcon size={14} />}
        disabled={newer === null}
        onClick={() => onChoose(newer === newest ? null : newer)}
      />
    </span>
  );
}

function Done({ chosen, fast }: { chosen: number | null; fast: boolean }) {
  const last = useCalm((state) => state.trace?.last ?? null, SAMPLES_PER_SECOND);
  const now = useCalm((state) => state.status?.instructions ?? 0, SAMPLES_PER_SECOND);
  const older = useExecution(chosen);
  const shown = chosen === null ? last : older.execution;
  const name = fast ? 'A sample' : 'Done';
  if (!shown) {
    return (
      <Side
        name={name}
        className="card-done"
        note={older.problem ?? (chosen !== null ? '' : 'Nothing has been written down yet. Step once, or run with a clock of at most 2 kHz to see the circuits instruction by instruction.')}
      />
    );
  }
  const { instruction, changes, fault } = shown;
  return (
    <Side name={name} when={fast ? 'one every two seconds' : ageText(shown.instructions, now)} className="card-done" explained={instruction}>
      {fault && <p className="card-fault">{fault}</p>}
      <Reads places={instruction.reads} />
      {changes.length === 0 ? (
        <p className="card-quiet">It wrote nothing, apart from moving on to the next instruction.</p>
      ) : (
        <table className="card-changes">
          <thead>
            <tr>
              <th scope="col">Written</th>
              <th scope="col">Before</th>
              <th scope="col">After</th>
              <td />
            </tr>
          </thead>
          <tbody>
            {changes.map((change, i) => (
              <ChangeRow key={i} change={change} />
            ))}
          </tbody>
        </table>
      )}
    </Side>
  );
}

const NOTES = { changed: '', same: 'same value', unknown: '' };

function ChangeRow({ change }: { change: Change }) {
  const outcome = outcomeOf(change);
  return (
    <tr className={`card-${outcome}`}>
      <th scope="row">{change.name}</th>
      <td>
        <Shown value={change.before} place={change} missing="The old value is not known" />
      </td>
      <td>
        <Shown value={change.after} place={change} missing="The new value is not known" />
      </td>
      <td className="card-note">{NOTES[outcome]}</td>
    </tr>
  );
}

function Shown({ value, place, missing }: { value: number | null; place: { kind: Change['kind']; trits: number }; missing: string }) {
  if (value === null || place.kind === 'flag') {
    return (
      <span className="value" data-tip={value === null ? missing : undefined}>
        {showValue(value, place.kind)}
      </span>
    );
  }
  return <ValueText value={value} width={place.trits} />;
}

function Next({ address }: { address: number | null }) {
  const explained = useAtStops(() => (address === null ? Promise.resolve(null) : api.get<Explained>(`/explain?address=${address}`)), String(address));
  const inCircuits = useCalm((state) => (state.status?.where.stage ?? '') !== '');
  if (!explained || explained.address !== address) {
    return <Side name="Next" className="card-next" note="" />;
  }
  return (
    <Side name="Next" className="card-next" explained={explained}>
      <Reads places={explained.reads} />
      <p>
        <span className="card-label">May write</span> {explained.writes.length === 0 ? 'nothing' : explained.writes.map((place) => place.name).join(', ')}
      </p>
      {inCircuits && <p className="card-quiet">Older instructions may still be under way in the circuits, so a value read here can still change.</p>}
    </Side>
  );
}

function Reads({ places }: { places: PlaceValue[] }) {
  return (
    <p>
      <span className="card-label">Reads</span>{' '}
      {places.length === 0
        ? 'nothing'
        : places.map((place, i) => (
            <span key={i} className="card-read">
              {place.name} = <Shown value={place.value} place={place} missing="Only known once it runs" />
            </span>
          ))}
    </p>
  );
}

interface SideProps {
  name: string;
  when?: string;
  className: string;
  explained?: Explained;
  /** Said instead of everything else. */
  note?: string;
  children?: React.ReactNode;
}

function Side({ name, when, className, explained, note, children }: SideProps) {
  const assembly = explained && colourAssembly(explained.text);
  return (
    <div className={`card-side ${className}`} tabIndex={0} role="group" aria-label={name}>
      <p className="card-title">
        <span className="card-name">{name}</span>
        {assembly && (
          <code>
            <b>{assembly.name}</b> {assembly.operands}
          </code>
        )}
        {when && <span className="card-when">{when}</span>}
      </p>
      {note !== undefined && <p className="card-quiet">{note}</p>}
      {explained && (
        <>
          <p className="card-sentence">{explained.sentence}</p>
          {children}
          {explained.flags && <p>{explained.flags}</p>}
          {explained.note && <p>{explained.note}</p>}
          <p className="card-quiet">
            {explained.place ? `${explained.place}, address ` : 'Address '}
            {explained.address}. {explained.trytes.length === 1 ? 'Tryte' : 'Trytes'} {explained.trytes.join(' ')}. {explained.form}
          </p>
        </>
      )}
    </div>
  );
}

function useExecution(id: number | null): { execution: Executed | null; problem: string | null } {
  const [answer, setAnswer] = useState<{ id: number; execution: Executed | null; problem: string | null } | null>(null);
  const wanted = useRef(id);
  wanted.current = id;
  useEffect(() => {
    if (id !== null) {
      api.get<Executed>(`/trace/${id}`).then(
        (execution) => wanted.current === id && setAnswer({ id, execution, problem: null }),
        (error: unknown) => wanted.current === id && setAnswer({ id, execution: null, problem: error instanceof Error ? error.message : 'It could not be read.' }),
      );
    }
  }, [id]);
  // The one from before stays until the new one is there, so nothing blinks.
  return id === null || answer === null ? { execution: useMachine.getState().trace?.last ?? null, problem: null } : answer;
}
