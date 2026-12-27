import { useEffect, useId, useRef, useState } from 'react';
import { Button, Choice, Dialog } from '../../design';
import { listFiles, readFile } from '../../files/transfer';
import { api } from '../../net/api';
import type { BareResult, BareSample, BareStart, FileEntry } from '../../net/protocol';
import { useMachine } from '../../net/stores';
import { closeBare, loadBare, reasonOf, useBare } from './bare';
import { EMPTY, isOpenable, isProgram, rangeOfLine, requestOf, type Draft } from './model';

const MOST_BYTES = 1024 * 1024;

export default function BareDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const [answer, setAnswer] = useState<BareResult | null>(null);
  const [problem, setProblem] = useState('');
  const working = useRef(false);
  const usable = useMachine((state) => state.connected && !state.viewer);
  const draft = useBare((state) => state.draft);
  const change = (next: Partial<Draft>): void => {
    setAnswer(null);
    setProblem('');
    useBare.setState(({ draft: old }) => ({ draft: { ...old, ...next } }));
  };
  const load = async (): Promise<void> => {
    if (working.current) {
      return;
    }
    working.current = true;
    setProblem('');
    try {
      const result = await loadBare(requestOf(useBare.getState().draft));
      setAnswer(result);
      if (result.success) {
        closeBare();
      }
    } catch (error) {
      setProblem(reasonOf(error));
    } finally {
      working.current = false;
    }
  };
  return (
    <Dialog
      open={open}
      onClose={onClose}
      title="Bare machine"
      wide
      actions={
        <>
          <Button onClick={onClose}>Cancel</Button>
          <Button variant="main" disabled={!usable || (draft.program === null && draft.text.trim() === '')} onClick={() => void load()}>
            Load
          </Button>
        </>
      }
    >
      <p className="help">
        Your program gets the whole computer: empty memory, no kernel, no interrupts, no page guard. The machine stops before the first instruction, and you
        step through it in the Code view. From a disk or from ROM it starts the way TernDOS does when the computer is switched on. TernDOS and its drive C are put aside and come back exactly as they are now.
      </p>
      <div className="bare-page">
        <Sources onChoose={(next) => change({ ...EMPTY, from: draft.from, ...next })} onProblem={setProblem} />
        <Program draft={draft} onChange={change} answer={answer} problem={problem} />
      </div>
    </Dialog>
  );
}

type Place = 'examples' | 'H:\\' | 'C:\\';

function Sources({ onChoose, onProblem }: { onChoose: (draft: Partial<Draft>) => void; onProblem: (text: string) => void }) {
  const [place, setPlace] = useState<Place>('examples');
  const [folder, setFolder] = useState('');
  const [samples, setSamples] = useState<BareSample[]>([]);
  const [files, setFiles] = useState<FileEntry[] | null>(null);
  const picker = useRef<HTMLInputElement>(null);

  useEffect(() => {
    api.get<BareSample[]>('/bare/samples').then(setSamples, (error: unknown) => onProblem(reasonOf(error)));
  }, []);
  useEffect(() => {
    if (place === 'examples') {
      return undefined;
    }
    let wanted = true;
    setFiles(null);
    listFiles(folder).then(
      (found) => wanted && setFiles(found.filter((entry) => entry.directory || isOpenable(entry.name))),
      (error: unknown) => {
        if (wanted) {
          setFiles([]);
          onProblem(reasonOf(error));
        }
      },
    );
    return () => {
      wanted = false;
    };
  }, [place, folder]);

  const openEntry = (entry: FileEntry): void => {
    if (entry.directory) {
      setFolder(entry.path);
    } else if (isProgram(entry.name)) {
      onChoose({ name: entry.name, program: { path: entry.path } });
    } else {
      readFile(entry.path).then(
        (file) => (file.text === null ? onProblem(`${entry.name} is not text.`) : onChoose({ name: entry.name, text: file.text })),
        (error: unknown) => onProblem(reasonOf(error)),
      );
    }
  };
  const openLocal = async (file: File): Promise<void> => {
    if (file.size > MOST_BYTES) {
      onProblem(`${file.name} is larger than 1 MB. That does not fit into this computer.`);
    } else if (isProgram(file.name)) {
      let bytes = '';
      for (const byte of new Uint8Array(await file.arrayBuffer())) {
        bytes += String.fromCharCode(byte);
      }
      onChoose({ name: file.name, program: { base64: btoa(bytes) } });
    } else {
      onChoose({ name: file.name, text: await file.text() });
    }
  };
  const above = folder.length > 3 ? folder.replace(/\\[^\\]*\\?$/, '') : null;
  return (
    <section className="bare-sources" aria-label="Where the program comes from">
      <Choice<Place>
        size="s"
        label="Source"
        value={place}
        onChange={(next) => {
          setPlace(next);
          setFolder(next === 'examples' ? '' : next);
        }}
        options={[
          { value: 'examples', label: 'Examples' },
          { value: 'H:\\', label: 'Drive H' },
          { value: 'C:\\', label: 'Drive C' },
        ]}
      />
      <ul>
        {place === 'examples'
          ? samples.map((sample) => (
              <li key={sample.name}>
                <button type="button" onClick={() => onChoose({ name: sample.name, text: sample.text })}>
                  <strong>{sample.name}</strong>
                  <span>{sample.title}</span>
                </button>
              </li>
            ))
          : [
              ...(above === null ? [] : [{ name: '..', path: above.length === 2 ? `${above}\\` : above, directory: true } as FileEntry]),
              ...(files ?? []),
            ].map((entry) => (
              <li key={entry.path}>
                <button type="button" onClick={() => openEntry(entry)}>
                  <strong>{entry.name}</strong>
                  <span>{entry.name === '..' ? 'Folder above' : entry.directory ? 'Folder' : isProgram(entry.name) ? 'Translated program' : 'Text'}</span>
                </button>
              </li>
            ))}
        {place !== 'examples' && files?.length === 0 && <li className="bare-none">No .ASM, .EXE or .TXT file here.</li>}
      </ul>
      <input
        ref={picker}
        type="file"
        accept=".asm,.exe,.txt"
        hidden
        onChange={(event) => {
          const file = event.target.files?.[0];
          event.target.value = '';
          if (file) {
            void openLocal(file);
          }
        }}
      />
      <Button size="s" onClick={() => picker.current?.click()}>
        File from this computer
      </Button>
    </section>
  );
}

