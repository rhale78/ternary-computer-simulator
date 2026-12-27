import { create } from 'zustand';
import { load, save } from './storage';

export const VIEW_IDS = [
  'screen',
  'explorer',
  'datapath',
  'code',
  'machine',
  'pipeline',
  'caches',
  'system',
  'performance',
  'scope',
  'signals',
  'pins',
  'lessons',
  'lab',
  'files',
] as const;
export type ViewId = (typeof VIEW_IDS)[number];

export const SECTIONS = ['computer', 'lessons', 'lab', 'files'] as const;
export type Section = (typeof SECTIONS)[number];

export const MAX_PANES = 3;

/** Something the user pointed at. Every view may show it in its own way. */
export type Selection =
  | { kind: 'part'; path: string }
  | { kind: 'net'; path: string; net: number }
  | { kind: 'address'; address: number }
  | { kind: 'register'; name: string }
  | { kind: 'process'; pid: number }
  | null;

type Layouts = Record<Section, ViewId[]>;

export const DEFAULT_LAYOUTS: Layouts = {
  computer: ['screen', 'explorer'],
  lessons: ['lessons', 'screen'],
  lab: ['lab'],
  files: ['files'],
};

/** Workspaces for the four usual ways to look at the computer. */
export const PRESETS: { id: string; label: string; help: string; panes: ViewId[] }[] = [
  { id: 'use', label: 'Use', help: 'The screen, as large as possible', panes: ['screen'] },
  { id: 'watch', label: 'Watch', help: 'The screen beside the circuits that produce it', panes: ['screen', 'explorer'] },
  { id: 'debug', label: 'Debug', help: 'Code, registers and memory, and the screen', panes: ['code', 'machine', 'screen'] },
  { id: 'cpu', label: 'Processor', help: 'The processor block by block, as large as possible', panes: ['datapath'] },
  { id: 'study', label: 'Study', help: 'A lesson beside the circuits', panes: ['lessons', 'explorer'] },
];

interface Navigation {
  section: Section;
  /** Views in the panes of the current section, left to right. */
  panes: ViewId[];
  layouts: Layouts;
  /** Pane the user worked in last. */
  active: number;
  /** Part of the circuit the explorer looks at. Setting it moves the camera there. */
  circuitPath: string;
  /** Show the inside of that part (the transistors of a gate) instead of the part among its neighbours. */
  circuitInside: boolean;
  /** The part that the view of the circuit is in right now, or null while nothing is drawn. Only the explorer sets it. */
  circuitAt: string | null;
  /** A net of that part that was asked for, or null when the part itself is meant. */
  circuitNet: number | null;
  /** Counts requests, so that asking for the same part again moves the camera back to it. */
  circuitVisit: number;
  /** The explorer follows the working part of the current instruction. */
  follow: boolean;
  /** Address the code view should show; null follows the program counter. */
  codeAddress: number | null;
  /** What the code view should show, when someone asked for it: C, assembly or both. */
  codeLanguage: 'c' | 'asm' | 'both';
  selection: Selection;
  /** Shows a view, in the pane that already has it or else in the last pane. A lesson stays where it is. */
  show: (view: ViewId) => void;
  showCircuit: (path: string, inside?: boolean, net?: number | null) => void;
  showCode: (address: number | null, language?: 'c' | 'asm' | 'both') => void;
  setPanes: (panes: ViewId[]) => void;
  setPane: (index: number, view: ViewId) => void;
  addPane: () => void;
  closePane: (index: number) => void;
  setActive: (index: number) => void;
  setSection: (section: Section, panes?: ViewId[]) => void;
  setFollow: (follow: boolean) => void;
  select: (selection: Selection) => void;
}

const isView = (text: string): text is ViewId => (VIEW_IDS as readonly string[]).includes(text);
const isSection = (text: string): text is Section => (SECTIONS as readonly string[]).includes(text);

/** The views of a list that exist, each once and no more than fit; null when none is left. */
function knownViews(list: unknown): ViewId[] | null {
  const panes = [...new Set((Array.isArray(list) ? list : []).filter((id): id is ViewId => typeof id === 'string' && isView(id)))].slice(0, MAX_PANES);
  return panes.length > 0 ? panes : null;
}

/** The address bar holds the place: #computer/code,machine */
export const writeHash = (section: Section, panes: readonly ViewId[]): string => `#${section}/${panes.join(',')}`;

