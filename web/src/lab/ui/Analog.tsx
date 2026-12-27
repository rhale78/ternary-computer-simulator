import { useEffect, useMemo, useRef, useState, type PointerEvent } from 'react';
import { createPortal } from 'react-dom';
import { PauseIcon } from '@phosphor-icons/react/dist/csr/Pause';
import { PlayIcon } from '@phosphor-icons/react/dist/csr/Play';
import { Button, Choice, Dialog, Select, Slider } from '../../design';
import { cells } from '../../net/api';
import type { CellDto, TransistorDto } from '../../net/protocol';
import { changesOf, momentAt, simulate, type Trace } from '../sim/analog';
import { Picture } from './Inside';
import '../lab.css';

const LEVEL_NAMES = ['-', '0', '+'];
const RAMPS = [
  { value: 50, label: '0.05 ns' },
  { value: 200, label: '0.2 ns' },
  { value: 1000, label: '1 ns' },
  { value: 4000, label: '4 ns' },
];
const READERS = [
  { value: 1, label: '1 gate' },
  { value: 4, label: '4 gates' },
  { value: 16, label: '16 gates' },
];
/** Seconds that the whole picture takes when it is played. */
const SECONDS = 8;

const volts = (value: number): string => (Math.abs(value) < 0.05 ? '0 V' : `${value < 0 ? '−' : '+'}${Math.abs(value).toFixed(1)} V`);
const time = (ps: number): string => (ps < 1000 ? `${Math.round(ps)} ps`.replace('-', '−') : `${(ps / 1000).toFixed(2)} ns`);
const heat = (fj: number): string => (fj < 1000 ? `${Math.round(fj)} fJ` : `${(fj / 1000).toFixed(1)} pJ`);

/** Whether the voltages of this cell can be worked out: gates that always drive their output, without memory. */
export const hasVoltages = (drawing: TransistorDto): boolean => {
  const output = drawing.nodes.find((node) => node.kind === 'output');
  return output !== undefined && drawing.states.length > 0 && drawing.states.every((state) => state.levels[output.id]! <= 2);
};

/** The voltages of one gate while an input changes. */
export function AnalogDialog({ cell, title, pins, onClose }: { cell: CellDto; title: string; pins?: Readonly<Record<string, number>>; onClose: () => void }) {
  const [drawing, setDrawing] = useState<TransistorDto | null>(null);
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    let current = true;
    cells.transistors(cell.name).then(
      (answer) => current && setDrawing(answer),
      () => current && setFailed(true),
    );
    return () => {
      current = false;
    };
  }, [cell.name]);
  // Beside the page, not inside the panel that opens it, whose styles are not meant for this drawing.
  return createPortal(
    <Dialog open onClose={onClose} title={`${title}: voltages over time`} wide>
      {failed ? <p className="help">The server did not send the transistors of this part.</p> : drawing ? hasVoltages(drawing) ? <Analog cell={cell} drawing={drawing} pins={pins} /> : <p className="help">Only for gates that always drive their output.</p> : <p className="help">Fetching the transistors</p>}
    </Dialog>,
    document.body,
  );
}

