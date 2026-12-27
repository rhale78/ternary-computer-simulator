import { EyeIcon } from '@phosphor-icons/react/dist/csr/Eye';
import { Button, Popover, Toggle } from '../../design';
import { DEFAULT_FILTERS, type Filters } from '../scene/filters';

const WIRES: [keyof Filters, string, string][] = [
  ['data', 'Data', 'Numbers on their way'],
  ['address', 'Address', 'Where in memory'],
  ['control', 'Control', 'What to do, and when'],
  ['clock', 'Clock and reset', 'The beat that every register follows'],
  ['flag', 'Flags', 'Sign, carry and overflow of results'],
  ['power', 'Power', '+5 V, 0 V and -5 V'],
];

const DRAWING: [keyof Filters, string, string][] = [
  ['passives', 'Small parts', 'Resistors, capacitors, lamps'],
  ['labels', 'Names', 'Of parts, pins and wires'],
  ['values', 'Values', 'The number on every bus'],
  ['electrons', 'Electrons', 'Dots along wires that charge or discharge'],
  ['activity', 'Activity', 'Busy parts are lighter'],
  ['critical', 'Slowest path', 'The gates that limit the clock'],
];

/** What the drawing shows. Hidden things leave gaps; nothing moves. */
export function Show({ filters, onChange }: { filters: Filters; onChange: (filters: Filters) => void }) {
  const list = (entries: [keyof Filters, string, string][]) =>
    entries.map(([key, label, help]) => <Toggle key={key} label={label} help={help} checked={filters[key]} onChange={(on) => onChange({ ...filters, [key]: on })} />);
  const changed = (Object.keys(DEFAULT_FILTERS) as (keyof Filters)[]).some((key) => filters[key] !== DEFAULT_FILTERS[key]);
  return (
    <Popover size="s" variant="quiet" icon={<EyeIcon size={16} />} trigger={<span className="wide-only">Show</span>} label="Show" tip="Choose what the drawing shows" panelClass="show-sheet">
      {() => (
        <>
          <div className="show-columns">
            <fieldset>
              <legend>Wires</legend>
              {list(WIRES)}
            </fieldset>
            <fieldset>
              <legend>Drawing</legend>
              {list(DRAWING)}
            </fieldset>
          </div>
          <Button size="s" disabled={!changed} onClick={() => onChange(DEFAULT_FILTERS)}>
            Show everything as usual
          </Button>
        </>
      )}
    </Popover>
  );
}
