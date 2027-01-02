import { IN_PAGE } from '../local/mode';
import { useEffect, useId, useRef, useState, type FormEvent, type ReactNode, type RefObject } from 'react';
import { BookmarkSimpleIcon } from '@phosphor-icons/react/dist/csr/BookmarkSimple';
import { PencilSimpleIcon } from '@phosphor-icons/react/dist/csr/PencilSimple';
import { TrashIcon } from '@phosphor-icons/react/dist/csr/Trash';
import { Button, classes, Dialog, IconButton, toast } from '../design';
import type { SnapshotDto } from '../net/protocol';
import { useBlocks, useMachine } from '../net/stores';
import { MomentPicture } from './MomentPicture';
import { backTo, deleteMoment, graphicsOf, isGraphics, listMoments, loadMoment, reasonOf, renameMoment, saveMoment, screenInWords, sizeOf, suggestName, whenOf, type WayBack } from './moments';
import './snapshots.css';

const LONGEST_NAME = 200;

/** A row either offers its buttons or asks something. */
type Question = 'rename' | 'delete' | 'load';

export default function MomentsDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  return (
    <Dialog open={open} onClose={onClose} title="Saved moments" wide>
      <Moments onClose={onClose} />
    </Dialog>
  );
}

function Moments({ onClose }: { onClose: () => void }) {
  const [moments, setMoments] = useState<SnapshotDto[] | null>(null);
  const [asking, setAsking] = useState<{ id: number; question: Question } | null>(null);
  const [large, setLarge] = useState<number | null>(null);
  const [said, setSaid] = useState('');
  const [problem, setProblem] = useState('');
  const list = useRef<HTMLUListElement>(null);
  const name = useRef<HTMLInputElement>(null);
  /** Which button gets the focus back after a question, because the one that was pressed is gone meanwhile. */
  const next = useRef<{ id: number; act: Question } | 'name' | null>(null);

  /** One thing at a time. The buttons stay enabled meanwhile, because a disabled one would lose the focus. */
  const working = useRef(false);

  const attempt = async (doing: string, work: () => Promise<string>): Promise<void> => {
    if (working.current) {
      return;
    }
    working.current = true;
    setProblem('');
    setSaid(doing);
    try {
      setSaid(await work());
    } catch (error) {
      setSaid('');
      setProblem(reasonOf(error));
      // Another window may have changed the list.
      refresh().catch(() => undefined);
    } finally {
      working.current = false;
    }
  };
  /** Counts the requests for the list, so that a slow old answer cannot replace a newer one. */
  const asked = useRef(0);
  const refresh = async (): Promise<void> => {
    const mine = ++asked.current;
    const found = await listMoments();
    if (mine === asked.current) {
      setMoments(found);
    }
  };

  // Not an attempt: whoever saves at once does not have to wait for the list.
  useEffect(() => void refresh().catch((error: unknown) => setProblem(reasonOf(error))), []);
  useEffect(() => {
    if (next.current === 'name') {
      name.current?.focus();
    } else if (next.current) {
      list.current?.querySelector<HTMLElement>(`[data-moment="${next.current.id}"] [data-act="${next.current.act}"]`)?.focus();
    }
    next.current = null;
  }, [asking, moments]);

  const stopAsking = (id: number, act: Question): void => {
    next.current = { id, act };
    setAsking(null);
  };
  const save = (wanted: string): Promise<void> =>
    attempt('Saving', async () => {
      const saved = await saveMoment(wanted);
      await refresh();
      return `Saved as "${saved.name}".`;
    });
  const load = (moment: SnapshotDto): Promise<void> =>
    attempt('Loading', async () => {
      const way = await loadMoment(moment, useMachine.getState().status);
      onClose();
      toast({
        text: `The machine stands still at "${moment.name}".`,
        // The way back is wanted after a look around, not within seconds.
        keep: way ? 'way back' : undefined,
        action: way ? { label: 'Back to where I was', run: () => void goBack(way) } : undefined,
      });
      return '';
    });
  const rename = (moment: SnapshotDto, wanted: string): Promise<void> =>
    attempt('', async () => {
      if (wanted.trim() !== moment.name) {
        await renameMoment(moment, wanted);
        await refresh();
      }
      stopAsking(moment.id, 'rename');
      return '';
    });
  const remove = (moment: SnapshotDto): Promise<void> =>
    attempt('', async () => {
      await deleteMoment(moment);
      const at = moments?.indexOf(moment) ?? -1;
      const neighbour = moments?.[at + 1] ?? moments?.[at - 1];
      await refresh();
      next.current = neighbour ? { id: neighbour.id, act: 'load' } : 'name';
      setAsking(null);
      return `Deleted "${moment.name}".`;
    });

  return (
    <div className="moments">
      <SaveForm field={name} moments={moments ?? []} onSave={save} />
      <p className="help">
        A moment holds the processor, the memory, the screen and drive C, so loading one also takes drive C back to that time
        {IN_PAGE ? '.' : ', while files on drive H stay as they are now.'}
      </p>
      <p className="moments-said" role="status">
        {said}
      </p>
      {problem && (
        <p className="moments-problem" role="alert">
          {problem}
        </p>
      )}
      {moments?.length === 0 && <p className="moments-none">Nothing is saved yet. Save a moment before you try something, and come back to it whenever you like.</p>}
      <ul ref={list} aria-label="Saved moments">
        {moments?.map((moment) => (
          <Row
            key={moment.id}
            moment={moment}
            large={large === moment.id}
            question={asking?.id === moment.id ? asking.question : null}
            onLarge={() => setLarge(large === moment.id ? null : moment.id)}
            onAsk={(question) => setAsking({ id: moment.id, question })}
            onStop={(act) => stopAsking(moment.id, act)}
            onLoad={() => void load(moment)}
            onRename={(wanted) => void rename(moment, wanted)}
            onDelete={() => void remove(moment)}
          />
        ))}
      </ul>
    </div>
  );
}

