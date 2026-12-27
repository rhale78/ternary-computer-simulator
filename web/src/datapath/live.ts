import { useEffect } from 'react';
import { create } from 'zustand';
import { step } from '../app/commands';
import { useSettings } from '../app/settings';
import { isFast } from '../debugger/calm';
import { cells } from '../net/api';
import { connection } from '../net/client';
import { asBytes, asJson } from '../net/frames';
import { BLOCK_PIPELINE, type PipelineBlock } from '../net/protocol';
import { useMachine } from '../net/stores';
import { beginTrack, comparedWith, continueTrack, isFresh, type Track } from './model/flow';
import { writer, type Moment, type Stage } from './model/moment';
import { sentence } from './model/sentences';
import { findPlaces, MODULES, readLevels, type Places } from './model/signals';

/** A drawing of the whole processor needs longer to be read than a line of text. */
const CALM = 700;

interface Live {
  /** Where each signal lies in the nets, and the path of the CPU; null until the design is known. */
  places: Places | null;
  cpu: string;
  problem: string | null;
  now: Moment | null;
  /** The moment before the latest step, to mark what changed. Null when there is nothing to compare with. */
  before: Moment | null;
  track: Track | null;
  /** Follow the instruction in Fetch as soon as it is alone in the pipeline. */
  waiting: boolean;
}

export const useDatapath = create<Live>(() => ({ places: null, cpu: '', problem: null, now: null, before: null, track: null, waiting: false }));

const say = (moment: Moment, stage: Stage): string => sentence(moment, stage, writer(useSettings.getState().numberFormat));

function take(now: Moment, fast: boolean): void {
  const { now: last, before, track, waiting } = useDatapath.getState();
  const begins = waiting && isFresh(now);
  useDatapath.setState({
    now,
    before: comparedWith(now, last, before, fast),
    track: begins ? beginTrack(now, say(now, 0)) : track && last && !fast ? continueTrack(track, last, now, say) : track,
    waiting: waiting && !begins,
  });
}

/** Frames leave out what has not changed, so a machine that is already there sends nothing. */
const ANSWER = 600;
/** After this long nothing will come any more, and a list must not begin by surprise. */
const PATIENCE = 8000;
let patience = 0;

/** Puts the present instruction at the start of its fetch, with nothing else in the pipeline, and follows it from there. */
export function followPresent(): void {
  useDatapath.setState({ track: null, waiting: true });
  step('fetch');
  window.setTimeout(() => {
    const { now, waiting } = useDatapath.getState();
    // On a busy computer the answer may still be on its way. Then the frame that brings it begins the list.
    if (now && waiting && isFresh(now)) {
      useDatapath.setState({ track: beginTrack(now, say(now, 0)), waiting: false });
    }
  }, ANSWER);
  window.clearTimeout(patience);
  patience = window.setTimeout(() => useDatapath.setState({ waiting: false }), PATIENCE);
}
export const stopFollowing = (): void => useDatapath.setState({ track: null, waiting: false });

/** Watches the nets of the processor while the view is open. */
export function useLiveDatapath(): void {
  const hash = useMachine((state) => state.status?.designHash ?? null);
  useEffect(() => {
    if (!hash) {
      return undefined;
    }
    let ended = false;
    const stops: (() => void)[] = [];
    let timer = 0;
    const start = async (): Promise<void> => {
      const design = await cells.design();
      const places = await findPlaces(design.top, design.cpu, (name) => cells.cell(name));
      if (ended) {
        return;
      }
      useDatapath.setState({ places, cpu: design.cpu, problem: null, before: null });
      const levels = new Map<string, Uint8Array>();
      let pipeline: PipelineBlock | null = null;
      let cycle = 0;
      let shown = 0;
      const show = (): void => {
        timer = 0;
        const read = readLevels(places, (module) => levels.get(module));
        if (!read || !pipeline?.live) {
          return;
        }
        shown = performance.now();
        const { stages, prediction, stall, forwards, history } = pipeline;
        take({ cycle, levels: read, pipeline: { stages, prediction, stall, forwards, history } }, isFast(useMachine.getState().status));
      };
      const changed = (at: number): void => {
        cycle = at;
        // One frame brings all modules one after the other. They are taken together when it is over.
        if (timer === 0) {
          timer = window.setTimeout(show, isFast(useMachine.getState().status) ? Math.max(0, shown + CALM - performance.now()) : 0);
        }
      };
      for (const module of MODULES) {
        const path = module === '' ? design.cpu : `${design.cpu}/${module}`;
        stops.push(
          connection.watch(path, 'nets', (block, at) => {
            levels.set(module, asBytes(block));
            changed(at);
          }),
        );
      }
      stops.push(
        connection.onBlock(BLOCK_PIPELINE, (block, at) => {
          pipeline = asJson<PipelineBlock>(block);
          changed(at);
        }),
        connection.subscribe(['status', 'pipeline'], 15),
      );
    };
    start().catch((error: unknown) => {
      if (!ended) {
        useDatapath.setState({ problem: error instanceof Error ? error.message : String(error) });
      }
    });
    return () => {
      ended = true;
      clearTimeout(timer);
      stops.forEach((stop) => stop());
    };
  }, [hash]);
}
