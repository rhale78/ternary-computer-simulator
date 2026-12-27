import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { ArrowLeftIcon } from '@phosphor-icons/react/dist/csr/ArrowLeft';
import { ArrowRightIcon } from '@phosphor-icons/react/dist/csr/ArrowRight';
import { CrosshairIcon } from '@phosphor-icons/react/dist/csr/Crosshair';
import { useSettings } from '../app/settings';
import { useNavigation } from '../app/navigation';
import { PaneActions } from '../app/Workspace';
import { Button, classes, Empty, IconButton, ScrollBars, toast, ZoomKeys } from '../design';
import { cells } from '../net/api';
import type { DesignDto } from '../net/protocol';
import { useBlocks, useMachine } from '../net/stores';
import { control } from './scene/control';
import { DEFAULT_FILTERS, type Filters } from './scene/filters';
import { Stage } from './scene/stage';
import { Inspector, show } from './ui/Inspector';
import { Legend } from './ui/Legend';
import { placeLink, readPlace } from './ui/link';
import { paceOf } from './ui/pace';
import { PathBar } from './ui/PathBar';
import { PointerCard } from './ui/PointerCard';
import { openSearch, Search, typeEarly } from './ui/Search';
import { Show } from './ui/Show';
import { SlowestPath } from './ui/SlowestPath';
import { usePlace } from './ui/usePlace';
import './explorer.css';

/** Up to this rate the camera can follow the instructions without making anybody dizzy. */
const FOLLOW_HZ = 3;

/** What survives when the pane is closed and opened again. */
const kept: { filters: Filters; place: { path: string; inside: boolean } | null; visit: number; sheet: boolean } = {
  sheet: false,
  filters: DEFAULT_FILTERS,
  place: typeof location === 'undefined' ? null : readPlace(location.search),
  visit: 0,
};

