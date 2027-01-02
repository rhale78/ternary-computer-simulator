import { useCallback, useEffect, useId, useRef, useState, type DragEvent, type KeyboardEvent, type ReactNode } from 'react';
import { CopyIcon } from '@phosphor-icons/react/dist/csr/Copy';
import { DownloadSimpleIcon } from '@phosphor-icons/react/dist/csr/DownloadSimple';
import { FileIcon } from '@phosphor-icons/react/dist/csr/File';
import { FilePlusIcon } from '@phosphor-icons/react/dist/csr/FilePlus';
import { FolderIcon } from '@phosphor-icons/react/dist/csr/Folder';
import { FolderPlusIcon } from '@phosphor-icons/react/dist/csr/FolderPlus';
import { PlayIcon } from '@phosphor-icons/react/dist/csr/Play';
import { TrashIcon } from '@phosphor-icons/react/dist/csr/Trash';
import { UploadSimpleIcon } from '@phosphor-icons/react/dist/csr/UploadSimple';
import { Button, classes, Dialog, Empty, IconButton, Menu, toast } from '../design';
import { ApiError } from '../net/api';
import { connection } from '../net/client';
import type { FileEntry, FileForm } from '../net/protocol';
import { commandFor, crumbs, dosName, freeName, join, nameProblem, parentOf, sizeText, sortEntries, storedAs } from './model/paths';
import { complain, deleteFile, download, listFiles, makeFolder, runProgram, writeBytes, writeText } from './transfer';

const FORMS: readonly { form: FileForm; label: string; fetched: string; stored: string }[] = [
  { form: 'text', label: 'As text', fetched: 'UTF-8, one character for every tryte', stored: 'UTF-8, one tryte for every character' },
  { form: 'bytes', label: 'As bytes', fetched: 'One byte for every tryte from 0 to 255', stored: 'One tryte for every byte, whatever the name' },
  { form: 'trits', label: 'As .TRB', fetched: 'Keeps every tryte of any file', stored: 'Unpacks the trytes from a .TRB file' },
];

/** Programs in the machine write to drive C without telling anyone. */
const LOOK_AGAIN_MS = 4000;

export interface DrivePaneProps {
  drive: 'C' | 'H';
  title: string;
  help: string;
  path: string;
  onPath: (path: string) => void;
  /** Drive C belongs to TernDOS while the machine is on. */
  writable: boolean;
  onOpen: (entry: FileEntry) => void;
  /** Copies a file to the folder shown in the other pane, if that can be written. */
  onCopy?: (entry: FileEntry) => void;
  onDeleted: (path: string) => void;
  /** Buttons for the drive as a whole. */
  tools?: ReactNode;
}

