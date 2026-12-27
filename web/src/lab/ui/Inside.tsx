import { useEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react';
import { ArrowsOutSimpleIcon } from '@phosphor-icons/react/dist/csr/ArrowsOutSimple';
import { useSettings } from '../../app/settings';
import { Button, Dialog, fitted, held, resized, ScrollBars, turned, ZoomKeys, zoomed, type Box, type ScrollPane } from '../../design';
import { RectBatch, TextBatch } from '../../explorer/draw/batch';
import { DotBatch } from '../../explorer/draw/dots';
import { CODE_FONT, LEVELS, MASK_DEEP, SILK, SILK_DIM, UI_FONT } from '../../explorer/draw/palette';
import type { Look } from '../../explorer/draw/renderer';
import { drawSchematic, type Drawer } from '../../explorer/draw/schematic';
import { leafOutline } from '../../explorer/layout/outline';
import { DEFAULT_FILTERS } from '../../explorer/scene/filters';
import { Kit } from '../../explorer/scene/library';
import { Part as Cell } from '../../explorer/scene/part';
import { Schematic } from '../../explorer/scene/schematic';
import { cells } from '../../net/api';
import type { CellDto, TransistorDto } from '../../net/protocol';
import type { Part } from '../model/circuit';
import { inside } from '../sim/transistors';
import { AnalogDialog, hasVoltages } from './Analog';
import type { Bench } from '../work/bench';

/** The transistors of the selected gate with the levels it has on the bench. */
export function Inside({ bench, part }: { bench: Bench; part: Part }) {
  const [drawing, setDrawing] = useState<TransistorDto | null>(null);
  const [failed, setFailed] = useState(false);
  const [large, setLarge] = useState(false);
  const [analog, setAnalog] = useState(false);
  const cell = bench.library.cell(part.type)!;
  useEffect(() => {
    let current = true;
    setFailed(false);
    cells.transistors(part.type).then(
      (answer) => current && setDrawing(answer),
      () => current && setFailed(true),
    );
    return () => {
      current = false;
    };
  }, [part.type]);
  const fets = useFets(bench, part, drawing);

  if (failed) {
    return <p className="help">The server did not send the transistors of this part.</p>;
  }
  if (!drawing || !fets || drawing.cell !== part.type) {
    return <p className="help">Fetching the transistors</p>;
  }
  const on = drawing.devices.filter((device) => fets[drawing.nodes.length + device.id] === 1).length;
  const words = `${on} of ${drawing.devices.length} transistors conduct now.`;
  return (
    <section className="lab-inside">
      <div className="lab-inside-head">
        <h4>Look inside</h4>
        <Button size="s" icon={<ArrowsOutSimpleIcon size={14} />} onClick={() => setLarge(true)}>
          Enlarge
        </Button>
      </div>
      <Picture cell={cell} drawing={drawing} fets={fets} words={words} />
      <p className="help">{words}</p>
      {hasVoltages(drawing) && (
        <Button size="s" onClick={() => setAnalog(true)} tip="How the voltages move while an input changes">
          Voltages over time
        </Button>
      )}
      {analog && <AnalogDialog cell={cell} title={bench.library.title(part.type)} pins={pinsOf(drawing, fets)} onClose={() => setAnalog(false)} />}
      <Dialog open={large} onClose={() => setLarge(false)} title={`${bench.library.title(part.type)}, made of transistors`} wide>
        <Picture cell={cell} drawing={drawing} fets={fets} words={words} moves />
        <p className="help">
          {words} A filled bar is a channel that conducts, a broken one is closed. The circle marks P devices, a thick gate plate means that the gate has to be two levels away.
        </p>
      </Dialog>
    </section>
  );
}

/** The levels at the inputs, as they are drawn. */
const pinsOf = (drawing: TransistorDto, fets: Uint8Array): Record<string, number> => Object.fromEntries(drawing.nodes.filter((node) => node.kind === 'input').map((node) => [node.name, fets[node.id]!]));

/** Follows the levels on the bench. Flip-flops need the state before to know what their loops hold. */
function useFets(bench: Bench, part: Part, drawing: TransistorDto | null): Uint8Array | null {
  const before = useRef<{ drawing: TransistorDto; fets: Uint8Array } | null>(null);
  const { version } = bench;
  return useMemo(() => {
    if (!drawing) {
      return null;
    }
    const pins = Object.fromEntries(bench.library.shape(part).pins.map((pin) => [pin.name, bench.sim.level({ part: part.id, pin: pin.name })]));
    const holds = bench.sim.memory(part.id);
    const last = before.current?.drawing === drawing ? before.current.fets : null;
    let fets = inside(drawing, pins, holds, last);
    const wrong = ['master', 'Q'].some((name) => {
      const node = drawing.nodes.find((other) => other.name === name);
      return holds !== null && node !== undefined && fets[node.id] !== (name === 'Q' ? holds.slave : holds.master);
    });
    if (wrong) {
      // The bench moved on by more than one step since the last picture, or was started again.
      fets = inside(drawing, pins, holds, null);
    }
    before.current = { drawing, fets };
    return fets;
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [bench, part, drawing, version]);
}

const FONTS: [string, string, string] = [UI_FONT, UI_FONT, CODE_FONT];

/** How much larger than the whole gate the picture gets. */
const MOST = 8;

/** The explorer's drawing of a cell on a canvas of its own. In the dialog it can be zoomed and moved. */
export function Picture({ cell, drawing, fets, words, moves = false }: { cell: CellDto; drawing: TransistorDto; fets: Uint8Array; words: string; moves?: boolean }) {
  const wheel = useSettings((settings) => settings.wheel);
  const wheelDoes = useRef(wheel);
  wheelDoes.current = wheel;
  // The part of the picture that is seen, in units of the drawing.
  const camera = useMemo(() => {
    const sheet = { width: drawing.width + 8, height: drawing.height + 6 };
    return { sheet, pane: sheet, view: fitted(sheet, sheet), watchers: new Set<() => void>() };
  }, [drawing]);
  const look = (view: Box): void => {
    camera.view = view;
    camera.watchers.forEach((moved) => moved());
    paint.current();
  };
  const middle = (): { x: number; y: number } => ({ x: camera.view.x + camera.view.width / 2, y: camera.view.y + camera.view.height / 2 });
  const zoom = (factor: number, at = middle()): void => look(zoomed(camera.view, factor, at, camera.pane, camera.sheet, MOST));
  const move = (x: number, y: number): void => look(held({ ...camera.view, x, y }, camera.sheet));
  const latest = useRef({ zoom, move });
  latest.current = { zoom, move };
  const pane = useMemo<ScrollPane>(
    () => ({
      seen: () => camera.view,
      all: () => ({ x: 0, y: 0, ...camera.sheet }),
      to: (x, y) => latest.current.move(x, y),
      watch: (moved) => {
        camera.watchers.add(moved);
        return () => camera.watchers.delete(moved);
      },
    }),
    [camera],
  );
  const canvas = useRef<HTMLCanvasElement>(null);
  const shown = useMemo(() => {
    const kit = new Kit(cell, leafOutline(cell));
    kit.schematic = new Schematic(drawing, kit.outline);
    return new Cell(null, 0, kit, null);
  }, [cell, drawing]);
  const paint = useRef<() => void>(() => undefined);

  useEffect(() => {
    const element = canvas.current!;
    const ctx = element.getContext('2d', { alpha: false })!;
    const rects = new RectBatch();
    const texts = new TextBatch();
    const dots = new DotBatch();
    const levels = LEVELS.map((color) => rects.slot(color));
    const reduced = matchMedia('(prefers-reduced-motion: reduce)').matches;
    const look: Look = { filters: DEFAULT_FILTERS, now: 0, pace: 1, reduced, hover: null, selection: null, critical: null };
    const drawer: Drawer = { ctx, rects, texts, dots, levels, silk: rects.slot(SILK), dim: rects.slot(SILK_DIM), look, objects: 0, alive: false };
    let frame = 0;
    const draw = (): void => {
      frame = 0;
      const { clientWidth: w, clientHeight: h } = element;
      if (w === 0 || h === 0) {
        return;
      }
      const dpr = devicePixelRatio;
      if (element.width !== Math.round(w * dpr) || element.height !== Math.round(h * dpr)) {
        element.width = Math.round(w * dpr);
        element.height = Math.round(h * dpr);
      }
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      ctx.fillStyle = MASK_DEEP;
      ctx.fillRect(0, 0, w, h);
      rects.begin(0, 0, w, h, dpr);
      dots.begin(w, h);
      look.now = performance.now();
      drawer.alive = false;
      const schematic = shown.kit.schematic!;
      if (camera.pane.width !== w || camera.pane.height !== h) {
        camera.view = resized(camera.view, camera.pane, { width: w, height: h }, camera.sheet);
        camera.pane = { width: w, height: h };
        camera.watchers.forEach((moved) => moved());
      }
      // The whole drawing fills the picture; what the explorer adds around it leads to the border of the gate.
      const k = w / camera.view.width;
      const x = (4 - schematic.ox - camera.view.x) * k;
      const y = (3 - schematic.oy - camera.view.y) * k;
      drawSchematic(drawer, { part: shown, x, y, w: schematic.w * k, h: schematic.h * k, k, alpha: 1, depth: 0 });
      rects.flush(ctx);
      dots.flush(ctx);
      texts.flush(ctx, FONTS);
      if (drawer.alive) {
        ask();
      }
    };
    const ask = (): void => {
      if (frame === 0) {
        frame = requestAnimationFrame(draw);
      }
    };
    paint.current = ask;
    const observer = new ResizeObserver(ask);
    observer.observe(element);
    return () => {
      observer.disconnect();
      cancelAnimationFrame(frame);
    };
  }, [shown, camera]);

  useEffect(() => {
    const element = canvas.current!;
    if (!moves) {
      return undefined;
    }
    const turn = (event: WheelEvent): void => {
      event.preventDefault();
      const box = element.getBoundingClientRect();
      const { view } = camera;
      const units = view.width / box.width;
      const way = turned(event, wheelDoes.current, box.height);
      if ('zoom' in way) {
        latest.current.zoom(Math.exp(way.zoom), { x: view.x + (event.clientX - box.left) * units, y: view.y + (event.clientY - box.top) * units });
      } else {
        latest.current.move(view.x + way.x * units, view.y + way.y * units);
      }
    };
    element.addEventListener('wheel', turn, { passive: false });
    return () => element.removeEventListener('wheel', turn);
  }, [camera, moves]);

  useEffect(() => {
    shown.setFets(fets, performance.now());
    paint.current();
  }, [shown, fets]);

  if (!moves) {
    return <canvas ref={canvas} className="lab-inside-picture" style={{ aspectRatio: `${camera.sheet.width} / ${camera.sheet.height}` }} role="img" aria-label={words} />;
  }
  const press = (event: KeyboardEvent): void => {
    const { x, y, width, height } = camera.view;
    const actions: Record<string, () => void> = {
      ArrowLeft: () => move(x - width / 8, y),
      ArrowRight: () => move(x + width / 8, y),
      ArrowUp: () => move(x, y - height / 8),
      ArrowDown: () => move(x, y + height / 8),
      '+': () => zoom(1.25),
      '=': () => zoom(1.25),
      '-': () => zoom(0.8),
      '0': () => look(fitted(camera.pane, camera.sheet)),
    };
    const action = event.ctrlKey || event.metaKey || event.altKey ? undefined : actions[event.key];
    if (action) {
      event.preventDefault();
      action();
    }
  };
  return (
    <div className="lab-inside-pane on-board">
      <canvas
        ref={canvas}
        className="lab-inside-picture"
        role="img"
        tabIndex={0}
        aria-label={`${words} Plus and minus change the size, the arrow keys move the picture.`}
        onKeyDown={press}
        onPointerDown={(event) => event.button === 0 && event.currentTarget.setPointerCapture(event.pointerId)}
        onPointerMove={(event) => {
          if (event.currentTarget.hasPointerCapture(event.pointerId)) {
            const units = camera.view.width / camera.pane.width;
            move(camera.view.x - event.movementX * units, camera.view.y - event.movementY * units);
          }
        }}
      />
      <ScrollBars pane={pane} label="Transistors" />
      <ZoomKeys onZoom={zoom} onWhole={() => look(fitted(camera.pane, camera.sheet))} whole="The whole gate" />
    </div>
  );
}
