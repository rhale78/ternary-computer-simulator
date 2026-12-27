import { addressIn, occupied, on, type Moment, type Stage } from './moment';

/** Where the instruction in a stage goes at the next clock edge, as the pipeline control has decided it. */
export type Fate = 'moves' | 'stays' | 'dropped' | 'replaced' | 'trapped' | 'done';

export function fateOf(moment: Moment, stage: Stage): Fate | null {
  const is = (signal: Parameters<typeof on>[1]): boolean => on(moment, signal);
  switch (stage) {
    case 0:
      if (is('core/fetch.RETURN') || is('core/fetch.REDIRECT') || is('core/fetch.PREDICT')) {
        return 'dropped';
      }
      return occupied(moment, 0) && is('core/control.ACCEPT') ? 'moves' : 'stays';
    case 1:
      if (!occupied(moment, 1)) {
        return null;
      }
      if (is('core/control.REDIRECT')) {
        return 'dropped';
      }
      if (!is('core/control.ISSUE') || !is('core/control.MOVE_EXECUTE')) {
        return 'stays';
      }
      return is('core/control.TAKE_IRQ') ? 'replaced' : 'moves';
    case 2:
      if (!occupied(moment, 2)) {
        return null;
      }
      return !is('core/control.MOVE_EXECUTE') ? 'stays' : is('core/guard.REFUSED') ? 'dropped' : is('core/execute.COMPLETES') ? 'moves' : 'trapped';
    case 3:
      return !occupied(moment, 3) ? null : !is('core/control.MOVE_MEMORY') ? 'stays' : is('core/guard.REFUSED') ? 'trapped' : 'moves';
    case 4:
      return !occupied(moment, 4) ? null : is('core/control.MOVE_MEMORY') ? 'done' : 'stays';
  }
}

/** One instruction on its way, and what happened to it in each cycle. */
export interface Track {
  address: number;
  text: string;
  /** Where it is now; null when it has left the pipeline. */
  stage: Stage | null;
  end: 'done' | 'dropped' | 'replaced' | 'trapped' | 'lost' | null;
  steps: { cycle: number; stage: Stage; said: string }[];
}

/** The moment to compare with, for the marks of what changed. After going back in time nothing is 'before'. */
export function comparedWith(now: Moment, last: Moment | null, before: Moment | null, fast: boolean): Moment | null {
  if (fast || last === null || now.cycle < last.cycle) {
    return null;
  }
  // Quarters of a cycle leave the marks of the last clock edge alone.
  return now.cycle === last.cycle ? before : last;
}

/** Nothing is behind Fetch: this is how the machine looks at the beginning of an instruction that is to be followed. */
export const isFresh = (moment: Moment): boolean => ([1, 2, 3, 4] as Stage[]).every((stage) => !occupied(moment, stage));

/** Starts with the instruction that Fetch is reading. Its text is known once it has arrived. */
export function beginTrack(moment: Moment, said: string): Track {
  return { address: addressIn(moment, 0)!, text: moment.pipeline.stages[0]?.text ?? '', stage: 0, end: null, steps: [{ cycle: moment.cycle, stage: 0, said }] };
}

/** Goes along with the instruction from one moment to a later one. */
export function continueTrack(track: Track, before: Moment, now: Moment, say: (moment: Moment, stage: Stage) => string): Track {
  if (track.stage === null || now.cycle === before.cycle) {
    return track;
  }
  let stage: Stage | null = track.stage;
  let end: Track['end'] = null;
  if (now.cycle === before.cycle + 1) {
    const fate = fateOf(before, stage);
    if (fate === 'moves') {
      stage = (stage + 1) as Stage;
    } else if (fate !== 'stays') {
      end = fate ?? 'lost';
      stage = null;
    }
  } else {
    // More than one cycle went by, so only the address can tell. It cannot have gone back.
    const later = ([4, 3, 2, 1, 0] as Stage[]).filter((candidate) => candidate >= track.stage! && (candidate === 0 || occupied(now, candidate)) && addressIn(now, candidate) === track.address);
    stage = now.cycle > before.cycle && now.cycle - before.cycle < 100 ? (later[0] ?? null) : null;
    end = stage === null ? 'lost' : null;
  }
  if (stage === null) {
    return { ...track, stage, end };
  }
  if (addressIn(now, stage) !== track.address) {
    return { ...track, stage: null, end: 'lost' };
  }
  const text = track.text || (now.pipeline.stages[stage]?.text ?? '');
  return { ...track, text, stage, steps: [...track.steps, { cycle: now.cycle, stage, said: say(now, stage) }] };
}
