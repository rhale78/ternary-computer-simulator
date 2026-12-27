import { useId, type CSSProperties } from 'react';
import { CLOCK_POSITIONS, clockAt, formatHz, positionOf } from './clock';
import { classes } from './classes';
import './controls.css';

export interface SliderProps {
  label: string;
  value: number;
  onChange: (value: number) => void;
  min: number;
  max: number;
  step?: number;
  /** The value in words, spoken by screen readers. */
  valueText?: string;
  /** Marks under the track. */
  marks?: readonly { at: number; label?: string }[];
  className?: string;
}

export function Slider({ label, value, onChange, min, max, step = 1, valueText, marks, className }: SliderProps) {
  const id = useId();
  const share = (at: number): string => `${((at - min) / (max - min)) * 100}%`;
  return (
    <div className={classes('slider', marks && 'slider-marked', className)} style={{ '--at': share(value) } as CSSProperties}>
      <input
        id={id}
        type="range"
        aria-label={label}
        aria-valuetext={valueText}
        min={min}
        max={max}
        step={step}
        value={value}
        onChange={(event) => onChange(event.target.valueAsNumber)}
      />
      {marks && (
        <div className="slider-marks" aria-hidden>
          {marks.map((mark) => (
            <span key={mark.at} style={{ '--at': share(mark.at) } as CSSProperties} className={mark.label ? 'named' : undefined}>
              {mark.label}
            </span>
          ))}
        </div>
      )}
    </div>
  );
}

const CLOCK_MARKS = [
  { at: 0, label: '1 Hz' },
  { at: 10 },
  { at: 20 },
  { at: 30, label: '1 kHz' },
  { at: 40 },
  { at: 50 },
  { at: 60, label: '1 MHz' },
  { at: 70 },
  { at: 81, label: 'max' },
];

export interface ClockSliderProps {
  /** 0 is as fast as possible. */
  hz: number;
  onChange: (hz: number) => void;
  className?: string;
}

/** 1 Hz to 100 MHz in equal ratios; the right end is as fast as possible. */
export function ClockSlider({ hz, onChange, className }: ClockSliderProps) {
  return (
    <Slider
      label="Clock"
      className={className}
      min={0}
      max={CLOCK_POSITIONS}
      value={positionOf(hz)}
      valueText={hz === 0 ? 'as fast as possible' : formatHz(hz)}
      marks={CLOCK_MARKS}
      onChange={(position) => onChange(clockAt(position))}
    />
  );
}
