import { Fragment, useEffect, useState, type ReactNode } from 'react';
import { CaretLineLeftIcon } from '@phosphor-icons/react/dist/csr/CaretLineLeft';
import { CaretLineRightIcon } from '@phosphor-icons/react/dist/csr/CaretLineRight';
import { classes, IconButton, Slot, TritText, decimalRoom } from '../../design';
import { tally } from '../../explorer/draw/conduct';
import type { Trit } from '../../net/protocol';
import { useBlocks } from '../../net/stores';
import { enterView } from '../enter';
import { carryWords, resultWords } from '../machineBand';
import { gateNote, momentOf } from '../moment';
import type { Target } from '../gateProbe';
import { useNavigation, type ViewId } from '../navigation';
import { placeWords } from '../railTarget';
import { changeSettings, useSettings } from '../settings';
import { BusDrawing, Fingers, FloorPlan, TinyScreen, TritCells } from './drawings';
import { useGate, useRegister, useShown, useSnapshot, useTarget, type GateState } from './useMoment';
import './rail.css';

export type Level = 'screen' | 'c' | 'assembly' | 'machine' | 'board' | 'cpu' | 'gates' | 'transistors';

interface Band {
  id: Level;
  name: string;
  /** For the tooltip of the collapsed rail and for screen readers. */
  line: string;
  body: ReactNode;
  /** A few words beside the name. */
  note?: string | undefined;
  drawing?: ReactNode;
}

const signText = (trit: Trit): string => (trit === 1 ? '+' : trit === 0 ? '0' : '-');
/** Longest number of a register. */
const WORD_ROOM = decimalRoom(18);

const VIEWS: Record<Level, ViewId> = {
  screen: 'screen', c: 'code', assembly: 'code', machine: 'machine', board: 'explorer', cpu: 'explorer', gates: 'explorer', transistors: 'explorer',
};

/** Opens what a band stands for. Also used by the shortcuts Alt+1 to Alt+8, so both always open what the band shows. */
function openLevel(level: Level, unit: string, gate: string | null): void {
  const { show, showCode, showCircuit } = useNavigation.getState();
  switch (level) {
    case 'screen':
      return show('screen');
    case 'c':
      return showCode(null, 'c');
    case 'assembly':
      return showCode(null, 'asm');
    case 'machine':
      return show('machine');
    case 'board':
      return showCircuit('');
    case 'cpu':
      return showCircuit(unit);
    case 'gates':
      return showCircuit(gate ?? unit);
    case 'transistors':
      return showCircuit(gate ?? unit, true);
  }
}

/** Levels whose view is open right now. */
function useOpenLevels(gate: string | null): Set<Level> {
  const { panes, circuitPath, circuitInside, codeLanguage } = useNavigation();
  const open = new Set<Level>();
  if (panes.includes('screen')) {
    open.add('screen');
  }
  if (panes.includes('code')) {
    if (codeLanguage !== 'asm') {
      open.add('c');
    }
    if (codeLanguage !== 'c') {
      open.add('assembly');
    }
  }
  if (panes.includes('machine')) {
    open.add('machine');
  }
  if (panes.includes('explorer')) {
    open.add(circuitInside ? 'transistors' : circuitPath === '' ? 'board' : gate !== null && circuitPath === gate ? 'gates' : 'cpu');
  }
  return open;
}

/** Lets a value through at most once in `pause` milliseconds, so that the watched gate does not jump about. */
function useSettled<T>(value: T, pause: number): T {
  const [settled, setSettled] = useState(value);
  useEffect(() => {
    if (Object.is(value, settled)) {
      return undefined;
    }
    const timer = setTimeout(() => setSettled(value), settled === null ? 0 : pause);
    return () => clearTimeout(timer);
  }, [value, settled, pause]);
  return settled;
}

/** The pins as a sentence, for screen readers and the folded rail. */
const pinLine = (gate: GateState): string => `${gate.inputs.map(({ name, level }) => `${name} ${level}`).join(', ')} gives ${gate.output.name} ${gate.output.level}`;

/** Name and place of the gate, and below them its live pins or the reason why there are none. */
function GateBody({ target, gate, note }: { target: Target | null; gate: GateState | null; note: string | null }) {
  const probe = target?.probe;
  return (
    <>
      <span className="line one gate-name">{probe ? <><b>{probe.label}</b> {probe.title}</> : (target?.label ?? note ?? LOOKING)}</span>
      <span className="line one place">{probe ? `in ${probe.place}` : target?.why}</span>
      <span className="line one pins">
        {gate ? (
          <>
            {gate.inputs.map(({ name, level }) => (
              <span key={name}>
                {name} <Slot ch={1}><TritText value={level} /></Slot>
              </span>
            ))}
            <span>
              gives {gate.output.name} <Slot ch={1}><TritText value={gate.output.level} /></Slot>
            </span>
          </>
        ) : (
          probe && <span>{note ?? WAITING}</span>
        )}
      </span>
    </>
  );
}

