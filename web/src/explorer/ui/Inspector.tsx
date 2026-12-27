import { lazy, Suspense, useEffect, useMemo, useState, type ReactNode } from 'react';
import { ArrowRightIcon } from '@phosphor-icons/react/dist/csr/ArrowRight';
import { ArrowLeftIcon } from '@phosphor-icons/react/dist/csr/ArrowLeft';
import { ArrowsLeftRightIcon } from '@phosphor-icons/react/dist/csr/ArrowsLeftRight';
import { CornersOutIcon } from '@phosphor-icons/react/dist/csr/CornersOut';
import { LinkSimpleIcon } from '@phosphor-icons/react/dist/csr/LinkSimple';
import { XIcon } from '@phosphor-icons/react/dist/csr/X';
import { Button, IconButton, TritText, classes, toast } from '../../design';
import { useImages } from '../../debugger/programs';
import { pinFacts, pinTrits, wireFacts } from '../names/facts';
import { addSignal } from '../../scope/store';
import { FactsCard, steady } from './FactsCard';
import { cells } from '../../net/api';
import { isSwitching, type CellDto, type DesignDto, type NetRole, type PortDto } from '../../net/protocol';
import type { Spot } from '../draw/renderer';
import type { Part } from '../scene/part';
import type { Stage } from '../scene/stage';
import { Facts } from './facts';
import { LiveValue } from './LiveValue';
import { ends, levelText, mainNet, type End } from './nets';
import { Prose } from './Prose';
import { matches, truthTable } from './table';
import { useLevels } from './useLevels';

const FEW = 6;
const AnalogDialog = lazy(() => import('../../lab/ui/Analog').then((module) => ({ default: module.AnalogDialog })));

export interface InspectorProps {
  stage: Stage;
  design: DesignDto;
  spot: Spot;
  onClose: () => void;
  onLink: () => void;
}

export function Inspector({ stage, design, spot, onClose, onLink }: InspectorProps) {
  return (
    <aside className="inspector on-film" aria-label="About the selection">
      {spot.kind === 'part' ? (
        <PartSheet key={spot.part.path} stage={stage} design={design} part={spot.part} pin={spot.pin?.part === spot.part ? spot.pin.port : null} onClose={onClose} onLink={onLink} />
      ) : (
        <NetSheet stage={stage} spot={spot} onClose={onClose} />
      )}
    </aside>
  );
}

function Head({ title, kind, children, onClose }: { title: string; kind: string; children?: ReactNode; onClose: () => void }) {
  return (
    <header>
      <div>
        <h3>{title}</h3>
        <p>{kind}</p>
      </div>
      {children}
      <IconButton size="s" variant="quiet" label="Close" icon={<XIcon size={14} />} onClick={onClose} />
    </header>
  );
}

const Section = ({ title, children }: { title: string; children: ReactNode }) => (
  <section>
    <h4>{title}</h4>
    {children}
  </section>
);

/** What a part without gates is, and what there is to see in it. */
function insideText({ kit, parent }: Part): string {
  if (kit.blocks) {
    return 'Its pins behave exactly. Inside there is a block diagram that is worked out from the pins and registers, not simulated gates.';
  }
  if (parent?.kit.hasViews) {
    return 'A block of a diagram. The gates that it stands for are in the view Circuit.';
  }
  return parent?.kit.blocks
    ? 'A block of a diagram. What it shows is worked out from the pins and registers of the chip, not simulated.'
    : 'This block is modelled as a whole. Its pins behave exactly, but there are no gates inside to look at.';
}

// -- Parts ------------------------------------------------------------------------------------------------------------