export default function ExplorerView() {
  const hash = useMachine((state) => state.status?.designHash);
  const [design, setDesign] = useState<DesignDto | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);
  const [stage, setStage] = useState<Stage | null>(null);
  const [filters, setFilters] = useState(kept.filters);
  const canvas = useRef<HTMLCanvasElement>(null);
  const frame = useRef<HTMLDivElement>(null);
  const place = usePlace(stage);
  useBlocks(['status'], 10);

  useEffect(() => {
    let gone = false;
    setProblem(null);
    cells.design().then(
      (found) => {
        if (!gone) {
          setDesign((old) => (old?.hash === found.hash ? old : found));
        }
      },
      (error: Error) => {
        if (!gone) {
          setProblem(error.message);
        }
      },
    );
    return () => {
      gone = true;
    };
  }, [hash, attempt]);

  useEffect(() => {
    if (!design || !canvas.current) {
      return undefined;
    }
    const element = canvas.current;
    const made = new Stage(element, design);
    made.filters = kept.filters;
    const observer = new ResizeObserver(() => made.resize(element.clientWidth, element.clientHeight));
    observer.observe(element);
    const release = control(made, element, {
      search: () => openSearch(frame.current?.closest('.pane')?.querySelector<HTMLElement>('.explorer-search')),
      type: typeEarly,
    });
    if (import.meta.env.DEV) {
      (window as unknown as { explorer?: Stage }).explorer = made;
    }
    if (kept.sheet) {
      void made.showSheet(true);
    }
    setStage(made);
    return () => {
      release();
      observer.disconnect();
      kept.place = made.destination ?? kept.place;
      made.close();
      setStage(null);
    };
  }, [design, attempt]);

  useRequests(stage);
  useSelection(stage);
  usePace(stage);
  useNumbers(stage);
  useWheel(stage);
  useFollow(stage);

  const at = place?.at ?? null;
  useEffect(() => {
    useNavigation.setState({ circuitAt: at?.path ?? null });
    if (at) {
      const inside = at.kit.schematic !== null;
      // Other views show which level is open. This does not count as a request, so the camera stays.
      useNavigation.setState({ circuitPath: at.path, circuitInside: inside });
    }
  }, [at]);

  const change = useCallback(
    (next: Filters) => {
      kept.filters = next;
      setFilters(next);
      if (stage) {
        stage.filters = next;
        stage.redraw();
      }
    },
    [stage],
  );

  const sheet = useCallback(
    (on: boolean) => {
      kept.sheet = on;
      void stage?.showSheet(on);
    },
    [stage],
  );

  const selection = place?.selection ?? null;
  const copyLink = useCallback(async () => {
    const chosen = stage?.place.selection;
    const path = chosen?.kind === 'part' ? chosen.part.path : (stage?.place.at?.path ?? '');
    const link = placeLink(location.href, path, chosen?.kind !== 'part');
    try {
      await navigator.clipboard.writeText(link);
      toast('Link copied. It opens the circuit at this place.');
    } catch {
      toast({ text: `The browser does not allow copying. The link is ${link}`, level: 'warning' });
    }
  }, [stage]);

  const follow = useNavigation((state) => state.follow);
  const trouble = problem ?? place?.problem ?? null;
  return (
    <div className={classes('explorer', 'on-board', selection && 'explorer-asked')} ref={frame}>
      <PaneActions>
        <div className="explorer-tools">
          <IconButton size="s" variant="quiet" label="Back to the place before" icon={<ArrowLeftIcon size={16} />} disabled={!place?.canBack} onClick={() => stage?.goBack()} />
          <IconButton size="s" variant="quiet" label="Forward again" icon={<ArrowRightIcon size={16} />} disabled={!place?.canForward} onClick={() => stage?.goForward()} />
          <Search onChoose={(path) => stage && void show(stage, path).then(() => canvas.current?.focus())} />
          <Button
            size="s"
            variant="quiet"
            icon={<CrosshairIcon size={16} />}
            pressed={follow}
            aria-label="Follow"
            tip="While you step, go to the part that does the work of the current instruction"
            onClick={() => useNavigation.getState().setFollow(!follow)}
          >
            <span className="wide-only">Follow</span>
          </Button>
          <Show filters={filters} onChange={change} />
          <Legend />
        </div>
      </PaneActions>

      <canvas ref={canvas} tabIndex={0} role="application" aria-label="Circuit. Arrow keys go from part to part, Enter goes inside, Escape goes back up, W goes from wire to wire and tells what it carries." />
      {stage && place?.ready && (
        <div className="explorer-bars">
          <ScrollBars pane={stage.pane} label="Circuit" />
          <ZoomKeys onZoom={(factor) => stage.zoomMiddle(factor)} onWhole={() => stage.whole()} whole={at?.parent ? 'The whole part' : 'Everything'} wholeTip={at?.parent ? `All of ${at.label}` : undefined} />
        </div>
      )}
      {stage && place?.ready && <PathBar stage={stage} at={at} sheet={place.sheet} onSheet={sheet} />}
      {!trouble && !place?.ready && <p className="explorer-wait">Drawing the board</p>}
      {trouble && (
        <div className="explorer-trouble">
          <Empty title="The circuit cannot be shown" action={<Button onClick={() => setAttempt(attempt + 1)}>Try again</Button>}>
            {trouble}
          </Empty>
        </div>
      )}
      {stage && design && selection && <Inspector stage={stage} design={design} spot={selection} onClose={() => stage.select(null)} onLink={() => void copyLink()} />}
      <div className="circuit-strip">
        {follow && <NowLine />}
        {stage && design && filters.critical && <SlowestPath design={design} stage={stage} />}
      </div>
      {stage && place?.hover && <PointerCard stage={stage} spot={place.hover} />}
    </div>
  );
}

/** The instruction whose work is on show. */
function NowLine() {
  const where = useMachine((state) => state.status?.where);
  return (
    where && (
      <p className="circuit-line">
        <code>{where.text}</code> <span className="dim">{where.unitText || where.busText}</span>
      </p>
    )
  );
}