const WAY: Record<BareStart, string> = {
  memory: 'It is in RAM already, and the processor stands before its first instruction.',
  disk: 'Reset, the BIOS tries the memory and loads the boot sector, the boot sector loads your program. A breakpoint in it saves the steps before.',
  rom: 'Your program takes the place of the BIOS. A few instructions at the reset address copy it to RAM and start it.',
};

interface ProgramProps {
  draft: Draft;
  onChange: (next: Partial<Draft>) => void;
  answer: BareResult | null;
  problem: string;
}

function Program({ draft, onChange, answer, problem }: ProgramProps) {
  const id = useId();
  const editor = useRef<HTMLTextAreaElement>(null);
  const showLine = (line: number): void => {
    const field = editor.current;
    if (field) {
      const [first, last] = rangeOfLine(field.value, line);
      field.focus();
      field.setSelectionRange(first, last);
      field.scrollTop = Math.max(0, line - 4) * parseFloat(getComputedStyle(field).lineHeight);
    }
  };
  return (
    <section className="bare-program" aria-label="Program">
      <div className="bare-fields">
        <label htmlFor={`${id}n`}>Name</label>
        <input id={`${id}n`} className="field field-s" value={draft.name} maxLength={60} spellCheck={false} disabled={draft.program !== null} onChange={(event) => onChange({ name: event.target.value })} />
        <label htmlFor={`${id}a`}>Load address</label>
        <input id={`${id}a`} className="field field-s" value={draft.address} placeholder="1000" spellCheck={false} data-tip={'Where the first tryte goes. SP starts here too, and the stack grows downwards.\nA line .org in the program comes first.'} onChange={(event) => onChange({ address: event.target.value })} />
        <label htmlFor={`${id}s`}>Start</label>
        <input id={`${id}s`} className="field field-s" value={draft.start} placeholder="_start" spellCheck={false} data-tip="A label or an address. Without a label _start it is the load address." onChange={(event) => onChange({ start: event.target.value })} />
        <span>Starts from</span>
        <Choice<BareStart>
          size="s"
          label="Starts from"
          value={draft.from}
          onChange={(from) => onChange({ from })}
          options={[
            { value: 'memory', label: 'Memory' },
            { value: 'disk', label: 'Disk' },
            { value: 'rom', label: 'ROM' },
          ]}
        />
        <p className="help bare-way">{WAY[draft.from]}</p>
      </div>
      {draft.program ? (
        <div className="bare-translated">
          <p>
            <strong>{draft.name}</strong> is already translated. {'path' in draft.program ? 'If its .SYM and source lie beside it, you see names and source lines.' : 'Without its .SYM file you see instructions, but no names.'}
          </p>
          <p>A program written for TernDOS asks the kernel for everything, and here is no kernel. It stops at its first INT.</p>
          <Button size="s" onClick={() => onChange({ ...EMPTY, from: draft.from })}>
            Write a program instead
          </Button>
        </div>
      ) : (
        <textarea
          ref={editor}
          aria-label="Assembly or numbers"
          className="field bare-text"
          spellCheck={false}
          wrap="off"
          value={draft.text}
          placeholder={'Assembly:\n\n_start:  MOV  A, 2\n         ADD  A, 3\n         HLT\n\nor the trytes themselves, as numbers like 42, 0t1T0 or 0z01M,\nwith an address where a new place begins:\n\n1000: 0t+0-+00000 5\n2000: 7 8 9'}
          onChange={(event) => onChange({ text: event.target.value })}
        />
      )}
      <div className="bare-messages" role="status">
        {problem && <p className="bare-error">{problem}</p>}
        {answer?.diagnostics.map((message, i) => (
          <p key={i} className={message.isError ? 'bare-error' : undefined}>
            {message.line > 0 && !draft.program ? (
              <button type="button" className="link" onClick={() => showLine(message.line)}>
                Line {message.line}
              </button>
            ) : null}{' '}
            {message.message}
          </p>
        ))}
      </div>
    </section>
  );
}
