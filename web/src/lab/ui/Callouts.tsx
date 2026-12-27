import { useEffect, useRef, useState } from 'react';
import { WarningIcon } from '@phosphor-icons/react/dist/csr/Warning';
import { classes } from '../../design';
import type { Stage } from '../draw/stage';
import { JOINT, partOf } from '../model/circuit';
import { boxOf, overlaps, pinPoint, type Box, type Spot } from '../model/geometry';
import type { Problem } from '../sim/problems';
import type { Bench } from '../work/bench';

const MOST = 6;

/** Says beside a faulty place what is wrong there. */
export function Callouts({ bench, stage }: { bench: Bench; stage: Stage }) {
  const [open, setOpen] = useState<string | null>(null);
  const nodes = useRef(new Map<string, HTMLElement>());
  const problems = bench.problems.filter((problem) => problem.weight === 'fault').slice(0, MOST);
  const shown = useRef(problems);
  shown.current = problems;

  useEffect(() => {
    const place = (): void => {
      const taken: Box[] = [];
      for (const problem of shown.current) {
        const node = nodes.current.get(problem.key);
        const spot = node && spotOf(bench, problem);
        if (!node || !spot) {
          node?.style.setProperty('visibility', 'hidden');
          continue;
        }
        const at = freeSide(bench, stage, spot, node.offsetWidth, node.offsetHeight, taken);
        taken.push(at);
        const { width, height } = stage.camera;
        const outside = at.x > width || at.y > height || at.x + at.w < 0 || at.y + at.h < 0;
        node.style.visibility = outside || bench.preview ? 'hidden' : 'visible';
        node.style.transform = `translate(${Math.round(at.x)}px, ${Math.round(at.y)}px)`;
      }
    };
    stage.onFrame = place;
    place();
    return () => {
      stage.onFrame = () => undefined;
    };
  }, [bench, stage]);
  useEffect(() => {
    stage.onFrame();
  });

  return (
    <div className="lab-callouts" role="status" aria-live="polite">
      {problems.map((problem) => (
        <button
          key={problem.key}
          type="button"
          ref={(node) => {
            if (node) {
              nodes.current.set(problem.key, node);
            } else {
              nodes.current.delete(problem.key);
            }
          }}
          className={classes('lab-callout', 'on-film', (problems.length === 1 || open === problem.key) && 'lab-callout-open')}
          aria-expanded={problems.length === 1 || open === problem.key}
          onClick={() => {
            setOpen(open === problem.key ? null : problem.key);
            bench.select([], bench.sim.netlist.nets[problem.net]?.wires ?? []);
          }}
        >
          <strong>
            <WarningIcon size={14} weight="fill" aria-hidden />
            {problem.title}
          </strong>
          <span>{problem.text}</span>
        </button>
      ))}
    </div>
  );
}

/** The pin concerned, or the middle of the longest piece of the wire. */
function spotOf(bench: Bench, problem: Problem): Spot | null {
  const { circuit, library, sim } = bench;
  if (problem.at) {
    const part = partOf(circuit, problem.at.part);
    return part ? pinPoint(library, part, problem.at.pin) : null;
  }
  let best: { long: number; spot: Spot } | null = null;
  const wires = new Set(sim.netlist.nets[problem.net]?.wires ?? []);
  for (const wire of circuit.wires) {
    for (let i = 2; wires.has(wire.id) && i < wire.points.length; i += 2) {
      const [x1, y1, x2, y2] = wire.points.slice(i - 2, i + 2) as [number, number, number, number];
      const long = Math.abs(x2 - x1) + Math.abs(y2 - y1);
      if (long > (best?.long ?? -1)) {
        best = { long, spot: { x: (x1 + x2) / 2, y: (y1 + y2) / 2 } };
      }
    }
  }
  return best?.spot ?? null;
}

/** Puts the note where it covers the fewest parts and other notes. */
function freeSide(bench: Bench, stage: Stage, spot: Spot, w: number, h: number, taken: readonly Box[]): Box {
  const at = stage.toScreen(spot);
  const parts = bench.shown.parts.map((part) => {
    const box = boxOf(bench.library, part);
    const corner = stage.toScreen(box);
    // Below a part stands its name.
    return { x: corner.x, y: corner.y, w: box.w * stage.camera.view.scale, h: box.h * stage.camera.view.scale + (part.type === JOINT ? 0 : 18) };
  });
  let best: { box: Box; price: number } | null = null;
  const sides: [number, number][] = [14, 34, 64, 104, 154].flatMap((far): [number, number][] => [
    [-w / 2, far],
    [-w / 2, -h - far],
    [far, 14],
    [-w - far, 14],
    [far, -h - 14],
    [-w - far, -h - 14],
  ]);
  sides.forEach(([dx, dy], i) => {
    const box = { x: at.x + dx, y: at.y + dy, w, h };
    const over = parts.filter((part) => overlaps(part, box)).length + 4 * taken.filter((other) => overlaps(other, box)).length;
    const outside = box.x < 0 || box.y < 0 || box.x + w > stage.camera.width || box.y + h > stage.camera.height ? 1.5 : 0;
    const price = over + outside + i * 0.02;
    if (price < (best?.price ?? Infinity)) {
      best = { box, price };
    }
  });
  return best!.box;
}