async function goBack(way: WayBack): Promise<void> {
  try {
    await backTo(way, useMachine.getState().status);
    toast(way.ran ? 'You are back where you were, and the machine goes on.' : 'You are back where you were. The machine stands still, as it did then.');
  } catch (error) {
    toast({ level: 'error', text: `Going back did not work. ${reasonOf(error)}` });
  }
}

function SaveForm({ field, moments, onSave }: { field: RefObject<HTMLInputElement | null>; moments: SnapshotDto[]; onSave: (name: string) => Promise<void> }) {
  const id = useId();
  useBlocks(['status', 'os'], 2);
  const powered = useMachine((state) => state.connected && (state.status?.powered ?? false));
  const [typed, setTyped] = useState<string | null>(null);
  const [now, setNow] = useState(() => new Date());
  // Until somebody types, the name follows the program and the clock.
  useEffect(() => {
    if (typed !== null) {
      return undefined;
    }
    const timer = setInterval(() => setNow(new Date()), 2000);
    return () => clearInterval(timer);
  }, [typed]);
  const { status, os } = useMachine.getState();
  const name = typed ?? (powered ? suggestName(status, os, moments, now) : '');
  const submit = (event: FormEvent): void => {
    event.preventDefault();
    if (powered && name.trim() !== '') {
      void onSave(name).then(() => setTyped(null));
    }
  };
  return (
    <form className="moment-save" onSubmit={submit}>
      <label htmlFor={id}>Name of this moment</label>
      <input
        // The dialog gives the focus to the element with this attribute, which React does not write.
        ref={(element) => {
          field.current = element;
          element?.setAttribute('autofocus', '');
        }}
        id={id}
        className="field"
        value={name}
        maxLength={LONGEST_NAME}
        disabled={!powered}
        autoComplete="off"
        spellCheck={false}
        onFocus={(event) => event.target.select()}
        onChange={(event) => setTyped(event.target.value)}
      />
      <Button type="submit" variant="main" icon={<BookmarkSimpleIcon size={16} />} disabled={!powered || name.trim() === ''}>
        Save this moment
      </Button>
      {!powered && <p className="help">The computer is off, so there is nothing to save. Loading a moment switches it on.</p>}
    </form>
  );
}

