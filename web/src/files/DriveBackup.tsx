import { useRef, useState } from 'react';
import { ClockCounterClockwiseIcon } from '@phosphor-icons/react/dist/csr/ClockCounterClockwise';
import { DownloadSimpleIcon } from '@phosphor-icons/react/dist/csr/DownloadSimple';
import { Button, Dialog, toast } from '../design';
import { complain, DRIVE_URL, restoreDrive } from './transfer';

/** Drive C as one file: out of the simulator, and back into it. */
export function DriveBackup() {
  const picker = useRef<HTMLInputElement>(null);
  const [file, setFile] = useState<File | null>(null);
  const [busy, setBusy] = useState(false);
  const restore = async (): Promise<void> => {
    if (!file) {
      return;
    }
    setBusy(true);
    try {
      const { kept } = await restoreDrive(file);
      toast(`Drive C is restored. The drive from before is ${kept} in the folder data/backups.`);
    } catch (error) {
      complain(error, 'Drive C could not be restored.');
    }
    setBusy(false);
    setFile(null);
  };
  return (
    <>
      <a className="key key-plain key-s" href={DRIVE_URL} download title="Everything on drive C as one file">
        <DownloadSimpleIcon size={14} /> Back up
      </a>
      <Button size="s" icon={<ClockCounterClockwiseIcon size={14} />} onClick={() => picker.current?.click()} tip="Puts a backup in the place of drive C">
        Restore
      </Button>
      <input
        ref={picker}
        type="file"
        accept=".tfs"
        hidden
        onChange={(event) => {
          setFile(event.target.files?.[0] ?? null);
          event.target.value = '';
        }}
      />
      <Dialog
        open={file !== null}
        onClose={() => setFile(null)}
        title="Restore drive C?"
        actions={
          <Button variant="danger" disabled={busy} onClick={() => void restore()} autoFocus>
            Restore
          </Button>
        }
      >
        <p>
          Everything on drive C is replaced by <span className="code">{file?.name}</span>, and the computer starts again. Programs that run now lose what they have not saved.
        </p>
        <p>The drive as it is now is kept in the folder data/backups, where the last three stay.</p>
      </Dialog>
    </>
  );
}