function PartSheet({ stage, design, part, pin, onClose, onLink }: { stage: Stage; design: DesignDto; part: Part; pin: string | null; onClose: () => void; onLink: () => void }) {
  const { cell } = part.kit;
  const [analog, setAnalog] = useState(false);
  const facts = useFacts(design);
  // The pins of a part are wires of the module around it, which is where their levels come from.
  const outside = useLevels(part.parent ?? part);
  const pins = useMemo(() => cell.ports.map((port) => ({ port, trits: pinTrits(part, port.name) })), [cell, part]);
  const signs = (trits: number[]): string | null => (outside && trits.length > 0 ? levelText(outside, trits) : null);
  const { gates, flops, transistors } = cell.totals;
  const size = [plural(gates, 'gate'), plural(flops, 'flip-flop')].filter((text) => text !== null);
  const uses = facts?.uses(cell.name);
  const slow = design.criticalPath.filter((path) => path === part.path || path.startsWith(part.path === '' ? '' : `${part.path}/`)).length;

  return (
    <>
      <Head title={part.parent ? part.label : cell.title} kind={part.parent ? cell.title : 'The whole computer'} onClose={onClose}>
        <IconButton size="s" variant="quiet" label="Copy a link to this part" icon={<LinkSimpleIcon size={14} />} onClick={onLink} />
        {part.kit.opens && <IconButton size="s" variant="quiet" label="Look inside" icon={<CornersOutIcon size={14} />} onClick={() => stage.flyTo(part, true)} />}
      </Head>
      <div className="inspector-body">
        <p className="summary">{cell.summary}</p>
        {cell.kind === 'macro' && !isSwitching(cell) && <p className="dim">{insideText(part)}</p>}

        {pins.length > 0 && (
          <Section title="Pins">
            <table className="pins">
              {pins.map(({ port, trits }) => (
                <tbody
                  key={port.name}
                  ref={port.name === pin ? (row) => row?.scrollIntoView({ block: 'nearest' }) : undefined}
                  className={classes(trits.length > 0 && part.parent && 'linked', port.name === pin && 'pointed')}
                  onClick={() => part.parent && trits.length > 0 && stage.selectNet(part.parent, trits)}
                >
                  <tr>
                    <th scope="row">
                      <Direction port={port} />
                      {part.parent && trits.length > 0 ? <button type="button">{port.name}</button> : port.name}
                    </th>
                    <td>
                      {trits.length > 0 ? <LiveValue signs={signs(trits)} trits={trits.length} /> : <span className="dim">not connected</span>}
                    </td>
                  </tr>
                  {port.doc && (
                    <tr>
                      <td className="pin-doc" colSpan={2}>
                        {port.doc}
                      </td>
                    </tr>
                  )}
                </tbody>
              ))}
            </table>
          </Section>
        )}

        {cell.table && cell.inputs && (
          <Section title="What it does">
            <TruthTable cell={cell} levels={cell.inputs.map((name) => (outside ? (outside[pins.find((pin) => pin.port.name === name)?.trits[0] ?? -1] ?? -1) : -1))} />
          </Section>
        )}

        {cell.kind === 'gate' && (
          <Section title="Voltages">
            <p>What happens between two levels, in picoseconds.</p>
            <Button size="s" onClick={() => setAnalog(true)}>Voltages over time</Button>
            {analog && (
              <Suspense fallback={null}>
                <AnalogDialog cell={cell} title={cell.title} pins={outside ? Object.fromEntries(pins.map(({ port, trits }) => [port.name, outside[trits[0] ?? -1] ?? -1])) : undefined} onClose={() => setAnalog(false)} />
              </Suspense>
            )}
          </Section>
        )}

        {cell.doc && (
          <Section title={cell.kind === 'module' ? 'How it works' : 'More about it'}>
            <Prose text={cell.doc} />
          </Section>
        )}

        {transistors > 0 && (
          <Section title="Size and speed">
            <dl className="facts">
              {size.length > 0 && cell.kind === 'module' && (
                <>
                  <dt>Made of</dt>
                  <dd>{size.join(', ')}</dd>
                </>
              )}
              <dt>Transistors</dt>
              <dd>{transistors.toLocaleString('en')}</dd>
              {facts && <Speed design={design} chain={facts.chain(cell.name)} />}
              {slow > 0 && design.criticalPath.length > 0 && part.parent && (
                <>
                  <dt>Limits the clock</dt>
                  <dd>
                    {cell.kind === 'module'
                      ? `${slow} of the ${design.criticalPath.length} parts on the slowest path ${slow === 1 ? 'is' : 'are'} in here`
                      : `One of the ${design.criticalPath.length} parts on the slowest path`}
                  </dd>
                </>
              )}
            </dl>
          </Section>
        )}

        {uses && uses.total > 1 && (
          <Section title={`Used ${uses.total.toLocaleString('en')} times`}>
            <More
              items={uses.places.map((place) => (
                <li key={place.cell.name}>
                  <button type="button" onClick={() => void show(stage, place.path)}>
                    {place.cell.title}
                  </button>
                  {place.count > 1 && <span className="dim"> {place.count} times</span>}
                </li>
              ))}
            />
          </Section>
        )}
      </div>
    </>
  );
}

