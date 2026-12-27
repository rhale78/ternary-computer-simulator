import { useState } from 'react';
import { TrashIcon } from '@phosphor-icons/react/dist/csr/Trash';
import { UploadSimpleIcon } from '@phosphor-icons/react/dist/csr/UploadSimple';
import { Button, Dialog, IconButton } from '../../design';
import { EXAMPLES } from '../work/examples';
import { openExample, openSaved, openText, removeSaved, useSession } from '../work/session';
import { askForFile } from './files';

export function OpenDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const saved = useSession((state) => state.saved);
  const [asking, setAsking] = useState<string | null>(null);
  return (
    <Dialog
      open={open}
      onClose={() => {
        setAsking(null);
        onClose();
      }}
      title="Open a circuit"
      wide
      actions={
        <Button
          icon={<UploadSimpleIcon size={16} />}
          onClick={() =>
            askForFile((text) => {
              onClose();
              void openText(text);
            })
          }
        >
          Import a file
        </Button>
      }
    >
      <div className="lab-open">
        <section>
          <h3>Your circuits</h3>
          {saved.length === 0 && <p className="help">Whatever you build is saved here by itself.</p>}
          <ul>
            {saved.map((entry) => (
              <li key={entry.name}>
                {asking === entry.name ? (
                  <div className="lab-ask">
                    <span>Delete {entry.name}?</span>
                    <Button
                      size="s"
                      variant="danger"
                      onClick={() => {
                        setAsking(null);
                        void removeSaved(entry.name);
                      }}
                    >
                      Delete
                    </Button>
                    <Button size="s" onClick={() => setAsking(null)}>
                      Keep
                    </Button>
                  </div>
                ) : (
                  <>
                    <button
                      type="button"
                      className="lab-entry"
                      onClick={() => {
                        onClose();
                        void openSaved(entry);
                      }}
                    >
                      <strong>{entry.name}</strong>
                      <span>{when(entry.saved)}</span>
                    </button>
                    <IconButton size="s" label={`Delete ${entry.name}`} icon={<TrashIcon size={14} />} onClick={() => setAsking(entry.name)} />
                  </>
                )}
              </li>
            ))}
          </ul>
        </section>
        <section>
          <h3>Examples</h3>
          <ul>
            {EXAMPLES.map((example) => (
              <li key={example.id}>
                <button
                  type="button"
                  className="lab-entry"
                  onClick={() => {
                    onClose();
                    void openExample(example);
                  }}
                >
                  <strong>{example.title}</strong>
                  <span>{example.about}</span>
                </button>
              </li>
            ))}
          </ul>
        </section>
      </div>
    </Dialog>
  );
}

function when(saved: string): string {
  const date = new Date(saved);
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' });
}
