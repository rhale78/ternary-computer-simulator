import { useEffect, useState } from 'react';
import { ToastLayer, TooltipLayer, toast } from '../design';
import { BareBar, BareMachine } from '../debugger/bare/BareBar';
import { connection } from '../net/client';
import { cells } from '../net/api';
import { ArrivalBand } from '../local/ArrivalBand';
import { IN_PAGE } from '../local/mode';
import { useMachine } from '../net/stores';
import { useGamepad } from '../pins/gamepad';
import { SavedMoments } from '../snapshots/SavedMoments';
import { ConsentBar, Footer } from './Footer';
import { HelpDialog } from './HelpDialog';
import { enterView } from './enter';
import { rememberPlace, useNavigation } from './navigation';
import { DepthRail } from './rail/DepthRail';
import { SettingsDialog } from './SettingsDialog';
import { TopBar } from './TopBar';
import { Welcome } from './Welcome';
import { Workspace } from './Workspace';
import './app.css';

export function App() {
  const [dialog, setDialog] = useState<'settings' | 'help' | null>(null);
  const design = useMachine((state) => state.status?.designHash);
  const bare = useMachine((state) => Boolean(state.status?.bare));

  useEffect(rememberPlace, []);
  useGamepad();
  useEffect(() => connection.onEvent((event) => (event.t === 'notice' ? toast({ text: event.text, level: event.level }) : undefined)), []);
  // Definitions of circuits are valid for one design only.
  useEffect(() => () => cells.clear(), [design]);
  useEffect(() => {
    const press = (event: KeyboardEvent): void => {
      if (event.key === 'F1' && !event.defaultPrevented) {
        event.preventDefault();
        setDialog('help');
      }
    };
    addEventListener('keydown', press);
    return () => removeEventListener('keydown', press);
  }, []);

  return (
    <div className="app">
      {/* First, so that the Tab key comes to it at once: from the screen of TernDOS it does not go on. The grid shows it at the bottom. */}
      <ConsentBar />
      <button
        type="button"
        className="skip"
        onClick={() => {
          useNavigation.getState().show('screen');
          enterView('screen');
        }}
      >
        Go to the TernDOS screen
      </button>
      <TopBar onSettings={() => setDialog('settings')} onHelp={() => setDialog('help')} />
      <DepthRail />
      <main className="work">
        {IN_PAGE ? <ArrivalBand /> : <LostConnection />}
        <BareBar />
        {!bare && <Welcome />}
        <div className="work-panes">
          <Workspace />
        </div>
      </main>
      <Footer onHelp={() => setDialog('help')} />
      <SettingsDialog open={dialog === 'settings'} onClose={() => setDialog(null)} />
      <HelpDialog open={dialog === 'help'} onClose={() => setDialog(null)} />
      <SavedMoments />
      <BareMachine />
      <ToastLayer />
      <TooltipLayer />
    </div>
  );
}

function LostConnection() {
  const connected = useMachine((state) => state.connected);
  const [late, setLate] = useState(false);
  // A page that is just loading is not a lost connection.
  useEffect(() => {
    if (connected) {
      setLate(false);
      return undefined;
    }
    const timer = setTimeout(() => setLate(true), 1200);
    return () => clearTimeout(timer);
  }, [connected]);
  return late ? (
    <div className="lost on-film" role="alert">
      <strong>The simulator does not answer.</strong>
      <span>
        Start it with <code>.\start.cmd</code> on Windows or <code>./start.sh</code> on Linux and macOS. This page connects again by itself.
      </span>
    </div>
  ) : null;
}
