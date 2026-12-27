import { Component, createContext, Suspense, useContext, useState, useSyncExternalStore, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { ColumnsPlusRightIcon } from '@phosphor-icons/react/dist/csr/ColumnsPlusRight';
import { XIcon } from '@phosphor-icons/react/dist/csr/X';
import { Button, classes, Empty, IconButton, Menu, Split } from '../design';
import { MAX_PANES, useNavigation, type ViewId } from './navigation';
import { changeSettings, useSettings } from './settings';
import { useMachine } from '../net/stores';
import { views } from './views';

const PaneSlot = createContext<HTMLElement | null>(null);

/** Puts the main controls of a view into the header of its pane, beside the name of the view. */
export function PaneActions({ children }: { children: ReactNode }) {
  const slot = useContext(PaneSlot);
  return slot && createPortal(children, slot);
}

/** Three panes side by side need about 400 pixels each beside the rail; with less, the last two share a column. */
const NARROW = '(max-width: 899px)';
const MEDIUM = '(max-width: 1500px)';

function useMedia(query: string): boolean {
  const [list] = useState(() => matchMedia(query));
  return useSyncExternalStore(
    (changed) => {
      list.addEventListener('change', changed);
      return () => list.removeEventListener('change', changed);
    },
    () => list.matches,
  );
}

function useSizes(arrangement: string, start: number[]): [number[], (next: number[]) => void] {
  const sizes = useSettings((settings) => settings.paneSizes[arrangement]);
  return [sizes ?? start, (next) => changeSettings({ paneSizes: { ...useSettings.getState().paneSizes, [arrangement]: next } })];
}

export function Workspace() {
  const panes = useNavigation((state) => state.panes);
  const stacked = useMedia(NARROW);
  const medium = useMedia(MEDIUM);
  const all = panes.map((id, i) => <Pane key={id} id={id} index={i} count={panes.length} />);
  const [sizes, setSizes] = useSizes(`${stacked ? 'stacked:' : ''}${panes.join()}`, startSizes(panes));
  const [columns, setColumns] = useSizes(`columns:${panes.join()}`, [0.46, 0.54]);
  const [rows, setRows] = useSizes(`rows:${panes.join()}`, [0.53, 0.47]);
  if (medium && !stacked && panes.length === 3) {
    return (
      <Split direction="row" sizes={columns} onSizes={setColumns}>
        {all[0]}
        <Split direction="column" sizes={rows} onSizes={setRows}>
          {all[1]}
          {all[2]}
        </Split>
      </Split>
    );
  }
  return (
    <Split direction={stacked ? 'column' : 'row'} sizes={sizes} onSizes={setSizes}>
      {all}
    </Split>
  );
}

/** The screen and the lesson have a natural width; circuits and code take what is left. */
function startSizes(panes: readonly ViewId[]): number[] {
  const weight = (id: ViewId): number => (id === 'lessons' ? 0.75 : id === 'screen' ? 1.2 : 1);
  const all = panes.reduce((sum, id) => sum + weight(id), 0);
  return panes.map((id) => weight(id) / all);
}

/** Views that work by changing something, which another computer cannot do. */
const NEEDS_CONTROL: ReadonlySet<ViewId> = new Set<ViewId>(['lessons', 'lab', 'files', 'performance', 'scope']);

function Pane({ id, index, count }: { id: ViewId; index: number; count: number }) {
  const [slot, setSlot] = useState<HTMLElement | null>(null);
  const { setPane, addPane, closePane, setActive } = useNavigation.getState();
  const active = useNavigation((state) => state.active === index && state.panes.length > 1);
  const viewer = useMachine((state) => state.viewer);
  const view = views.find((candidate) => candidate.id === id) ?? views[0];
  return (
    <section
      className={classes('pane', active && 'pane-active')}
      data-view={id}
      aria-label={view.title}
      onFocus={() => setActive(index)}
      onPointerDown={() => setActive(index)}
    >
      <header className="pane-head on-film">
        <Menu
          variant="quiet"
          size="s"
          className="pane-title"
          trigger={view.title}
          tip="Show something else here"
          items={views.filter((other) => !viewer || !NEEDS_CONTROL.has(other.id)).map((other) => ({
            id: other.id,
            label: other.title,
            checked: other.id === id,
            onSelect: () => setPane(index, other.id),
          }))}
        />
        <div className="pane-actions" ref={setSlot} />
        {index === count - 1 && count < MAX_PANES && <IconButton size="s" label="Add a pane" icon={<ColumnsPlusRightIcon size={16} />} onClick={addPane} />}
        {count > 1 && <IconButton size="s" label={`Close ${view.title}`} icon={<XIcon size={14} />} onClick={() => closePane(index)} />}
      </header>
      <div className="pane-body">
        <PaneSlot value={slot}>
          <Guarded key={id} title={view.title}>
            <Suspense fallback={<p className="loading">Opening {view.title.toLowerCase()}</p>}>
              <view.component />
            </Suspense>
          </Guarded>
        </PaneSlot>
      </div>
    </section>
  );
}

/** One broken view must not take the others down. */
class Guarded extends Component<{ title: string; children: ReactNode }, { error: Error | null }> {
  override state: { error: Error | null } = { error: null };

  static getDerivedStateFromError(error: Error): { error: Error } {
    return { error };
  }

  override render(): ReactNode {
    const { error } = this.state;
    return error ? (
      <Empty title={`${this.props.title} stopped working`} action={<Button onClick={() => this.setState({ error: null })}>Open it again</Button>}>
        {error.message}
      </Empty>
    ) : (
      this.props.children
    );
  }
}