function Direction({ port }: { port: PortDto }) {
  const [Icon, label] = port.direction === 'in' ? ([ArrowRightIcon, 'Input'] as const) : port.direction === 'out' ? ([ArrowLeftIcon, 'Output'] as const) : ([ArrowsLeftRightIcon, 'Both ways'] as const);
  return <Icon size={12} weight="bold" aria-label={label} data-tip={label} />;
}

function Speed({ design, chain }: { design: DesignDto; chain: number }) {
  if (chain === 0) {
    return null;
  }
  // The slowest path gives the average delay of a gate with its wire.
  const ns = design.depth > 0 && design.maxHz > 0 ? (chain * 1e9) / (design.maxHz * design.depth) : null;
  return (
    <>
      <dt>Longest way</dt>
      <dd>
        {chain === 1 ? 'one gate' : `${chain} gates in a row`}
        {ns !== null && `, about ${ns < 10 ? ns.toFixed(1) : Math.round(ns)} ns`}
      </dd>
    </>
  );
}

const SIGNS = ['-', '0', '+', '~', '!'];
const Sign = ({ level }: { level: number }) => <TritText value={SIGNS[level] ?? '~'} />;

/** Two inputs make a square, as in the books; more inputs a list. The present case is marked. */
function TruthTable({ cell, levels }: { cell: CellDto; levels: number[] }) {
  const { inputs, rows } = useMemo(() => truthTable(cell), [cell]);
  const now = rows.findIndex((row) => matches(row, levels));
  if (inputs.length === 2) {
    const across = [...new Set(rows.map((row) => row.inputs[0]!))];
    const down = [...new Set(rows.map((row) => row.inputs[1]!))];
    return (
      <table className="truth square">
        <thead>
          <tr>
            <th>
              {inputs[1]} \ {inputs[0]}
            </th>
            {across.map((a) => (
              <th key={a} className={classes(a === levels[0] && 'now-head')}>
                <Sign level={a} />
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {down.map((b) => (
            <tr key={b}>
              <th className={classes(b === levels[1] && 'now-head')}>
                <Sign level={b} />
              </th>
              {across.map((a) => {
                const i = rows.findIndex((row) => row.inputs[0] === a && row.inputs[1] === b);
                return (
                  <td key={a} className={classes(i === now && 'now')} aria-current={i === now || undefined}>
                    <Output value={rows[i]!.output} />
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
    );
  }
  return (
    <div className="truth-scroll">
      <table className="truth">
        <thead>
          <tr>
            {inputs.map((name) => (
              <th key={name}>{name}</th>
            ))}
            <th>{cell.ports.find((port) => port.direction === 'out')?.name ?? 'Y'}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row, i) => (
            <tr key={i} className={classes(i === now && 'now')} aria-current={i === now || undefined}>
              {row.inputs.map((level, k) => (
                <td key={k}>{level === null ? <span className="dim">any</span> : <Sign level={level} />}</td>
              ))}
              <td>
                <Output value={row.output} />
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

const Output = ({ value }: { value: number | string }) => (typeof value === 'number' ? <Sign level={value} /> : <>= {value}</>);

// -- Wires ------------------------------------------------------------------------------------------------------------

const ROLES: Record<NetRole, string> = {
  data: 'Data',
  address: 'Address',
  control: 'Control',
  clock: 'Clock',
  flag: 'Flag',
  power: 'Supply',
};

function NetSheet({ stage, spot, onClose }: { stage: Stage; spot: Extract<Spot, { kind: 'net' }>; onClose: () => void }) {
  const { owner, trits } = spot.trace;
  const images = useImages();
  // The drawing of the place that was clicked may be closed by now, so the page asks for the levels itself.
  const levels = useLevels(spot.at);
  const about = useMemo(() => {
    const { cell, roots, children } = owner.kit;
    return { net: mainNet(cell, roots, trits), ...ends(cell, children.map((kit) => kit.cell), roots, trits) };
  }, [owner, trits]);
  const { net, drivers, readers, ports } = about;
  const facts = useMemo(() => {
    if (levels && !spot.at.levels) {
      spot.at.setLevels(levels, performance.now());
    }
    return steady(wireFacts(spot.at, spot.wire, spot.trace, stage.stoodAt, images), stage.stoodAt !== null);
  }, [levels, spot, stage, images]);
  const pin = spot.pin && pinFacts(spot.pin.part, spot.pin.port, null);
  const count = trits.size;
  const part = count < net.width ? ` (${count} of ${net.width} trits)` : '';
  const { name, about: purpose, values, order, before, own } = facts;
  const probe = (): void => {
    const added = addSignal(owner.path, net.name);
    toast(added ? `${name} is now in the logic analyser.` : 'The logic analyser is full or shows this signal already.');
  };
  return (
    <>
      <Head title={name} kind={`${ROLES[net.role]} ${count === 1 ? 'wire' : `bus, ${count} trits`}, ${owner.parent ? `in ${owner.label}` : 'on the board'}${part}`} onClose={onClose} />
      <div className="inspector-body">
        {pin?.about && (
          <Section title={`Pin ${spot.pin!.port} of ${spot.pin!.part.label}`}>
            <p>{pin.about}</p>
          </Section>
        )}
        <Section title="Carries now">
          <FactsCard facts={{ name: '', own, about: purpose, values, order, before }} />
        </Section>
        <Ends title={drivers.length > 1 ? 'Driven by one of' : 'Driven by'} none={ports.length > 0 ? 'a pin from outside' : 'nothing'} ends={drivers} owner={owner} stage={stage} />
        <Ends title="Read by" none={ports.length > 0 ? 'a pin to the outside' : 'nothing'} ends={readers} owner={owner} stage={stage} />
        {/* The wires between the blocks of a diagram are not in the simulation. */}
        {!owner.kit.blocks && (
          <Button size="s" onClick={probe}>
            Watch in the logic analyser
          </Button>
        )}
      </div>
    </>
  );
}


function Ends({ title, none, ends: list, owner, stage }: { title: string; none: string; ends: End[]; owner: Part; stage: Stage }) {
  return (
    <Section title={title}>
      {list.length === 0 ? (
        <p className="dim">{none}</p>
      ) : (
        <More
          items={list.map((end) => (
            <li key={`${end.index}.${end.port}`}>
              <button type="button" onClick={() => go(stage, owner.child(end.index))}>
                {end.name}.{end.port}
              </button>
              <span className="dim"> {end.title}</span>
            </li>
          ))}
        />
      )}
    </Section>
  );
}

// -- Helpers ----------------------------------------------------------------------------------------------------------

function More({ items }: { items: ReactNode[] }) {
  const [all, setAll] = useState(false);
  const shown = all || items.length <= FEW + 1 ? items : items.slice(0, FEW);
  return (
    <>
      <ul className="places">{shown}</ul>
      {shown.length < items.length && (
        <Button size="s" variant="quiet" onClick={() => setAll(true)}>
          {items.length - shown.length} more
        </Button>
      )}
    </>
  );
}

function go(stage: Stage, part: Part): void {
  stage.select({ kind: 'part', part });
  stage.reveal(part);
}

export async function show(stage: Stage, path: string): Promise<void> {
  // First the sheet, then the flight, which goes to the middle of what the sheet leaves free.
  await stage.visit(path, false, true, (part) => stage.select({ kind: 'part', part }));
}

const plural = (count: number, name: string): string | null => (count === 0 ? null : `${count.toLocaleString('en')} ${name}${count === 1 ? '' : 's'}`);

let known: { hash: string; facts: Promise<Facts> } | null = null;

/** Facts about the whole design are worked out once, when somebody asks for the first time. */
function useFacts(design: DesignDto): Facts | null {
  const [facts, setFacts] = useState<Facts | null>(null);
  useEffect(() => {
    let gone = false;
    if (known?.hash !== design.hash) {
      known = { hash: design.hash, facts: Facts.load(design, (name) => cells.cell(name)) };
    }
    known.facts.then(
      (loaded) => {
        if (!gone) {
          setFacts(loaded);
        }
      },
      () => {
        // The rest of the sheet does not need them. The next selection tries again.
        known = null;
      },
    );
    return () => {
      gone = true;
    };
  }, [design]);
  return facts;
}
