import { GearSixIcon } from '@phosphor-icons/react/dist/csr/GearSix';
import { QuestionIcon } from '@phosphor-icons/react/dist/csr/Question';
import { Choice, IconButton, Menu } from '../design';
import { useMachine } from '../net/stores';
import { Hardware } from './Hardware';
import { PRESETS, SECTIONS, useNavigation, type Section } from './navigation';
import { Clock, RunControls } from './RunControls';

const NAMES: Record<Section, string> = { computer: 'Computer', lessons: 'Lessons', lab: 'Lab', files: 'Files' };

export function TopBar({ onSettings, onHelp }: { onSettings: () => void; onHelp: () => void }) {
  const section = useNavigation((state) => state.section);
  const setSection = useNavigation((state) => state.setSection);
  const viewer = useMachine((state) => state.viewer);
  return (
    <header className="top on-board">
      <h1 className="brand">TERN-1</h1>
      <nav className="sections" aria-label="Sections">
        {/* Lessons, lab and files work by changing something, which another computer cannot do. */}
        {SECTIONS.filter((id) => !viewer || id === 'computer').map((id) => (
          <button key={id} type="button" aria-current={id === section ? 'page' : undefined} onClick={() => setSection(id)}>
            {NAMES[id]}
          </button>
        ))}
        {/* The readable book (tools/book). The server says how to build it when it is not there. */}
        <a href={`${import.meta.env.BASE_URL}book/`} target="_blank" rel="noopener" data-tip="The book about this machine, in a new tab">
          Book
        </a>
      </nav>
      <Presets />
      {viewer ? (
        <p className="watching" data-tip="This computer is controlled on the computer it runs on. Here you can look at everything it does.">
          Watching only
        </p>
      ) : (
        <RunControls />
      )}
      <Clock />
      <div className="top-end">
        {!viewer && <Hardware />}
        <IconButton label="Settings" icon={<GearSixIcon size={18} />} onClick={onSettings} />
        <IconButton label="Help and shortcuts" icon={<QuestionIcon size={18} />} onClick={onHelp} />
      </div>
    </header>
  );
}

function Presets() {
  const section = useNavigation((state) => state.section);
  const panes = useNavigation((state) => state.panes);
  const current = section === 'computer' ? PRESETS.find((preset) => preset.panes.join() === panes.join()) : undefined;
  const open = (id: string): void => {
    const preset = PRESETS.find((candidate) => candidate.id === id);
    if (preset) {
      useNavigation.getState().setSection('computer');
      useNavigation.getState().setPanes(preset.panes);
    }
  };
  return (
    <>
      <Choice
        className="presets-wide"
        label="Layout"
        value={current?.id ?? ''}
        onChange={open}
        options={PRESETS.map((preset) => ({ value: preset.id, label: preset.label, tip: preset.help }))}
      />
      <Menu
        className="presets-narrow"
        trigger={current ? `Layout: ${current.label}` : 'Layout'}
        items={PRESETS.map((preset) => ({
          id: preset.id,
          label: preset.label,
          help: preset.help,
          checked: preset === current,
          onSelect: () => open(preset.id),
        }))}
      />
    </>
  );
}
