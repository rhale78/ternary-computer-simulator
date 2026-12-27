import { useEffect } from 'react';
import { create } from 'zustand';
import { connection } from './client';
import { asJson } from './frames';
import {
  BLOCK_CPU,
  BLOCK_DEVICES,
  BLOCK_OS,
  BLOCK_PIPELINE,
  BLOCK_STATS,
  BLOCK_STATUS,
  BLOCK_TRACE,
  type BlockName,
  type Breakpoint,
  type CpuBlock,
  type DevicesBlock,
  type OsBlock,
  type PipelineBlock,
  type StatsBlock,
  type Status,
  type TraceBlock,
} from './protocol';

/** The latest JSON blocks, for ordinary React components. Fast data (screen, levels, memory) goes past React. */
export interface MachineState {
  connected: boolean;
  /** This browser is on another computer: it shows the machine and cannot change it. */
  viewer: boolean;
  status: Status | null;
  cpu: CpuBlock | null;
  /** The register values before the latest change, to mark what changed. */
  previousCpu: CpuBlock | null;
  pipeline: PipelineBlock | null;
  stats: StatsBlock | null;
  os: OsBlock | null;
  devices: DevicesBlock | null;
  trace: TraceBlock | null;
  breakpoints: Breakpoint[];
}

export const useMachine = create<MachineState>(() => ({
  connected: false,
  viewer: false,
  status: null,
  cpu: null,
  previousCpu: null,
  pipeline: null,
  stats: null,
  os: null,
  devices: null,
  trace: null,
  breakpoints: [],
}));

connection.onState((connected) => useMachine.setState({ connected }));
connection.onBlock(BLOCK_STATUS, (block) => useMachine.setState({ status: asJson<Status>(block) }));
connection.onBlock(BLOCK_CPU, (block) => useMachine.setState((state) => ({ previousCpu: state.cpu, cpu: asJson<CpuBlock>(block) })));
connection.onBlock(BLOCK_PIPELINE, (block) => useMachine.setState({ pipeline: asJson<PipelineBlock>(block) }));
connection.onBlock(BLOCK_STATS, (block) => useMachine.setState({ stats: asJson<StatsBlock>(block) }));
connection.onBlock(BLOCK_OS, (block) => useMachine.setState({ os: asJson<OsBlock>(block) }));
connection.onBlock(BLOCK_DEVICES, (block) => useMachine.setState({ devices: asJson<DevicesBlock>(block) }));
connection.onBlock(BLOCK_TRACE, (block) => useMachine.setState({ trace: asJson<TraceBlock>(block) }));
connection.onEvent((event) => {
  if (event.t === 'hello') {
    useMachine.setState({ viewer: event.viewer });
  } else if (event.t === 'breakpoints') {
    useMachine.setState({ breakpoints: event.items });
  }
});

/** Receives these blocks while the component is mounted and enabled. */
export function useBlocks(blocks: BlockName[], fps = 30, enabled = true): void {
  const key = blocks.join(',');
  useEffect(() => {
    return enabled ? connection.subscribe(key.split(',') as BlockName[], fps) : undefined;
  }, [key, fps, enabled]);
}
