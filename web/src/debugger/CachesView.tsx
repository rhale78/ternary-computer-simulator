import { step } from '../app/commands';
import { Button, Empty } from '../design';
import { connection } from '../net/client';
import { useBlocks } from '../net/stores';
import { isFast, useCalm } from './calm';
import { CacheMap } from './parts/CacheMap';
import './debugger.css';

/** The two small, fast memories between the CPU and RAM. */
export default function CachesView() {
  // Slow enough that a flash can be seen, and a miss read.
  useBlocks(['status', 'pipeline', 'caches', 'stats', 'os'], 5);
  const engine = useCalm((state) => state.status?.engine);
  const fast = useCalm((state) => isFast(state.status));
  const share = useCalm((state) => state.status?.circuitShare ?? 0, 1);
  if (engine === 'fast') {
    return (
      <div className="on-film view-page">
        <Empty title="Only the fast engine runs" action={<Button onClick={() => connection.send({ t: 'engine', mode: 'auto' })}>Compute the circuits too</Button>}>
          It counts hits and misses, but what lies in the caches is only known when the circuits are computed.
        </Empty>
      </div>
    );
  }
  return (
    <div className="on-film caches-view">
      <div className="view-tools">
        <Button size="s" onClick={() => step('cycle')} disabled={fast}>
          Step a cycle
        </Button>
        <ul className="legend" aria-label="Colours">
          <li>
            <i className="key-program" /> program
          </li>
          <li>
            <i className="key-kernel" /> kernel
          </li>
          <li>
            <i className="key-empty" /> empty
          </li>
          <li>
            <i className="key-hit" /> just found
          </li>
          <li>
            <i className="key-miss" /> just missed
          </li>
        </ul>
      </div>
      {fast && share < 0.99 && (
        <p className="caches-note">
          A sample. The circuits are computed in short stretches and begin each one with empty caches. Slow the clock down or pause and step to watch them fill.
        </p>
      )}
      <div className="caches">
        <CacheMap cache={0} />
        <CacheMap cache={1} />
      </div>
    </div>
  );
}
