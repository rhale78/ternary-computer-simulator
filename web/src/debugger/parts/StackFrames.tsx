import { useNavigation } from '../../app/navigation';
import { Button, Empty } from '../../design';
import { api } from '../../net/api';
import type { StackFrame } from '../../net/protocol';
import { useAtStops } from './useAtStops';

/** Who called whom, the present function on top. */
export function StackFrames({ onMemory }: { onMemory: (address: number) => void }) {
  const frames = useAtStops(() => api.get<StackFrame[]>('/stack'), 'stack');
  if (!frames || frames.length === 0) {
    return <Empty title="No calls">When a function calls another one, both stand here, the newest on top.</Empty>;
  }
  return (
    <ol className="frames">
      {frames.map((frame, i) => (
        <li key={`${i}-${frame.framePointer}`} className={i === 0 ? 'frame-now' : undefined}>
          <button type="button" className="frame-name code" onClick={() => useNavigation.getState().showCode(i === 0 ? null : frame.address)}>
            {frame.function}({frame.arguments.join(', ')})
          </button>
          <span className="frame-place">
            {i === 0 ? 'runs now' : 'waits for the one above'}
            {frame.file && `, ${frame.file} line ${frame.line}`}
          </span>
          {frame.framePointer !== 0 && (
            <Button size="s" variant="quiet" onClick={() => onMemory(frame.framePointer)} tip="Its variables lie below this address, its arguments above">
              {frame.framePointer}
            </Button>
          )}
        </li>
      ))}
    </ol>
  );
}
