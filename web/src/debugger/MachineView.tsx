import { useEffect } from 'react';
import { useNavigation } from '../app/navigation';
import { Tabs } from '../design';
import { useBlocks, useMachine } from '../net/stores';
import { changeSettings } from '../app/settings';
import { isText, packingOf, type EntryType } from './map/model';
import { MapView } from './map/MapView';
import { useMap, type MachineTab } from './map/store';
import { StringsView } from './map/StringsView';
import { BreakpointList } from './parts/BreakpointList';
import { MemoryGrid, useNotation } from './parts/MemoryGrid';
import { Registers } from './parts/Registers';
import { StackFrames } from './parts/StackFrames';
import { Watches } from './parts/Watches';
import './debugger.css';

/** What the processor holds, and what stands in memory. */
export default function MachineView() {
  useBlocks(['status', 'cpu'], 20);
  const tab = useMap((state) => state.tab);
  const setTab = (next: MachineTab): void => useMap.setState({ tab: next });
  const stops = useMachine((state) => state.breakpoints.length);
  const selection = useNavigation((state) => state.selection);
  const showMemory = (address: number): void => {
    setTab('memory');
    useNavigation.getState().select({ kind: 'address', address });
  };
  /** Shows a text as the text it is. */
  const showPlace = (address: number, type: EntryType | 'declared'): void => {
    if (type !== 'declared' && isText(type)) {
      changeSettings({ memoryPacking: packingOf(type) });
      useNotation.setState({ notation: 'text' });
    } else {
      useNotation.setState({ notation: 'types' });
    }
    showMemory(address);
  };
  useEffect(() => {
    if (selection?.kind === 'address') {
      setTab('memory');
    }
  }, [selection]);
  return (
    <div className="machine-view on-film">
      <div className="machine-inner">
        <Registers />
        <Tabs
          label="Memory and debugging"
          className="machine-tabs"
          value={tab}
          onChange={setTab}
          tabs={[
            { id: 'memory', label: 'Memory', content: <MemoryGrid /> },
            { id: 'strings', label: 'Strings', content: <StringsView onMemory={showPlace} /> },
            { id: 'map', label: 'Map', content: <MapView onMemory={showPlace} /> },
            { id: 'stack', label: 'Calls', content: <StackFrames onMemory={showMemory} /> },
            { id: 'watch', label: 'Watches', content: <Watches /> },
            { id: 'stops', label: stops > 0 ? `Breakpoints (${stops})` : 'Breakpoints', content: <BreakpointList onMemory={showMemory} /> },
          ]}
        />
      </div>
    </div>
  );
}
