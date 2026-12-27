import { useLayoutEffect, useRef } from 'react';
import { classes, Button } from '../design';
import { stopFollowing } from './live';
import type { Track } from './model/flow';
import { STAGE_TITLES } from './model/moment';
import { Said } from './Said';

const ENDS = {
  done: 'It has left the pipeline.',
  dropped: 'It was thrown away, because an older instruction sent Fetch elsewhere.',
  replaced: 'An interrupt took its place. It will be fetched again.',
  trapped: 'It ended in a trap.',
  lost: 'The machine went on by more than this list can follow.',
} as const;

/** Five stops, and how many cycles the instruction spent at each. */
export function TrackLine({ track }: { track: Track }) {
  return (
    <span className="track-line">
      <ol aria-label={`Where ${track.text || 'the instruction'} is`}>
        {STAGE_TITLES.map((title, i) => {
          const cycles = track.steps.filter((step) => step.stage === i).length;
          return (
            <li key={title} className={classes(cycles > 0 && 'track-been', track.stage === i && 'track-here')} aria-current={track.stage === i ? 'step' : undefined} data-tip={cycles === 0 ? `${title}: not yet` : `${title}: ${cycles} ${cycles === 1 ? 'cycle' : 'cycles'}`}>
              {title[0]}
              {cycles > 1 && <small>{cycles}</small>}
            </li>
          );
        })}
      </ol>
      <Button size="s" variant="quiet" onClick={stopFollowing}>Stop following</Button>
    </span>
  );
}

export function TrackList({ track }: { track: Track }) {
  const list = useRef<HTMLOListElement>(null);
  useLayoutEffect(() => {
    list.current?.scrollTo({ top: list.current.scrollHeight });
  }, [track]);
  return (
    <ol ref={list} className="track-list" role="tabpanel" aria-label={`What happened to ${track.text}`} tabIndex={0}>
      {track.steps.map((step) => (
        <li key={step.cycle}>
          <span className="track-cycle">{step.cycle.toLocaleString('en')}</span>
          <strong>{STAGE_TITLES[step.stage]}</strong>
          <span><Said text={step.said} /></span>
        </li>
      ))}
      <li className="track-end">{track.end ? ENDS[track.end] : 'Next cycle takes it further.'}</li>
    </ol>
  );
}
