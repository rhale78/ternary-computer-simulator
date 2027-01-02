import { useCallback, useEffect, useId, useMemo, useRef, useState, type KeyboardEvent } from 'react';
import { ArrowBendDownRightIcon } from '@phosphor-icons/react/dist/csr/ArrowBendDownRight';
import { ArrowBendUpLeftIcon } from '@phosphor-icons/react/dist/csr/ArrowBendUpLeft';
import { ArrowLineDownIcon } from '@phosphor-icons/react/dist/csr/ArrowLineDown';
import { ArrowUDownRightIcon } from '@phosphor-icons/react/dist/csr/ArrowUDownRight';
import { CrosshairSimpleIcon } from '@phosphor-icons/react/dist/csr/CrosshairSimple';
import { step } from '../app/commands';
import { useNavigation } from '../app/navigation';
import { changeSettings } from '../app/settings';
import { PaneActions } from '../app/Workspace';
import { Button, Choice, Empty, IconButton, Select, toast } from '../design';
import { connection } from '../net/client';
import { api } from '../net/api';
import type { CpuBlock, EvaluateResult, Status } from '../net/protocol';
import { useBlocks, useMachine } from '../net/stores';
import { removeBreakpoint, toggleCodeBreakpoint } from './breakpoints';
import { openBare } from './bare/bare';
import { isFast, useCalm, useStops } from './calm';
import { trailOf } from './model/changes';
import { rowAt, stopsOf, type Row } from './model/listing';
import { tipOf } from './model/variables';
import { entryOf, imageAt, nearestSymbol, symbolText } from './model/regions';
import { BreakpointDialog } from './parts/BreakpointDialog';
import { GoTo } from './parts/GoTo';
import { InstructionCard } from './parts/InstructionCard';
import { addressOf, ListingPaper } from './parts/ListingPaper';
import { useHeat } from './parts/useHeat';
import { Variables } from './parts/Variables';
import { isBest, openPaper, paperFor, useImages, usePrograms, type Paper } from './programs';
import './debugger.css';

const FOLLOW = 'follow';
const BARE = 'bare machine';
/** While the machine runs fast the paper is changed no more often than this. */
const CALM_PAPER_MS = 1600;

/** The program on listing paper: C, assembly, or both, wherever the machine is right now or where the user looks. */
/** While circuits run, the instruction that the depth rail and the pipeline speak of. The registers may still wait for an older one. */
const presentAddress = (state: { status: Status | null; cpu: CpuBlock | null }): number | null =>
  state.status?.where.stage ? state.status.where.address : (state.cpu?.pc ?? null);