const LOOKING = 'Looking for the gate';
const WAITING = 'Its levels are not computed yet';

/** The transistors: a picture, how many conduct, and which level they pass. */
function TransistorBody({ target, gate, note }: { target: Target | null; gate: GateState | null; note: string | null }) {
  if (!gate) {
    return <span className="line place">{target?.probe ? (note ?? WAITING) : target ? 'No gate, so no transistors to show' : (note ?? LOOKING)}</span>;
  }
  const { all, on, plus, zero, minus, other } = tally(gate.channels);
  // Two digits are enough: the largest cell has 63 transistors.
  const count = (value: number): ReactNode => <Slot ch={2} align="end">{value}</Slot>;
  return (
    <>
      <Fingers channels={gate.channels} />
      <span className="line one">
        {count(on)} of {all} conduct{other > 0 && `, ${other} between levels`}
      </span>
      <span className="line one passes">
        <span>{count(plus)} pass <TritText value="+" /></span>
        <span>{count(zero)} pass <TritText value="0" /></span>
        <span>{count(minus)} pass <TritText value="-" /></span>
      </span>
    </>
  );
}

function transistorLine(gate: GateState): string {
  const { all, on, plus, zero, minus, other } = tally(gate.channels);
  return `${on} of ${all} conduct: ${plus} pass +, ${zero} pass 0, ${minus} pass -${other > 0 ? `, ${other} between levels` : ''}`;
}

/** The module around the selection. The word CPU would be wrong for another chip. */
function ChoiceBody({ target }: { target: Target }) {
  const own = target.holder ?? target;
  return (
    <>
      <span className="line one gate-name"><b>{own.label}</b></span>
      <span className="line two">{own.title.replace(/ module$/, '')}</span>
      <span className="line two place">{own.path.includes('/') ? `in ${placeWords(own.path)}` : 'on the board'}</span>
    </>
  );
}

const inProcessor = (path: string): boolean => /^u1(\/|$)/.test(path);

/** Says what the three bands below speak of, and changes it. */
function Source({ mine, choice, release, take }: { mine: boolean; choice: string | null; release: () => void; take: () => void }) {
  return (
    <li className="rail-source">
      <span>{mine ? 'Your selection' : 'This instruction'}</span>
      {choice !== null && (
        <button type="button" onClick={mine ? release : take} data-tip={mine ? 'The bands below show what you selected in the circuit' : 'The bands below show the working part of each instruction'}>
          {mine ? 'Follow the instruction' : 'Show my selection'}
        </button>
      )}
    </li>
  );
}