/** Other views and links ask for a place. */
function useRequests(stage: Stage | null): void {
  const visit = useNavigation((state) => state.circuitVisit);
  useEffect(() => {
    if (!stage) {
      return;
    }
    const { circuitPath, circuitInside, circuitNet } = useNavigation.getState();
    if (visit !== kept.visit) {
      kept.visit = visit;
      void stage.visit(circuitPath, circuitInside).then((part) => {
        if (circuitNet !== null) {
          void stage.showNet(circuitPath, circuitNet);
        } else if (part?.parent) {
          stage.select({ kind: 'part', part });
        }
      });
    } else if (kept.place) {
      const { path, inside } = kept.place;
      void stage.visit(path, inside, false).then((part) => {
        if (part?.parent && !inside) {
          stage.select({ kind: 'part', part });
        }
      });
      if (readPlace(location.search)) {
        // The address has done its work; leaving it there would bring everybody back here with each reload.
        const url = new URL(location.href);
        url.searchParams.delete('part');
        url.searchParams.delete('inside');
        history.replaceState(history.state, '', url);
      }
    }
  }, [stage, visit]);
}

/** Keeps the selection of the whole app and the one on the canvas the same. */
function useSelection(stage: Stage | null): void {
  const spot = usePlace(stage)?.selection ?? null;
  const chosen = useNavigation((state) => state.selection);
  const told = useMemo(
    () => (spot === null ? null : spot.kind === 'part' ? ({ kind: 'part', path: spot.part.path } as const) : ({ kind: 'net', path: spot.trace.owner.path, net: spot.trace.net } as const)),
    [spot],
  );
  useEffect(() => {
    const { selection, select } = useNavigation.getState();
    if (told) {
      select(told);
    } else if (selection?.kind === 'part' || selection?.kind === 'net') {
      select(null);
    }
  }, [told]);
  useEffect(() => {
    const now = stage?.place.selection;
    if (stage && chosen?.kind === 'part' && !(now?.kind === 'part' && now.part.path === chosen.path)) {
      void stage.find(chosen.path).then((part) => {
        if (part?.parent && part.path === chosen.path && useNavigation.getState().selection === chosen) {
          stage.select({ kind: 'part', part });
        }
      });
    }
  }, [stage, chosen]);
}

function usePace(stage: Stage | null): void {
  const pace = useMachine(({ status }) => (status ? Math.round(paceOf(status.running, status.clockHz, status.actualHz) * 20) / 20 : 1));
  useEffect(() => {
    if (stage) {
      stage.pace = pace;
      stage.redraw();
    }
  }, [stage, pace]);
}

/** Notation of the numbers, and when the machine made its last step. */
function useNumbers(stage: Stage | null): void {
  const format = useSettings((settings) => settings.numberFormat);
  const step = useMachine(({ status }) => (status === null || status.running ? null : `${status.cycles} ${status.phase}`));
  useEffect(() => {
    if (stage) {
      stage.format = format;
      stage.redraw();
    }
  }, [stage, format]);
  useEffect(() => {
    if (stage) {
      stage.stoodAt = step === null ? null : performance.now();
      stage.redraw();
    }
  }, [stage, step]);
}

function useWheel(stage: Stage | null): void {
  const wheel = useSettings((settings) => settings.wheel);
  useEffect(() => {
    if (stage) {
      stage.wheel = wheel;
    }
  }, [stage, wheel]);
}

function useFollow(stage: Stage | null): void {
  const follow = useNavigation((state) => state.follow);
  const unit = useMachine(({ status }) => status?.where.unit ?? '');
  const slow = useMachine(({ status }) => status !== null && (!status.running || (status.clockHz > 0 && status.clockHz <= FOLLOW_HZ)));
  useEffect(() => {
    if (stage && follow && slow && unit !== '') {
      void stage.visit(unit, true).then((part) => {
        // An open inspector goes along; a closed one stays closed.
        if (part?.parent && stage.place.selection) {
          stage.select({ kind: 'part', part });
        }
      });
    }
  }, [stage, follow, slow, unit]);
}
