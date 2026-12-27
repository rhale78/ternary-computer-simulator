import { useState } from 'react';
import { CaretLeftIcon } from '@phosphor-icons/react/dist/csr/CaretLeft';
import { CaretRightIcon } from '@phosphor-icons/react/dist/csr/CaretRight';
import { formatHz, IconButton } from '../../design';
import type { DesignDto } from '../../net/protocol';
import type { Stage } from '../scene/stage';
import { show } from './Inspector';

/** Walks along the gates that decide how fast the clock may be. */
export function SlowestPath({ design, stage }: { design: DesignDto; stage: Stage }) {
  const [step, setStep] = useState(-1);
  const { criticalPath: path, maxHz, depth } = design;
  if (path.length === 0) {
    return <p className="circuit-line">This design has no timing report.</p>;
  }
  const visit = (next: number): void => {
    setStep(next);
    void show(stage, path[next]!);
  };
  return (
    <div className="circuit-line">
      <span>
        <strong>Slowest path</strong>: {depth} gates one after the other take {Math.round(1e9 / maxHz)} ns, so the clock can run at {formatHz(maxHz)} at most.
      </span>
      <span className="circuit-steps">
        <IconButton size="s" label="Part before" icon={<CaretLeftIcon size={12} />} disabled={step <= 0} onClick={() => visit(step - 1)} />
        <span>{step < 0 ? `${path.length} parts` : `${step + 1} of ${path.length}`}</span>
        <IconButton size="s" label="Next part" icon={<CaretRightIcon size={12} />} disabled={step >= path.length - 1} onClick={() => visit(step + 1)} />
      </span>
    </div>
  );
}
