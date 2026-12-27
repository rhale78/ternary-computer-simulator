import { Slot, TritText, ValueText, decimalRoom } from '../../design';
import { useSettings } from '../../app/settings';
import { TritLines } from './FactsCard';
import { textValue } from './nets';

/** A wire or bus as a number with its trits. `trits` is its width, which alone decides how much room the value takes. */
export function LiveValue({ signs, trits }: { signs: string | null; trits: number }) {
  const format = useSettings((settings) => settings.numberFormat);
  if (trits === 1) {
    return (
      <Slot ch={1}>
        <TritText value={signs ?? ''} />
      </Slot>
    );
  }
  const value = signs === null ? null : textValue(signs);
  return (
    <span className="live-value">
      <Slot ch={Math.max(decimalRoom(trits), 'nobody drives it'.length)} align="end">
        {value !== null ? (
          <ValueText value={value} width={trits} format={format === 'trits' ? 'decimal' : format} />
        ) : (
          <span className="dim">{signs === null ? 'not known yet' : /^~+$/.test(signs) ? 'nobody drives it' : 'no number'}</span>
        )}
      </Slot>
      <TritLines className="signs" signs={signs ?? ' '.repeat(trits)} />
    </span>
  );
}