export function DepthRail() {
  const open = useSettings((settings) => settings.railOpen);
  useBlocks(['status', 'cpu', 'screen', 'os'], 4, open);
  useBlocks(['status'], 4, !open);
  const snapshot = useSnapshot();
  const status = snapshot?.status ?? null;
  const powered = status?.powered ?? false;
  const cpu = powered ? (snapshot?.cpu ?? null) : null;
  const note = gateNote(status);
  const running = status?.running ?? false;
  const unit = useSettled(status?.where.unit ?? null, running ? 1500 : 0);
  const shown = useShown(unit);
  // Looking for the gate also while the rail is folded, because Alt+7 goes there.
  const target = useTarget(powered ? shown.path : null, status?.designHash ?? null, true);
  const gate = useGate(target?.probe ?? null, open && note === null);
  const register = useRegister(snapshot);
  const levels = useOpenLevels(target?.probe?.path ?? null);
  const moment = status && momentOf(status, snapshot?.os);
  const chosen = shown.mine && target?.path === shown.path ? target : null;
  // Where bands 6 to 8 lead: to what they show.
  const place = chosen ? (chosen.holder?.path ?? chosen.path) : (status?.where.unit ?? '');
  const door = target?.probe?.path ?? chosen?.path ?? null;

  useEffect(() => {
    const order: Level[] = ['screen', 'c', 'assembly', 'machine', 'board', 'cpu', 'gates', 'transistors'];
    const press = (event: KeyboardEvent): void => {
      const level = event.altKey && !event.ctrlKey && !event.metaKey && /^Digit[1-8]$/.test(event.code) ? order[Number(event.code[5]) - 1] : null;
      if (level && !event.defaultPrevented) {
        event.preventDefault();
        openLevel(level, place, door);
        enterView(VIEWS[level]);
      }
    };
    addEventListener('keydown', press);
    return () => removeEventListener('keydown', press);
  }, [place, door]);

  const quiet = status ? 'No power' : 'No signal';
  const bands: Band[] = [
    {
      id: 'screen',
      name: 'Screen',
      line: moment?.screen ?? quiet,
      body: <span className="line">{moment?.screen ?? quiet}</span>,
      drawing: (
        <span className="glass">
          <TinyScreen on={powered} />
        </span>
      ),
    },
    {
      id: 'c',
      name: 'C',
      line: moment ? `${moment.c.code} ${moment.c.place}`.trim() : quiet,
      body: (
        <>
          {moment?.c.code ? <span className="line code-line">{moment.c.code}</span> : <span className="line place">{moment?.c.place ?? quiet}</span>}
          <span className="line place">{(moment?.c.code && moment.c.place) || '\u00a0'}</span>
        </>
      ),
    },
    {
      id: 'assembly',
      name: 'Assembly',
      line: moment ? `${moment.assembly.code} ${moment.assembly.place}`.trim() : quiet,
      body: (
        <>
          <span className="line code-line">{moment?.assembly.code || '\u00a0'}</span>
          <span className="line place">{moment?.assembly.place ?? quiet}</span>
        </>
      ),
    },
    {
      id: 'machine',
      name: 'Machine',
      line: cpu ? `register ${register.name} = ${cpu.registers[register.name]}, last result ${resultWords(cpu.s)}, carry ${carryWords(cpu.c)}` : quiet,
      note: cpu && register.followed ? 'changed last' : undefined,
      body: cpu ? (
        <>
          <span className="line one register-line">
            <span className="wide-word">Register </span><Slot ch={2}><b>{register.name}</b></Slot>= <Slot ch={WORD_ROOM} align="end" className="register-value">{cpu.registers[register.name].toLocaleString('en-US')}</Slot>
          </span>
          <TritCells value={cpu.registers[register.name]} />
          <span className="line one place">Its 18 trits: + above the line, - below</span>
          <span className="line one flag-line">
            <span>Last result</span> <Slot ch={10}><TritText value={signText(cpu.s)} /> {resultWords(cpu.s)}</Slot>
            <span>Carry</span> <Slot ch={4}>{carryWords(cpu.c)}</Slot>
          </span>
        </>
      ) : (
        <span className="line place">{quiet}</span>
      ),
    },
    {
      id: 'board',
      name: 'Board',
      line: moment?.board ?? quiet,
      body: <span className="line">{moment?.board ?? quiet}</span>,
      drawing: <BusDrawing busy={status !== null && !status.halted && status.where.busText !== ''} />,
    },
    {
      id: 'cpu',
      name: chosen && !inProcessor(chosen.path) ? 'Chip' : 'CPU',
      line: chosen ? `${(chosen.holder ?? chosen).label}, ${(chosen.holder ?? chosen).title}` : (moment?.cpu ?? quiet),
      body: chosen ? <ChoiceBody target={chosen} /> : <span className="line">{moment?.cpu ?? quiet}</span>,
      drawing: chosen && !inProcessor(chosen.path) ? undefined : <FloorPlan unit={chosen ? place : status?.halted ? '' : (status?.where.unit ?? '')} />,
    },
    {
      id: 'gates',
      name: 'Gates',
      line: target?.probe ? `${target.probe.label}, ${target.probe.title}, in ${target.probe.place}: ${gate ? pinLine(gate) : (note ?? WAITING)}` : target ? `${target.label}: ${target.why ?? ''}` : (note ?? LOOKING),
      body: <GateBody target={target} gate={gate} note={note} />,
    },
    {
      id: 'transistors',
      name: 'Transistors',
      line: gate ? transistorLine(gate) : (note ?? (target && !target.probe ? 'No gate, so no transistors to show' : WAITING)),
      body: <TransistorBody target={target} gate={gate} note={note} />,
    },
  ];

  return (
    <nav className={classes('rail', !open && 'rail-closed')} aria-label="Depth: the same moment on eight levels">
      <ol>
        {bands.map((band, i) => (
          <Fragment key={band.id}>
          {band.id === 'cpu' && <Source {...shown} />}
          <li className={`band band-${band.id}`}>
            <button
              type="button"
              aria-current={levels.has(band.id) || undefined}
              aria-label={`${band.name}: ${band.line}`}
              data-tip={open ? undefined : `${band.name}: ${band.line}`}
              onClick={() => {
                openLevel(band.id, place, door);
                if (band.id === 'screen') {
                  // Whoever clicks a screen wants to type there next.
                  enterView('screen');
                }
              }}
            >
              {band.drawing}
              <span className="depth">{i + 1}</span>
              <span className="band-text">
                <strong>{band.name}{band.note && <small>{band.note}</small>}</strong>
                {band.body}
              </span>
            </button>
          </li>
          </Fragment>
        ))}
      </ol>
      <IconButton
        className="rail-fold"
        size="s"
        label={open ? 'Fold the rail' : 'Unfold the rail'}
        icon={open ? <CaretLineLeftIcon size={14} /> : <CaretLineRightIcon size={14} />}
        onClick={() => changeSettings({ railOpen: !open })}
      />
    </nav>
  );
}