export function DrivePane({ drive, title, help, path, onPath, writable, onOpen, onCopy, onDeleted, tools }: DrivePaneProps) {
  const id = useId();
  const [entries, setEntries] = useState<FileEntry[] | null>(null);
  const [problem, setProblem] = useState('');
  const [chosen, setChosen] = useState<string | null>(null);
  const [asking, setAsking] = useState<'file' | 'folder' | 'delete' | null>(null);
  const [name, setName] = useState('');
  const [over, setOver] = useState(false);
  const list = useRef<HTMLUListElement>(null);
  const picker = useRef<HTMLInputElement>(null);
  const pickedForm = useRef<FileForm>(undefined);
  const shown = useRef(path);
  shown.current = path;

  const refresh = useCallback(async () => {
    try {
      const found = await listFiles(path);
      // Someone may have gone on to another folder while this one was read.
      if (shown.current === path) {
        setEntries(sortEntries(found));
        setProblem('');
      }
    } catch (error) {
      if (shown.current !== path) {
        return;
      }
      const parent = parentOf(path);
      if (error instanceof ApiError && error.status === 404 && parent) {
        onPath(parent);
      } else {
        setProblem(error instanceof ApiError ? error.message : 'The server does not answer.');
      }
    }
  }, [path, onPath]);

  useEffect(() => {
    setEntries(null);
    setChosen(null);
  }, [path]);
  useEffect(() => {
    void refresh();
    const stops = [
      connection.onEvent((event) => event.t === 'filesChanged' && void refresh()),
      connection.onState((connected) => connected && void refresh()),
    ];
    const timer = window.setInterval(() => document.visibilityState === 'visible' && void refresh(), LOOK_AGAIN_MS);
    return () => {
      stops.forEach((stop) => stop());
      clearInterval(timer);
    };
  }, [refresh]);

  const entry = entries?.find((item) => item.path === chosen) ?? null;
  const command = entry && commandFor(entry);
  const open = (item: FileEntry): void => (item.directory ? onPath(item.path) : onOpen(item));

  const pick = (form?: FileForm): void => {
    pickedForm.current = form;
    picker.current?.click();
  };
  const upload = async (files: File[], wanted?: FileForm): Promise<void> => {
    let there = entries ?? [];
    for (const file of files) {
      const { name: plain, form } = storedAs(file.name, drive, wanted);
      const target = freeName(dosName(plain), there);
      try {
        await writeBytes(join(path, target), file, form);
        there = [...there, { name: target, path: join(path, target), directory: false, size: file.size, modified: '', readOnly: false }];
        toast(target === file.name ? `${target} is on drive ${drive}.` : `${file.name} is on drive ${drive} as ${target}.`);
      } catch (error) {
        complain(error, `${file.name} could not be stored.`);
      }
    }
    void refresh();
  };
  const drop = (event: DragEvent): void => {
    event.preventDefault();
    setOver(false);
    const items = [...event.dataTransfer.items].filter((item) => item.kind === 'file');
    const files = items.filter((item) => !item.webkitGetAsEntry()?.isDirectory).flatMap((item) => item.getAsFile() ?? []);
    if (files.length < items.length) {
      toast({ text: 'Folders cannot be dropped here. Make the folder first, open it, and drop the files.', level: 'warning' });
    }
    void upload(files);
  };
  const create = async (): Promise<void> => {
    if (nameProblem(name, entries ?? [])) {
      return;
    }
    const target = join(path, name.trim());
    const folder = asking === 'folder';
    try {
      await (folder ? makeFolder(target) : writeText(target, ''));
      setAsking(null);
      await refresh();
      setChosen(target);
      if (!folder) {
        onOpen({ name, path: target, directory: false, size: 0, modified: '', readOnly: false });
      }
    } catch (error) {
      complain(error, 'That did not work.');
    }
  };
  const remove = async (): Promise<void> => {
    if (!entry) {
      return;
    }
    setAsking(null);
    try {
      await deleteFile(entry.path);
      onDeleted(entry.path);
      setChosen(null);
    } catch (error) {
      complain(error, 'It could not be deleted.');
    }
    void refresh();
    list.current?.focus();
  };

  const press = (event: KeyboardEvent): void => {
    if (!entries || event.ctrlKey || event.altKey || event.metaKey) {
      return;
    }
    const index = entries.findIndex((item) => item.path === chosen);
    const to = { ArrowDown: index + 1, ArrowUp: index < 0 ? 0 : index - 1, Home: 0, End: entries.length - 1 }[event.key];
    if (to !== undefined) {
      event.preventDefault();
      setChosen(entries[Math.max(0, Math.min(entries.length - 1, to))]?.path ?? null);
    } else if (event.key === 'Enter' && entry) {
      event.preventDefault();
      open(entry);
    } else if (event.key === 'Backspace') {
      event.preventDefault();
      const parent = parentOf(path);
      if (parent) {
        onPath(parent);
      }
    } else if (event.key === 'Delete' && entry && writable) {
      setAsking('delete');
    }
  };
  useEffect(() => {
    list.current?.querySelector('[aria-selected=true]')?.scrollIntoView({ block: 'nearest' });
  }, [chosen]);

  const wrongName = name === '' ? null : nameProblem(name, entries ?? []);
  return (
    <section
      className={classes('drive', over && 'drive-over')}
      aria-label={title}
      onDragOver={(event) => {
        if (event.dataTransfer.types.includes('Files')) {
          event.preventDefault();
          event.dataTransfer.dropEffect = writable ? 'copy' : 'none';
          setOver(writable);
        }
      }}
      onDragLeave={(event) => !event.currentTarget.contains(event.relatedTarget as Node | null) && setOver(false)}
      onDrop={writable ? drop : (event) => event.preventDefault()}
    >
      <header className="drive-head">
        <h2>{title}</h2>
        <p>{help}</p>
      </header>
      <div className="drive-bar">
        <nav aria-label={`Folder on drive ${drive}`}>
          {crumbs(path).map((crumb, i, all) => (
            <span key={crumb.path}>
              {i > 0 && <span aria-hidden>\</span>}
              <button type="button" className="code" aria-current={i === all.length - 1 ? 'page' : undefined} onClick={() => onPath(crumb.path)}>
                {crumb.name}
              </button>
            </span>
          ))}
        </nav>
        {writable && (
          <>
            <IconButton
              size="s"
              label="New text file"
              icon={<FilePlusIcon size={16} />}
              onClick={() => {
                setName(freeName('NEW.C', entries ?? []));
                setAsking('file');
              }}
            />
            <IconButton
              size="s"
              label="New folder"
              icon={<FolderPlusIcon size={16} />}
              onClick={() => {
                setName(freeName('NEW', entries ?? []));
                setAsking('folder');
              }}
            />
            <Button size="s" icon={<UploadSimpleIcon size={14} />} onClick={() => pick()} tip="Or drop files anywhere on this list">
              Upload
            </Button>
            {drive === 'C' && (
              <Menu size="s" trigger="Upload as" items={FORMS.map(({ form, label, stored }) => ({ id: form, label, help: stored, onSelect: () => pick(form) }))} />
            )}
            <input
              ref={picker}
              type="file"
              multiple
              hidden
              onChange={(event) => {
                void upload([...(event.target.files ?? [])], pickedForm.current);
                event.target.value = '';
              }}
            />
          </>
        )}
        {tools}
      </div>
      {problem ? (
        <Empty title="Not readable now" action={<Button onClick={() => void refresh()}>Try again</Button>}>
          {problem}
        </Empty>
      ) : entries?.length === 0 ? (
        <Empty title="An empty folder">{writable ? 'Drop files here, or make a new one.' : 'Nothing is stored here.'}</Empty>
      ) : (
        <ul ref={list} className="file-list" role="listbox" aria-label={`Files in ${path}`} aria-activedescendant={entry ? `${id}-${entry.name}` : undefined} tabIndex={0} onKeyDown={press}>
          {entries?.map((item) => (
            <li key={item.path} id={`${id}-${item.name}`} role="option" aria-selected={item.path === chosen} onClick={() => setChosen(item.path)} onDoubleClick={() => open(item)}>
              {item.directory ? <FolderIcon size={16} weight="fill" /> : <FileIcon size={16} />}
              <span className="code file-name">{item.name}</span>
              <span className="file-size">{sizeText(item)}</span>
              <span className="file-date">{item.modified.slice(0, 16).replace('T', ' ')}</span>
            </li>
          ))}
        </ul>
      )}
      <footer className="drive-actions" aria-label={entry ? `What to do with ${entry.name}` : undefined}>
        {!entry ? (
          <span>Choose a file to see what can be done with it.</span>
        ) : (
          <>
            {command && (
              <Button size="s" variant="main" icon={<PlayIcon size={14} />} onClick={() => runProgram(entry)} tip={`Shows the screen and types ${command}`}>
                Run
              </Button>
            )}
            <Button size="s" onClick={() => open(entry)}>
              Open
            </Button>
            {!entry.directory && onCopy && (
              <Button size="s" icon={<CopyIcon size={14} />} onClick={() => onCopy(entry)}>
                Copy to H
              </Button>
            )}
            {!entry.directory && (
              <Button size="s" icon={<DownloadSimpleIcon size={14} />} onClick={() => void download(entry).catch((error: unknown) => complain(error, 'It could not be downloaded.'))}>
                Download
              </Button>
            )}
            {!entry.directory && (
              <Menu
                size="s"
                trigger="Download as"
                items={FORMS.map(({ form, label, fetched }) => ({
                  id: form,
                  label,
                  help: fetched,
                  onSelect: () => void download(entry, form).catch((error: unknown) => complain(error, 'It could not be downloaded.')),
                }))}
              />
            )}
            {writable && (
              <Button size="s" variant="danger" icon={<TrashIcon size={14} />} onClick={() => setAsking('delete')}>
                Delete
              </Button>
            )}
          </>
        )}
      </footer>
      {over && <div className="drop-note">Drop to store in {path}</div>}
      <Dialog
        open={asking === 'file' || asking === 'folder'}
        onClose={() => setAsking(null)}
        title={asking === 'folder' ? 'New folder' : 'New text file'}
        actions={
          <Button variant="main" disabled={name === '' || wrongName !== null} onClick={() => void create()}>
            Create
          </Button>
        }
      >
        <label className="name-field">
          Name, in {path}
          <input
            className="field code"
            value={name}
            autoFocus
            spellCheck={false}
            aria-invalid={wrongName !== null}
            onFocus={(event) => event.target.select()}
            onChange={(event) => setName(event.target.value)}
            onKeyDown={(event) => event.key === 'Enter' && void create()}
          />
        </label>
        <p className="files-wrong" role="status">
          {wrongName}
        </p>
      </Dialog>
      <Dialog
        open={asking === 'delete' && entry !== null}
        onClose={() => setAsking(null)}
        title={`Delete ${entry?.name ?? ''}?`}
        actions={
          <Button variant="danger" onClick={() => void remove()} autoFocus>
            Delete
          </Button>
        }
      >
        <p>{drive === 'H' ? 'It is removed from the shared folder on your real computer too. This cannot be undone.' : 'It is removed from the disk of the machine. This cannot be undone.'}</p>
      </Dialog>
    </section>
  );
}
