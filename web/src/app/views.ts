import { lazy, type ComponentType, type LazyExoticComponent } from 'react';
import type { ViewId } from './navigation';

export interface View {
  id: ViewId;
  title: string;
  component: LazyExoticComponent<ComponentType>;
}

const view = (id: ViewId, title: string, load: () => Promise<{ default: ComponentType }>): View => ({ id, title, component: lazy(load) });

/** Every view that can fill a pane. Each folder owns its components. */
export const views: View[] = [
  view('screen', 'Screen', () => import('../screen/ScreenView')),
  view('explorer', 'Circuits', () => import('../explorer/ExplorerView')),
  view('datapath', 'Processor', () => import('../datapath/DatapathView')),
  view('code', 'Code', () => import('../debugger/CodeView')),
  view('machine', 'Registers and memory', () => import('../debugger/MachineView')),
  view('pipeline', 'Pipeline', () => import('../debugger/PipelineView')),
  view('caches', 'Caches', () => import('../debugger/CachesView')),
  view('system', 'Operating system', () => import('../debugger/SystemView')),
  view('performance', 'Performance', () => import('../performance/PerformanceView')),
  view('scope', 'Logic analyser', () => import('../scope/ScopeView')),
  view('signals', 'Video signals', () => import('../signals/SignalsView')),
  view('pins', 'Pins', () => import('../pins/PinsView')),
  view('lessons', 'Lessons', () => import('../lessons/LessonsView')),
  view('lab', 'Circuit lab', () => import('../lab/LabView')),
  view('files', 'Files', () => import('../files/FilesView')),
];
