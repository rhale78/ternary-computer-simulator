import { Button } from '../design';
import { complain, keepAsFile } from '../files/transfer';
import { useArrival, useDriveState } from './arrival';
import { wholeDrive } from './drive';
import { asides, forgetAsides } from './keep';

async function takeHome(): Promise<void> {
  for (const { at, disk, written } of await asides()) {
    const plain = new Uint8Array(await new Response(new Blob([new Uint8Array(disk)]).stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer());
    keepAsFile(`drive-c-${at.slice(0, 10)}.tfs`, new Blob([wholeDrive(plain, written)]));
  }
}

async function forget(): Promise<void> {
  await forgetAsides();
  useDriveState.setState({ asides: 0 });
}

/** Says what the page is waiting for while the machine is on its way, why when it does not come, and what is wrong with saving as long as it is wrong. */
export function ArrivalBand() {
  const arrival = useArrival();
  const { unsaved, asides: aside } = useDriveState();
  if (arrival?.failed) {
    return (
      <div className="lost on-film" role="alert">
        <strong>The machine could not be started.</strong>
        <span>{arrival.text} Load the page again. If that does not help: it needs a browser from the last two years.</span>
      </div>
    );
  }
  if (arrival) {
    return (
      <div className="arrival on-film" role="status">
        <progress value={arrival.done} max={1} aria-label={arrival.text} />
        <span>{arrival.text}. The whole computer runs in this page, so the first visit loads about 11 MB.</span>
      </div>
    );
  }
  return (
    <>
      {unsaved && (
        <div className="lost on-film" role="alert">
          <strong>Your files are not saved.</strong>
          <span>{unsaved}</span>
        </div>
      )}
      {aside > 0 && (
        <div className="lost on-film" role="status">
          <strong>Your files from before did not fit onto the new drive C.</strong>
          <span>They are kept as a drive of their own. TernarySim on your own computer can use that file.</span>
          <Button size="s" onClick={() => void takeHome().catch((error: unknown) => complain(error, 'The drive could not be read.'))}>
            Download the old drive
          </Button>
          <Button size="s" onClick={() => void forget().catch((error: unknown) => complain(error, 'It could not be deleted.'))}>
            I have it, delete it here
          </Button>
        </div>
      )}
    </>
  );
}
