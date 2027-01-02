import { useCallback, useRef, useState } from 'react';
import { toast } from '../design';
import type { FileEntry } from '../net/protocol';
import { useBlocks, useMachine } from '../net/stores';
import { IN_PAGE } from '../local/mode';
import { DriveBackup } from './DriveBackup';
import { DrivePane } from './DrivePane';
import { Editor } from './Editor';
import { dosName, freeName, join } from './model/paths';
import { complain, fetchFile, listFiles, writeBytes } from './transfer';
import './files.css';

/** The two drives of the machine side by side, and an editor for texts. */
export default function FilesView() {
  // Running a program needs to know what is on the screen.
  useBlocks(['status', 'os'], 2);
  const powered = useMachine((state) => state.status?.powered ?? true);
  const [pathC, setPathC] = useState('C:\\');
  const [pathH, setPathH] = useState('H:\\');
  const [file, setFile] = useState<FileEntry | null>(null);
  const dirty = useRef(false);
  const setDirty = useCallback((value: boolean) => {
    dirty.current = value;
  }, []);

  const open = (entry: FileEntry): void => {
    if (dirty.current && entry.path !== file?.path) {
      toast({ text: `${file?.name} is not saved yet. Save or close it first.`, level: 'warning' });
      return;
    }
    setFile(entry);
  };
  const close = (): void => {
    dirty.current = false;
    setFile(null);
  };
  const copy = async (entry: FileEntry): Promise<void> => {
    try {
      const file = await fetchFile(entry);
      const name = freeName(dosName(file.name), await listFiles(pathH));
      await writeBytes(join(pathH, name), file.content);
      if (/\.EXE$/i.test(name)) {
        // The names and line numbers for the debugger lie beside a program. Not every program has them.
        await fetchFile({ name: '', path: entry.path.replace(/\.EXE$/i, '.SYM') })
          .then((symbols) => writeBytes(join(pathH, name.replace(/\.EXE$/i, '.SYM')), symbols.content))
          .catch(() => undefined);
      }
      toast(
        file.name === entry.name
          ? `${name} is on drive H now, where you can change it.`
          : `${entry.name} holds trytes that are neither text nor bytes. It is on drive H as ${name}, and COPY unpacks it again.`,
      );
    } catch (error) {
      complain(error, 'It could not be copied.');
    }
  };
  return (
    <div className="on-film files-view">
      <div className="drives">
        <DrivePane
          drive="C"
          title="Drive C"
          help={
            powered
              ? 'The disk inside the machine. Read only here while the machine is on, because TernDOS is writing to it. Commands on the screen can change it.'
              : 'The disk inside the machine. While the machine is off, its files can be changed here.'
          }
          path={pathC}
          onPath={setPathC}
          writable={!powered}
          onOpen={(entry) => open({ ...entry, readOnly: powered })}
          onCopy={IN_PAGE ? undefined : (entry) => void copy(entry)}
          tools={!IN_PAGE && <DriveBackup />}
          onDeleted={(path) => path === file?.path && close()}
        />
        {!IN_PAGE && (
          <DrivePane
            drive="H"
            title="Drive H"
            help="A folder of your real computer. TernDOS sees it too, so this is the way for files in and out."
            path={pathH}
            onPath={setPathH}
            writable
            onOpen={open}
            onDeleted={(path) => path === file?.path && close()}
          />
        )}
      </div>
      {file && <Editor key={file.path} entry={file.path.startsWith('C') && powered ? { ...file, readOnly: true } : file} onClose={close} onDirty={setDirty} />}
    </div>
  );
}