function Analog({ cell, drawing, pins }: { cell: CellDto; drawing: TransistorDto; pins?: Readonly<Record<string, number>> | undefined }) {
  const inputs = drawing.nodes.filter((node) => node.kind === 'input');
  const output = drawing.nodes.find((node) => node.kind === 'output')!;
  const binary = useMemo(() => cell.ports.filter((port) => port.direction === 'in' && port.binary).map((port) => port.name), [cell]);
  const changes = useMemo(() => changesOf(drawing, binary), [drawing, binary]);
  // The change begins where the gate stands now, and is one that moves the output as far as possible.
  const [change, setChange] = useState(() => {
    const level = (at: Readonly<Record<string, number>>): number => drawing.states.find((state) => inputs.every((node) => state.levels[node.id] === at[node.name]))?.levels[output.id] ?? 1;
    const here = changes.filter((one) => pins && inputs.every((node) => one.pins[node.name] === pins[node.name]));
    return [...(here.length > 0 ? here : changes)].sort((a, b) => far(b) - far(a))[0]!;
    function far(one: (typeof changes)[number]): number {
      return Math.abs(level({ ...one.pins, [one.pin]: one.to }) - level(one.pins));
    }
  });
  const [rampPs, setRamp] = useState(200);
  const [readers, setReaders] = useState(1);
  const trace = useMemo(() => simulate(drawing, { ...change, rampPs, readers }), [drawing, change, rampPs, readers]);
  const [at, setAt] = useState(0);
  const [playing, setPlaying] = useState(false);
  const last = trace.times.length - 1;
  const index = Math.min(at, last);

  useEffect(() => {
    if (!playing) {
      return undefined;
    }
    let frame = 0;
    const from = performance.now() - (index >= last ? 0 : index / last) * SECONDS * 1000;
    const tick = (now: number): void => {
      const share = Math.min(1, (now - from) / (SECONDS * 1000));
      setAt(Math.round(share * last));
      if (share < 1) {
        frame = requestAnimationFrame(tick);
      } else {
        setPlaying(false);
      }
    };
    frame = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(frame);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [playing, last]);

  const levelsOf = (name: string): number[] => (binary.includes(name) ? [0, 2] : [0, 1, 2]);
  const start = (name: string, level: number): void => {
    const next = { ...change, pins: { ...change.pins, [name]: level } };
    setChange(name === change.pin && level === change.to ? { ...next, to: levelsOf(name).find((other) => other !== level)! } : next);
  };
  const choose = (pin: string): void => setChange({ ...change, pin, to: levelsOf(pin).findLast((level) => level !== change.pins[pin])! });
  const moment = useMemo(() => momentAt(drawing, trace, index), [drawing, trace, index]);
  const now = trace.volts[index]!;
  const input = inputs.find((node) => node.name === change.pin)!;

  return (
    <div className="analog">
      <div className="analog-controls">
        {inputs.map((node) => (
          <span key={node.id}>
            <span aria-hidden>{node.name} starts at</span>
            <Choice size="s" label={`${node.name} starts at`} value={change.pins[node.name]!} onChange={(level) => start(node.name, level)} options={levelsOf(node.name).map((level) => ({ value: level, label: LEVEL_NAMES[level]! }))} />
          </span>
        ))}
        <span>
          {inputs.length > 1 ? <Select size="s" label="Then" showLabel value={change.pin} onChange={choose} options={inputs.map((node) => ({ value: node.name, label: node.name }))} /> : <span aria-hidden>Then {change.pin}</span>}
          <span aria-hidden>goes to</span>
          <Choice size="s" label={`${change.pin} goes to`} value={change.to} onChange={(to) => setChange({ ...change, to })} options={levelsOf(change.pin).filter((level) => level !== change.pins[change.pin]).map((level) => ({ value: level, label: LEVEL_NAMES[level]! }))} />
          <Select size="s" label="within" showLabel value={rampPs} onChange={setRamp} options={RAMPS} />
        </span>
        <Select size="s" label="Output leads to" showLabel value={readers} onChange={setReaders} options={READERS} />
      </div>

      <Curves drawing={drawing} trace={trace} input={input.id} output={output.id} index={index} onIndex={(next) => (setPlaying(false), setAt(next))} />
      <div className="analog-time">
        <Button size="s" icon={playing ? <PauseIcon size={14} weight="fill" /> : <PlayIcon size={14} weight="fill" />} onClick={() => setPlaying(!playing)}>
          {playing ? 'Pause' : 'Play'}
        </Button>
        <Slider label="Time" min={0} max={last} value={index} valueText={time(trace.times[index]!)} onChange={(next) => (setPlaying(false), setAt(next))} />
        <output>
          {time(trace.times[index]!)}: {input.name} {volts(now[input.id]!)}, {output.name} {volts(now[output.id]!)}
        </output>
      </div>

      <Picture cell={cell} drawing={drawing} fets={moment} words={`The transistors at ${time(trace.times[index]!)}.`} moves />
      <dl className="analog-facts">
        <div>
          <dt>Delay</dt>
          <dd>{trace.delayPs === null ? 'the output stays' : time(trace.delayPs)}</dd>
        </div>
        <div>
          <dt>Edge, from 10 to 90 percent</dt>
          <dd>{trace.edgePs === null ? 'none' : time(trace.edgePs)}</dd>
        </div>
        <div>
          <dt>Turned into heat</dt>
          <dd>{heat(trace.heatFj)}</dd>
        </div>
      </dl>
      <details className="analog-table">
        <summary>The curves as numbers</summary>
        <table>
          <thead>
            <tr>
              {['Time', input.name, output.name].map((head) => (
                <th key={head} scope="col">{head}</th>
              ))}
            </tr>
          </thead>
          <tbody>
            {Array.from({ length: 13 }, (_, i) => Math.round((i / 12) * last)).map((row) => (
              <tr key={row}>
                <th scope="row">{time(trace.times[row]!)}</th>
                <td>{volts(trace.volts[row]![input.id]!)}</td>
                <td>{volts(trace.volts[row]![output.id]!)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </details>
      <p className="help">
        A simplified model: a channel opens over the first volt above its threshold and is a resistor of 10 kΩ then; a gate electrode is 4 fF, a channel end 2 fF, a gate outside with its wire 30 fF. The drawing shows each wire at the nearest of the three levels. The computer itself runs on levels, not on these voltages.
      </p>
    </div>
  );
}

const HEIGHT = 250;
const EDGE = { left: 44, right: 64, top: 12, bottom: 26 };

/** Volts over time. The input is gold and the output white, both with their names at the end; the wires between them are faint. */
function Curves({ drawing, trace, input, output, index, onIndex }: { drawing: TransistorDto; trace: Trace; input: number; output: number; index: number; onIndex: (index: number) => void }) {
  const box = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(800);
  useEffect(() => {
    const element = box.current!;
    const observer = new ResizeObserver(() => setWidth(Math.max(240, element.clientWidth)));
    observer.observe(element);
    return () => observer.disconnect();
  }, []);
  const { times } = trace;
  const [from, to] = [times[0]!, times.at(-1)!];
  const x = (ps: number): number => EDGE.left + ((ps - from) / (to - from)) * (width - EDGE.left - EDGE.right);
  const y = (v: number): number => EDGE.top + ((6 - v) / 12) * (HEIGHT - EDGE.top - EDGE.bottom);
  const path = (node: number): string => trace.volts.map((now, i) => `${i === 0 ? 'M' : 'L'}${x(times[i]!).toFixed(1)} ${y(now[node]!).toFixed(1)}`).join('');
  const inner = drawing.nodes.filter((node) => node.kind === 'internal');
  const lines = useMemo(() => ({ inner: inner.map((node) => ({ node, d: path(node.id) })), input: path(input), output: path(output) }), [trace, width, input, output]); // eslint-disable-line react-hooks/exhaustive-deps
  const unit = 10 ** Math.floor(Math.log10(to));
  const step = [1, 2, 5, 10].map((n) => (n * unit) / 5).find((n) => to / n <= 8)!;
  const ticks = Array.from({ length: Math.floor(to / step) + 1 }, (_, i) => i * step);
  const now = trace.volts[index]!;
  const point = (event: PointerEvent): void => {
    const share = (event.clientX - box.current!.getBoundingClientRect().left - EDGE.left) / (width - EDGE.left - EDGE.right);
    const wanted = from + share * (to - from);
    const next = times.findIndex((ps) => ps >= wanted);
    onIndex(next < 0 ? times.length - 1 : next);
  };
  // Two names that end at the same height would lie on each other.
  const [inputEnd, outputEnd] = [y(trace.volts.at(-1)![input]!), y(trace.volts.at(-1)![output]!)];
  const apart = Math.abs(inputEnd - outputEnd) < 15 ? 8 : 0;
  const name = (id: number): string => drawing.nodes[id]!.name;
  return (
    <div ref={box} className="analog-curves on-board" onPointerDown={point} onPointerMove={(event) => event.pointerType === 'mouse' && point(event)}>
      <svg width={width} height={HEIGHT} role="img" aria-label={`Volts over time. ${name(input)} goes from ${volts(trace.volts[0]![input]!)} to ${volts(trace.volts.at(-1)![input]!)}, ${name(output)} from ${volts(trace.volts[0]![output]!)} to ${volts(trace.volts.at(-1)![output]!)}.`}>
        {[-5, 0, 5].map((v) => (
          <g key={v}>
            <line x1={EDGE.left} x2={width - EDGE.right} y1={y(v)} y2={y(v)} className="analog-grid" />
            <text x={EDGE.left - 8} y={y(v) + 4} textAnchor="end">{v === 0 ? '0 V' : `${v < 0 ? '−' : '+'}5 V`}</text>
          </g>
        ))}
        {ticks.map((ps) => (
          <text key={ps} x={x(ps)} y={HEIGHT - 8} textAnchor="middle">{ps === 0 ? '0' : to < 1500 ? `${Math.round(ps)} ps` : `${+(ps / 1000).toFixed(2)} ns`}</text>
        ))}
        {lines.inner.map(({ node, d }) => (
          <path key={node.id} d={d} className="analog-inner" />
        ))}
        <path d={lines.input} className="analog-input" />
        <path d={lines.output} className="analog-output" />
        <line x1={x(times[index]!)} x2={x(times[index]!)} y1={EDGE.top} y2={HEIGHT - EDGE.bottom} className="analog-cursor" />
        <circle cx={x(times[index]!)} cy={y(now[input]!)} r={4} className="analog-input-dot" />
        <circle cx={x(times[index]!)} cy={y(now[output]!)} r={4} className="analog-output-dot" />
        <g className="analog-ends">
          <line x1={width - EDGE.right + 4} x2={width - EDGE.right + 16} y1={inputEnd - apart} y2={inputEnd - apart} className="analog-input" />
          <text x={width - EDGE.right + 20} y={inputEnd - apart + 4}>{name(input)}</text>
          <line x1={width - EDGE.right + 4} x2={width - EDGE.right + 16} y1={outputEnd + apart} y2={outputEnd + apart} className="analog-output" />
          <text x={width - EDGE.right + 20} y={outputEnd + apart + 4}>{name(output)}</text>
        </g>
      </svg>
    </div>
  );
}
