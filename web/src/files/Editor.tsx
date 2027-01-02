import { useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { XIcon } from '@phosphor-icons/react/dist/csr/X';
import { Button, Dialog, Empty, IconButton, toast } from '../design';
import { connection } from '../net/client';
import type { FileEntry } from '../net/protocol';
import { sizeText } from './model/paths';
import { complain, download, readFile, writeText } from './transfer';

export interface EditorProps {
  entry: FileEntry;
  onClose: () => void;
  /** Tells whether there is something that would be lost. */
  onDirty: (dirty: boolean) => void;
}

/** One text file. TernDOS wants two characters at the end of a line or one; what the file had is kept. */
export function Editor({ entry, onClose, onDirty }: EditorProps) {
  const [saved, setSaved] = useState<string | null>(null);
  const [text, setText] = useState('');
  const [state, setState] = useState<'loading' | 'text' | 'other' | 'failed'>('loading');
  const [asking, setAsking] = useState(false);
  /** Someone else changed the file while there are changes here. */
  const [overtaken, setOvertaken] = useState(false);
  const windowsLines = useRef(false);
  const dirty = saved !== null && text !== saved;
  const now = useRef({ saved, dirty });
  now.current = { saved, dirty };

  const read = (): void => {
    setState('loading');
    readFile(entry.path).then(
      (content) => {
        if (content.text === null) {
          setState('other');
          return;
        }
        windowsLines.current = content.text.includes('\r\n');
        const plain = content.text.replace(/\r\n/g, '\n');
        setSaved(plain);
        setText(plain);
        setState('text');
      },
      (error: unknown) => {
        complain(error, 'The file could not be read.');
        setState('failed');
      },
    );
  };
  useEffect(read, [entry.path]);
  useEffect(
    () =>
      connection.onEvent((event) => {
        if (event.t !== 'filesChanged' || now.current.saved === null) {
          return;
        }
        readFile(entry.path).then(
          (content) => {
            const plain = content.text?.replace(/\r\n/g, '\n') ?? null;
            if (plain === null || plain === now.current.saved) {
              return;
            }
            if (now.current.dirty) {
              setOvertaken(true);
            } else {
              setSaved(plain);
              setText(plain);
            }
          },
          // It was deleted. What is here can still be saved.
          () => undefined,
        );
      }),
    [entry.path],
  );
  useEffect(() => onDirty(dirty), [dirty]);
  useEffect(() => {
    if (!dirty) {
      return undefined;
    }
    const warn = (event: BeforeUnloadEvent): void => event.preventDefault();
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty]);

  const save = async (): Promise<void> => {
    if (entry.readOnly || !dirty) {
      return;
    }
    const sent = text;
    try {
      await writeText(entry.path, windowsLines.current ? sent.replace(/\n/g, '\r\n') : sent);
      setSaved(sent);
      setOvertaken(false);
      toast(`${entry.name} is saved.`);
    } catch (error) {
      complain(error, 'The file could not be saved.');
    }
  };
  const press = (event: KeyboardEvent): void => {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
      event.preventDefault();
      void save();
    }
  };
  return (
    <section className="editor" aria-label={`Editor for ${entry.name}`} onKeyDown={press}>
      <header>
        <h2 className="code">{entry.path}</h2>
        <span role="status">{state === 'text' && (entry.readOnly ? 'read only' : dirty ? (overtaken ? 'not saved yet, and changed by someone else. Saving replaces that' : 'not saved yet') : 'saved')}</span>
        {!entry.readOnly && state === 'text' && (
          <Button size="s" variant="main" disabled={!dirty} onClick={() => void save()} tip="Ctrl+S">
            Save
          </Button>
        )}
        <IconButton size="s" label="Close the file" icon={<XIcon size={15} />} onClick={() => (dirty ? setAsking(true) : onClose())} />
      </header>
      {state === 'text' ? (
        <textarea
          className="code"
          aria-label={`Text of ${entry.name}`}
          value={text}
          readOnly={entry.readOnly}
          spellCheck={false}
          wrap="off"
          onChange={(event) => setText(event.target.value)}
        />
      ) : state === 'loading' ? (
        <Empty title="Reading" />
      ) : state === 'failed' ? (
        <Empty title="Not readable" action={<Button onClick={read}>Try again</Button>} />
      ) : (
        <Empty
          title="This is not a text"
          action={
            <Button onClick={() => void download(entry).catch((error: unknown) => complain(error, 'It could not be downloaded.'))}>Download</Button>
          }
        >
          {entry.name} holds {sizeText(entry)} of a program or of data. Programs can be read in the code view while they run.
        </Empty>
      )}
      <Dialog
        open={asking}
        onClose={() => setAsking(false)}
        title="Close without saving?"
        actions={
          <Button variant="danger" onClick={onClose}>
            Close without saving
          </Button>
        }
      >
        <p>The changes to {entry.name} would be lost.</p>
      </Dialog>
    </section>
  );
}