export function readHash(hash: string): { section: Section; panes: ViewId[] | null } | null {
  const [section, list] = hash.replace(/^#/, '').split('/');
  if (!isSection(section)) {
    return null;
  }
  return { section, panes: knownViews((list ?? '').split(',')) };
}

function start(): Pick<Navigation, 'section' | 'panes' | 'layouts'> {
  const saved = load('layout', DEFAULT_LAYOUTS);
  const layouts = Object.fromEntries(SECTIONS.map((section) => [section, knownViews(saved[section]) ?? DEFAULT_LAYOUTS[section]])) as Layouts;
  const place = readHash(typeof location === 'undefined' ? '' : location.hash);
  const section = place?.section ?? 'computer';
  const panes = place?.panes ?? layouts[section];
  return { section, panes, layouts: { ...layouts, [section]: panes } };
}

export const useNavigation = create<Navigation>((set, get) => {
  const arrange = (section: Section, panes: ViewId[], active: number): void =>
    set({ section, panes, active, layouts: { ...get().layouts, [section]: panes } });

  return {
    ...start(),
    active: 0,
    circuitPath: '',
    circuitInside: false,
    circuitAt: null,
    circuitNet: null,
    circuitVisit: 0,
    follow: false,
    codeAddress: null,
    codeLanguage: 'both',
    selection: null,
    show: (view) => {
      const { section, panes, layouts } = get();
      if (panes.includes(view)) {
        set({ active: panes.indexOf(view) });
        return;
      }
      const home: Section = section === 'lab' || section === 'files' ? 'computer' : section;
      const now = layouts[home];
      const last = now[now.length - 1];
      const next = now.includes(view) ? now : last === 'lessons' ? [...now, view].slice(-MAX_PANES) : [...now.slice(0, -1), view];
      arrange(home, next, next.indexOf(view));
    },
    showCircuit: (path, inside = false, net = null) => {
      get().show('explorer');
      set({ circuitPath: path, circuitInside: inside, circuitNet: net, circuitVisit: get().circuitVisit + 1, selection: net === null ? { kind: 'part', path } : { kind: 'net', path, net } });
    },
    showCode: (address, language) => {
      get().show('code');
      set({ codeAddress: address, codeLanguage: language ?? get().codeLanguage });
    },
    setPanes: (panes) => arrange(get().section, panes, Math.min(get().active, panes.length - 1)),
    setPane: (index, view) => {
      const { section, panes } = get();
      const other = panes.indexOf(view);
      const next = panes.map((old, i) => (i === index ? view : i === other ? panes[index] : old));
      arrange(section, next, index);
    },
    addPane: () => {
      const { section, panes } = get();
      const view = (['screen', 'explorer', 'code', 'machine'] as const).find((candidate) => !panes.includes(candidate));
      if (view && panes.length < MAX_PANES) {
        arrange(section, [...panes, view], panes.length);
      }
    },
    closePane: (index) => {
      const { section, panes, active } = get();
      if (panes.length > 1) {
        arrange(section, panes.filter((_, i) => i !== index), Math.max(0, active >= index ? active - 1 : active));
      }
    },
    setActive: (index) => set({ active: index }),
    setSection: (section, panes) => (panes ? arrange(section, panes, 0) : set({ section, panes: get().layouts[section], active: 0 })),
    setFollow: (follow) => set({ follow }),
    select: (selection) => set({ selection }),
  };
});

/** Keeps the address bar and the saved layout in step. Called once, by the app. */
export function rememberPlace(): () => void {
  let reading = false;
  const read = (): void => {
    const place = readHash(location.hash);
    // An address without a place is where a first visit starts.
    const section = place?.section ?? 'computer';
    const { layouts, setSection } = useNavigation.getState();
    reading = true;
    setSection(section, place?.panes ?? layouts[section]);
    reading = false;
  };
  const stop = useNavigation.subscribe((state, before) => {
    if (state.panes !== before.panes || state.section !== before.section) {
      const hash = writeHash(state.section, state.panes);
      if (location.hash !== hash && !reading) {
        history[state.section === before.section ? 'replaceState' : 'pushState'](null, '', hash);
      }
    }
    if (state.layouts !== before.layouts) {
      save('layout', state.layouts);
    }
  });
  addEventListener('popstate', read);
  return () => {
    stop();
    removeEventListener('popstate', read);
  };
}