interface RowProps {
  moment: SnapshotDto;
  large: boolean;
  question: Question | null;
  onLarge: () => void;
  onAsk: (question: Question) => void;
  onStop: (act: Question) => void;
  onLoad: () => void;
  onRename: (name: string) => void;
  onDelete: () => void;
}

function Row({ moment, large, question, onLarge, onAsk, onStop, onLoad, onRename, onDelete }: RowProps) {
  const [name, setName] = useState(moment.name);
  const graphics = graphicsOf(moment.preview);
  return (
    <li data-moment={moment.id} className={classes('moment', large && 'moment-large')}>
      {isGraphics(moment.preview) && !graphics ? (
        <p className="moment-picture moment-graphics">Graphics were on the screen. This moment was saved before pictures of them were kept.</p>
      ) : (
        <button
          type="button"
          className="moment-picture"
          aria-label={`Show the screen large. ${screenInWords(moment.preview)}`}
          aria-pressed={large}
          data-tip={large ? 'Show it small' : 'Show it large'}
          onClick={onLarge}
        >
          {graphics ? <img src={graphics} alt="" /> : <MomentPicture preview={moment.preview} />}
        </button>
      )}
      <div className="moment-text">
        {question === 'rename' ? (
          <form
            className="moment-rename"
            onSubmit={(event) => {
              event.preventDefault();
              onRename(name);
            }}
          >
            <input
              className="field"
              aria-label={`New name for ${moment.name}`}
              value={name}
              maxLength={LONGEST_NAME}
              autoFocus
              autoComplete="off"
              spellCheck={false}
              onFocus={(event) => event.target.select()}
              onChange={(event) => setName(event.target.value)}
              onKeyDown={(event) => {
                if (event.key === 'Escape') {
                  // Only the renaming ends, not the dialog.
                  event.preventDefault();
                  event.stopPropagation();
                  onStop('rename');
                }
              }}
            />
            <Button type="submit" size="s" disabled={name.trim() === ''}>
              Rename
            </Button>
            <Button size="s" onClick={() => onStop('rename')}>
              Cancel
            </Button>
          </form>
        ) : (
          <strong>{moment.name}</strong>
        )}
        <span className="moment-facts">
          <time dateTime={moment.created}>{whenOf(moment.created, new Date())}</time>
          <span>{sizeOf(moment.size)}</span>
        </span>
        {moment.automatic && <p className="help">Saved by itself when you loaded another moment. Only the newest three of these are kept. Give this one a name to keep it for good.</p>}
        {question === 'delete' && (
          <Ask text="Delete this moment? It cannot be brought back." onStop={() => onStop('delete')} stop="Keep it">
            <Button size="s" variant="danger" onClick={onDelete}>
              Delete
            </Button>
          </Ask>
        )}
        {question === 'load' && (
          <Ask text="The computer is off, so there is no way back: drive C changes to what it was then." onStop={() => onStop('load')} stop="Cancel">
            <Button size="s" onClick={onLoad}>
              Load anyway
            </Button>
          </Ask>
        )}
      </div>
      {question === null && (
        <div className="moment-buttons">
          <Button size="s" data-act="load" aria-label={`Load ${moment.name}`} onClick={() => (useMachine.getState().status?.powered ? onLoad() : onAsk('load'))}>
            Load
          </Button>
          <IconButton
            size="s"
            data-act="rename"
            label={`Rename ${moment.name}`}
            tip="Rename"
            icon={<PencilSimpleIcon size={14} />}
            onClick={() => {
              setName(moment.name);
              onAsk('rename');
            }}
          />
          <IconButton size="s" data-act="delete" label={`Delete ${moment.name}`} tip="Delete" icon={<TrashIcon size={14} />} onClick={() => onAsk('delete')} />
        </div>
      )}
    </li>
  );
}

/** A question inside the row. The focus goes to the harmless answer. */
function Ask({ text, stop, onStop, children }: { text: string; stop: string; onStop: () => void; children: ReactNode }) {
  return (
    <div className="moment-ask" role="group" aria-label={text}>
      <span>{text}</span>
      {children}
      <Button size="s" autoFocus onClick={onStop}>
        {stop}
      </Button>
    </div>
  );
}