export default function CodeView() {
  useBlocks(['status', 'cpu', 'trace'], 20);
  const id = useId();
  const images = useImages();
  const edition = usePrograms((state) => state.edition);
  const language = useNavigation((state) => state.codeLanguage);
  const wanted = useNavigation((state) => state.codeAddress);
  const pc = useCalm(presentAddress, 3);
  const fast = useCalm((state) => isFast(state.status));
  const halted = useCalm((state) => state.status?.halted ?? false, 2);
  const breakpoints = useMachine((state) => state.breakpoints);
  const barePath = useMachine((state) => state.status?.bare?.path);
  const heat = useHeat();
  const [trytes, setTrytes] = useState(false);
  const [paper, setPaper] = useState<Paper | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [cursor, setCursor] = useState(0);
  const [reveal, setReveal] = useState<{ address: number; visit: number; always: boolean } | null>(null);
  const [away, setAway] = useState(false);
  const [editing, setEditing] = useState<{ address: number; file: string | null; line: number | null; name: string } | null>(null);
  const [execution, setExecution] = useState<number | null>(null);
  const changedAt = useRef(0);
  const latest = useRef(0);
  const loading = useRef(false);

  const following = wanted === null;
  const address = following ? pc : wanted;

  const show = useCallback((next: Paper, at: number, always: boolean) => {
    setProblem(null);
    setPaper((old) => {
      if (old?.key !== next.key) {
        changedAt.current = performance.now();
      }
      return next;
    });
    setReveal((old) => ({ address: at, visit: (old?.visit ?? 0) + 1, always }));
    setCursor(Math.max(0, rowAt(next.listing, at)));
  }, []);

  // Someone looks at a place, or the machine has moved on.
  useEffect(() => {
    if (address === null || images.length === 0 || (following && fast && away)) {
      return;
    }
    const inside =
      paper !== null &&
      rowAt(paper.listing, address) >= 0 &&
      isBest(paper, language, address) &&
      (paper.image ? images.some((image) => image.id === paper.image?.id) : imageAt(images, address) === null);
    if (inside && paper.edition === edition) {
      setReveal((old) => ({ address, visit: (old?.visit ?? 0) + 1, always: !following }));
      if (!fast) {
        setCursor(rowAt(paper.listing, address));
      }
      return;
    }
    if (following && fast && paper !== null && paper.edition === edition && performance.now() - changedAt.current < CALM_PAPER_MS) {
      return;
    }
    if (following && fast && loading.current) {
      // The next sample must not throw away what is on its way.
      return;
    }
    const request = ++latest.current;
    loading.current = true;
    paperFor(address, language)
      .then(
        (next) => request === latest.current && show(next, address, !inside),
        (error: unknown) => request === latest.current && setProblem(error instanceof Error ? error.message : 'The code could not be read.'),
      )
      .finally(() => {
        loading.current &&= request !== latest.current;
      });
    // The paper itself must not start this again.
  }, [address, images, language, following, fast, edition]);

  // Every stop brings the reader back to the place where the machine stands, wherever they were looking.
  const stops = useStops((state) => state.count);
  const seenStops = useRef(stops);
  useEffect(() => {
    if (seenStops.current === stops) {
      return;
    }
    seenStops.current = stops;
    setExecution(null);
    const { now, before } = useStops.getState();
    const moved = now?.instructions !== before?.instructions || now?.cpu.pc !== before?.cpu.pc;
    if (moved && !useMachine.getState().status?.running) {
      follow();
    } else {
      setAway(false);
    }
  }, [stops]);

  const trace = useCalm((state) => state.trace, 3);
  const trail = useMemo(() => trailOf(fast || !trace ? [] : trace.entries), [trace, fast]);

  const goTo = useCallback((to: number) => useNavigation.setState({ codeAddress: to }), []);
  const follow = (always = false): void => {
    setAway(false);
    useNavigation.setState({ codeAddress: null });
    const at = presentAddress(useMachine.getState()) ?? pc;
    if (at !== null) {
      setReveal((old) => ({ address: at, visit: (old?.visit ?? 0) + 1, always }));
    }
  };

  const nameOf = (row: Row): string => {
    const at = addressOf(row) ?? 0;
    const symbol = nearestSymbol(images, at);
    return row.kind === 'source' ? `${paper?.file} line ${row.line}` : symbol ? symbolText(symbol.name, symbol.offset) : String(at);
  };
  const toggle = (row: Row | undefined): void => {
    const at = addressOf(row);
    if (row === undefined || at === null || row.kind === 'empty') {
      toast('There is no code on this line, so the machine can never stop here.');
      return;
    }
    // In C alone, a breakpoint can stand in the middle of the line.
    const there = paper && stopsOf(paper.listing, breakpoints).get(paper.listing.rows.indexOf(row));
    if (there && there.address !== at) {
      void removeBreakpoint(there.id);
      return;
    }
    void toggleCodeBreakpoint(at, row.kind === 'source' ? paper?.file : null, row.kind === 'source' ? row.line : null);
  };
  const runTo = (row: Row | undefined): void => {
    const at = addressOf(row);
    if (at === null) {
      toast('There is no code on this line.');
    } else {
      connection.send({ t: 'runTo', address: at });
    }
  };
  const lines = language === 'c';
  const into = (): void => step(lines ? 'into' : 'instruction');
  const over = (): void => step(lines ? 'line' : 'over');
  const row = paper?.listing.rows[cursor];

  // The step keys work wherever the focus is, except on the TernDOS screen, which keeps its keys to itself.
  const keys = useRef({ into, over });
  keys.current = { into, over };
  useEffect(() => {
    const press = (event: globalThis.KeyboardEvent): void => {
      if (event.defaultPrevented || event.ctrlKey || event.altKey || event.metaKey || (event.key !== 'F10' && event.key !== 'F11')) {
        return;
      }
      event.preventDefault();
      if (event.key === 'F10') {
        keys.current.over();
      } else if (event.shiftKey) {
        step('out');
      } else {
        keys.current.into();
      }
    };
    addEventListener('keydown', press);
    return () => removeEventListener('keydown', press);
  }, []);
  const onKey = (event: KeyboardEvent, at: Row | undefined): void => {
    if (event.key === 'F9' && !event.shiftKey) {
      event.preventDefault();
      if (event.ctrlKey && at && addressOf(at) !== null) {
        edit(at);
      } else {
        toggle(at);
      }
    } else if (event.key === 'F10' && event.ctrlKey) {
      event.preventDefault();
      runTo(at);
    } else if (event.key === 'Enter' && at?.kind === 'code' && at.code.target !== null) {
      goTo(at.code.target);
    }
  };
  const edit = (at: Row): void => {
    const where = addressOf(at);
    if (where !== null) {
      setEditing({ address: where, file: at.kind === 'source' ? (paper?.file ?? null) : null, line: at.kind === 'source' ? at.line : null, name: nameOf(at) });
    }
  };

  const onName = async (expression: string, line: number): Promise<string> => {
    if (!paper?.image || !paper.file) {
      return '';
    }
    const query = new URLSearchParams({ watch: 'true', expression, image: paper.image.id, file: paper.file, line: String(line) });
    const { variable } = await api.get<EvaluateResult>(`/evaluate?${query.toString()}`);
    return variable ? tipOf(expression, variable) : '';
  };

  const chosen = following ? FOLLOW : (imageAt(images, wanted)?.id ?? 'loose');
  const file = paper?.file ?? '';
  return (
    <div className="code-view on-film">
      <PaneActions>
        <Choice
          size="s"
          label="Language"
          value={language}
          onChange={(codeLanguage) => useNavigation.setState({ codeLanguage })}
          options={[
            { value: 'both', label: 'Both', tip: 'C with the assembly it became' },
            { value: 'c', label: 'C', tip: 'The source as it was written' },
            { value: 'asm', label: 'Assembly', tip: 'One line per instruction' },
          ]}
        />
      </PaneActions>
      <div className="view-tools">
        <Select
          size="s"
          label="Program"
          value={chosen}
          onChange={(choice) => {
            const image = images.find((candidate) => candidate.id === choice);
            if (choice === BARE) {
              openBare();
            } else if (image) {
              goTo(entryOf(image));
            } else {
              follow();
            }
          }}
          options={[
            { value: FOLLOW, label: 'Follow what runs' },
            ...(chosen === 'loose' ? [{ value: 'loose', label: 'Unnamed memory' }] : []),
            ...images.map((image) => ({
              value: image.id,
              label:
                image.path === barePath
                  ? `${image.name}, bare machine`
                  : image.pid === null
                    ? image.id === 'rom' || image.id === 'kernel'
                      ? image.name
                      : `${image.name}, ended`
                    : image.pid < 0
                      ? `${image.name}, shared library`
                      : `${image.name}, process ${image.pid}`,
            })),
            { value: BARE, label: 'Your own, without TernDOS' },
          ]}
        />
        {language !== 'asm' && paper?.image && paper.image.files.length > 0 && (
          <Select
            size="s"
            label="Source file"
            className="file-choice"
            value={file}
            onChange={(name) => {
              const image = paper.image;
              if (image && name) {
                openPaper(image, name, language).then(
                  (next) => {
                    const start = next.listing.starts[0]?.address;
                    if (start === undefined) {
                      toast(`${name} gave this program no code of its own.`);
                    } else {
                      goTo(Math.min(...next.listing.starts.map((item) => item.address)));
                      show(next, next.listing.starts.reduce((best, item) => (item.row < best.row ? item : best)).address, true);
                    }
                  },
                  () => toast({ text: `The source of ${name} was not found.`, level: 'warning' }),
                );
              }
            }}
            options={[...(file ? [] : [{ value: '', label: 'Assembly only' }]), ...paper.image.files.map((name) => ({ value: name, label: name }))]}
          />
        )}
        <GoTo onGo={goTo} label="Go to name or address" near={paper?.image} />
        <Button size="s" variant="quiet" pressed={trytes} tip="The numbers that stand in memory for each instruction" onClick={() => setTrytes(!trytes)}>
          Trytes
        </Button>
        <span className="tool-group" role="group" aria-label="Step">
          <IconButton size="s" label="Step into" tip={`${lines ? 'Next line of C, also inside a called function' : 'One instruction'}\nF11`} icon={<ArrowBendDownRightIcon size={16} />} onClick={into} />
          <IconButton size="s" label="Step over" tip={`${lines ? 'Next line of C; called functions run to their end' : 'One instruction; called functions run to their end'}\nF10`} icon={<ArrowUDownRightIcon size={16} />} onClick={over} />
          <IconButton size="s" label="Step out" tip={'Run until this function returns\nShift+F11'} icon={<ArrowBendUpLeftIcon size={16} />} onClick={() => step('out')} />
          <IconButton size="s" label="Run to the marked line" tip={'Run to the marked line\nCtrl+F10'} icon={<ArrowLineDownIcon size={16} />} onClick={() => runTo(row)} />
        </span>
        {(!following || away) && (
          <Button size="s" icon={<CrosshairSimpleIcon size={14} />} onClick={() => follow(true)}>
            Back to what runs
          </Button>
        )}
      </div>
      <CodeStatus fast={fast} halted={halted} />
      {problem ? (
        <Empty title="This code cannot be shown">{problem}</Empty>
      ) : paper ? (
        <div className="code-body">
          <ListingPaper
            id={id}
            listing={paper.listing}
            current={pc}
            reveal={reveal}
            cursor={cursor}
            onCursor={setCursor}
            onUserScroll={() => setAway(true)}
            onToggle={toggle}
            onCondition={edit}
            onFollow={goTo}
            onExecution={(id) => {
              changeSettings({ instructionCard: true });
              setExecution(id);
            }}
            onKey={onKey}
            breakpoints={breakpoints}
            trail={trail}
            heat={heat}
            trytes={trytes}
            file={paper.file ?? null}
            onName={fast ? null : onName}
          />
          <Variables />
        </div>
      ) : (
        <Empty title="Waiting for the machine">The listing appears as soon as something runs.</Empty>
      )}
      {paper && !problem && <InstructionCard address={pc} chosen={execution} onChoose={setExecution} />}
      <BreakpointDialog place={editing} onClose={() => setEditing(null)} />
    </div>
  );
}

function CodeStatus({ fast, halted }: { fast: boolean; halted: boolean }) {
  const running = useCalm((state) => state.status?.running ?? false);
  const stop = useCalm((state) => state.status?.stop?.text ?? null);
  const program = useCalm((state) => state.status?.program?.name ?? null, 2);
  const where = useCalm((state) => state.status?.where ?? null);
  const place = where?.symbol ? symbolText(where.symbol, where.offset) : null;
  return (
    <p className="code-status" role="status">
      {running ? (
        halted ? (
          <>
            <strong>The processor sleeps</strong> until an interrupt has work for it.
          </>
        ) : fast ? (
          <>
            <strong>{program ? `${program} runs.` : 'Running.'}</strong> The gold line is a sample, taken a few times per second. Pause to read along.
          </>
        ) : (
          <strong>Running slowly enough to follow.</strong>
        )
      ) : (
        <>
          <strong>{stop ?? 'Stopped'}.</strong> {place && `Next is ${place}${where?.line ? `, ${where.file} line ${where.line}` : ''}.`}
        </>
      )}
    </p>
  );
}
