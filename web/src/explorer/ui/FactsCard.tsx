import { Slot, TritText, classes, decimalRoom } from '../../design';
import type { CardFacts, FactRow } from '../names/facts';
import type { ValueFacts } from '../names/value';
import { tritLines } from './nets';
import './factsCard.css';

/** While the machine runs there is no last step to compare with. The line stays, so that the ones below it do too. */
export const steady = (facts: CardFacts, stands: boolean): CardFacts =>
  facts.before === undefined ? facts : { ...facts, before: facts.before ?? (stands ? 'the same' : 'shown when it stands still') };

/**
 * What a wire or a part is and what it carries now. It knows nothing of the explorer, so any drawing can show one. Every value
 * has the room that the longest one on this wire needs, so nothing moves while the values change.
 */
export function FactsCard({ facts }: { facts: CardFacts }) {
  const { name, own, about, values = [], order, before, rows = [] } = facts;
  return (
    <div className="facts-card">
      {(name || own) && (
        <p className="facts-name">
          {name && <strong>{name}</strong>}
          {own && <small>{own}</small>}
        </p>
      )}
      {values.map(({ label, facts: value, trits }, i) => (
        <div className="facts-value" key={i}>
          {label && <span className="dim">{label}</span>}
          {value || trits ? <Value facts={value} trits={value?.signs.length ?? trits!} /> : <span className="dim">no value yet</span>}
        </div>
      ))}
      {typeof order === 'string' && <p className="facts-order">{order}</p>}
      {about && <p>{about}</p>}
      {(before || rows.length > 0) && (
        <dl>
          {before && <Row label="Before the step" text={before} lines={1} />}
          {rows.map((row) => (
            <Row key={row.label} {...row} />
          ))}
        </dl>
      )}
    </div>
  );
}

function Value({ facts, trits }: { facts: ValueFacts | null; trits: number }) {
  const note = facts ? facts.note : 'no value yet';
  if (trits === 1) {
    return (
      <p className="facts-trit">
        <Slot ch={1}><TritText value={facts?.signs ?? ''} /></Slot> {note}
      </p>
    );
  }
  // A number that cannot be told and the reason why share the same two lines.
  return (
    <>
      <div className="facts-number">
        {facts && facts.decimal !== null ? (
          <>
            <output><Slot ch={decimalRoom(trits)}>{facts.decimal}</Slot></output>
            <span>
              <code>{facts.base27}</code> <small>base 27</small>
            </span>
          </>
        ) : (
          <span className="facts-note">{note}</span>
        )}
      </div>
      <TritLines signs={facts?.signs ?? ' '.repeat(trits)} />
      {facts && facts.parts.length > 0 && (
        <dl>
          {facts.parts.map(({ name, text }) => (
            <Row key={name} label={name} text={text} lines={name === 'Points at' ? 2 : 1} />
          ))}
        </dl>
      )}
    </>
  );
}

/** Many trits, broken at the same places whatever they are. */
export function TritLines({ signs, className }: { signs: string; className?: string }) {
  return (
    <span className={classes('trit-lines', className)}>
      {tritLines(signs).map((line, i) => (
        <TritText key={i} value={line} />
      ))}
    </span>
  );
}

/** @param lines Lines to keep free for a text that changes. */
const Row = ({ label, text, items, lines }: FactRow & { lines?: number }) => (
  <>
    <dt>{label}</dt>
    <dd className={classes(lines === 1 && 'one-line', lines === 2 && 'two-lines')} title={lines === 1 ? text : undefined}>
      {items
        ? items.map(({ name, value, room }, i) => (
            <span className="live-item" key={i}>
              {name} <Slot ch={room}>{value}</Slot>
            </span>
          ))
        : text}
    </dd>
  </>
);
