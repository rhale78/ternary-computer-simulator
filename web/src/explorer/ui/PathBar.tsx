import { CaretRightIcon } from '@phosphor-icons/react/dist/csr/CaretRight';
import type { Part } from '../scene/part';
import type { Stage } from '../scene/stage';

/** Where the camera is, from the board down. Every step is a way back up. */
export function PathBar({ stage, at, sheet, onSheet }: { stage: Stage; at: Part | null; sheet: boolean; onSheet: (sheet: boolean) => void }) {
  const steps: Part[] = [];
  for (let part = at; part; part = part.parent) {
    steps.unshift(part);
  }
  return (
    <nav className="path-bar" aria-label="Place in the circuit">
      <ol>
        {steps.map((part, i) => (
          <li key={part.path}>
            {i > 0 && <CaretRightIcon size={10} weight="bold" aria-hidden />}
            <button
              type="button"
              aria-current={i === steps.length - 1 ? 'location' : undefined}
              data-tip={part.kit.cell.title}
              onClick={() => (part.parent ? stage.flyTo(part, true) : stage.home())}
            >
              {part.label}
            </button>
          </li>
        ))}
      </ol>
      {at?.parent && at.kit.cell.title.toLowerCase() !== at.label && <span className="path-title">{at.kit.cell.title}</span>}
      {at?.parent && at.kit.hasViews && (
        <span className="path-kind" role="radiogroup" aria-label="Drawing of this part">
          {[false, true].map((blocks) => (
            <button key={String(blocks)} type="button" role="radio" aria-checked={(at.kit.blocks !== null) === blocks} onClick={() => (at.kit.blocks !== null) !== blocks && stage.turn(at)}>
              {blocks ? 'Blocks' : 'Circuit'}
            </button>
          ))}
        </span>
      )}
      {!at?.parent && (
        <span className="path-kind" role="radiogroup" aria-label="Drawing of the board">
          {[false, true].map((kind) => (
            <button key={String(kind)} type="button" role="radio" aria-checked={sheet === kind} onClick={() => onSheet(kind)}>
              {kind ? 'Schematic' : 'Board'}
            </button>
          ))}
        </span>
      )}
    </nav>
  );
}
