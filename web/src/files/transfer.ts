import { useNavigation } from '../app/navigation';
import { toast } from '../design';
import { api, ApiError } from '../net/api';
import { ask } from '../net/ask';
import { connection } from '../net/client';
import type { FileContent, FileEntry, FileForm } from '../net/protocol';
import { useMachine } from '../net/stores';
import { commandFor, keptAs } from './model/paths';

const MOST_BYTES = 4 * 1024 * 1024;
const at = (path: string, form?: FileForm): string => `?path=${encodeURIComponent(path)}${form ? `&form=${form}` : ''}`;

export const listFiles = (path: string): Promise<FileEntry[]> => api.get<FileEntry[]>(`/files${at(path)}`);
export const readFile = (path: string): Promise<FileContent> => api.get<FileContent>(`/file${at(path)}`);
export const writeText = (path: string, text: string): Promise<void> => api.put<void>(`/file${at(path)}`, { text });
export const makeFolder = (path: string): Promise<void> => api.post<void>(`/folder${at(path)}`);
export const deleteFile = (path: string): Promise<void> => api.delete<void>(`/file${at(path)}`);
const downloadUrl = (path: string, form?: FileForm): string => `/api/file${at(path, form)}&download=1`;

export const complain = (error: unknown, what: string): void =>
  toast({ text: error instanceof ApiError ? error.message : `${what} Is the server running?`, level: 'error' });

async function answered(response: Response): Promise<Response> {
  if (!response.ok) {
    const problem = (await response.json().catch(() => null)) as { error?: string } | null;
    throw new ApiError(response.status, problem?.error ?? `The server answered ${response.status}.`);
  }
  return response;
}

const putBytes = async (url: string, bytes: Blob): Promise<Response> =>
  answered(await ask(url, { method: 'PUT', headers: { 'Content-Type': 'application/octet-stream' }, body: bytes }));

export async function writeBytes(path: string, bytes: Blob, form?: FileForm): Promise<void> {
  if (bytes.size > MOST_BYTES) {
    throw new ApiError(413, `${path} is larger than 4 MB. That does not fit.`);
  }
  await putBytes(`/api/file${at(path, form)}`, bytes);
}

export const DRIVE_URL = '/api/drive';

/** Answers with the name of the file that has the drive from before. */
export const restoreDrive = async (image: Blob): Promise<{ kept: string }> => (await putBytes(DRIVE_URL, image)).json() as Promise<{ kept: string }>;

/** A file for the real computer, and its name there. */
export async function fetchFile(entry: Pick<FileEntry, 'name' | 'path'>, form?: FileForm): Promise<{ name: string; content: Blob }> {
  const response = await answered(await ask(downloadUrl(entry.path, form)));
  return { name: keptAs(entry.name, response.headers.get('X-File-Form')), content: await response.blob() };
}

/** Not a plain link, because the server can refuse a form, and a link could not tell why. */
export async function download(entry: FileEntry, form?: FileForm): Promise<void> {
  const { name, content } = await fetchFile(entry, form);
  keepAsFile(name, content);
}

/** Hands something to the browser as a download. */
export function keepAsFile(name: string, content: Blob): void {
  const url = URL.createObjectURL(content);
  const link = document.createElement('a');
  link.href = url;
  link.download = name;
  link.click();
  window.setTimeout(() => URL.revokeObjectURL(url), 60_000);
}

/** Shows the screen and types the command, as a person would. */
export function runProgram(entry: FileEntry): void {
  const command = commandFor(entry);
  const { os, status } = useMachine.getState();
  const front = os?.processes.find((process) => process.pid === os.consoles.find((console) => console.visible)?.foreground);
  if (!command) {
    return;
  }
  const { setSection, show } = useNavigation.getState();
  if (!status?.powered) {
    toast({ text: 'The machine is switched off. Switch it on and wait for the prompt.', level: 'warning' });
    return;
  }
  setSection('computer');
  show('screen');
  if (front && front.name !== 'COMMAND') {
    toast({ text: `${front.name} is running on the screen. End it with Ctrl+C, or press Alt+F2 for another screen, and try again.`, level: 'warning' });
    return;
  }
  if (!status.running) {
    connection.send({ t: 'run' });
  }
  connection.send({ t: 'text', text: `${command}\n` });
}
