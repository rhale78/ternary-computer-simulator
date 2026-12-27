import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { DEFAULT_LAYOUTS, readHash, rememberPlace, useNavigation, writeHash } from './navigation';

const nav = () => useNavigation.getState();

beforeEach(() => {
  useNavigation.setState({ section: 'computer', layouts: DEFAULT_LAYOUTS, panes: DEFAULT_LAYOUTS.computer, active: 0 });
});

describe('showing a view', () => {
  it('leaves the panes alone when the view is already there', () => {
    nav().setPanes(['code', 'machine', 'screen']);
    nav().show('machine');
    expect(nav().panes).toEqual(['code', 'machine', 'screen']);
    expect(nav().active).toBe(1);
  });

  it('replaces the last pane otherwise', () => {
    nav().show('code');
    expect(nav().panes).toEqual(['screen', 'code']);
  });

  it('keeps the lesson when a lesson shows something', () => {
    nav().setSection('lessons');
    nav().show('explorer');
    expect(nav().section).toBe('lessons');
    expect(nav().panes).toEqual(['lessons', 'explorer']);
  });

  it('keeps the lesson even when it is the only pane', () => {
    nav().setSection('lessons');
    nav().setPanes(['lessons']);
    nav().show('code');
    expect(nav().panes).toEqual(['lessons', 'code']);
  });

  it('goes back to the computer from the lab and the files', () => {
    nav().setSection('lab');
    nav().show('code');
    expect(nav().section).toBe('computer');
    expect(nav().panes).toEqual(['screen', 'code']);
  });
});

describe('sections', () => {
  it('remember their own panes', () => {
    nav().setPanes(['code']);
    nav().setSection('files');
    expect(nav().panes).toEqual(['files']);
    nav().setSection('computer');
    expect(nav().panes).toEqual(['code']);
  });
});

describe('panes', () => {
  it('swap when a pane asks for a view that another one shows', () => {
    nav().setPanes(['code', 'machine', 'screen']);
    nav().setPane(0, 'screen');
    expect(nav().panes).toEqual(['screen', 'machine', 'code']);
  });

  it('never exceed three and never vanish', () => {
    nav().setPanes(['code', 'machine', 'screen']);
    nav().addPane();
    expect(nav().panes).toHaveLength(3);
    nav().closePane(2);
    nav().closePane(1);
    nav().closePane(0);
    expect(nav().panes).toEqual(['code']);
  });
});

describe('circuit', () => {
  it('tells the explorer to move again when the same part is asked for twice', () => {
    nav().showCircuit('u1/core', true);
    const visit = nav().circuitVisit;
    nav().showCircuit('u1/core');
    expect(nav().circuitVisit).toBe(visit + 1);
    expect(nav().circuitInside).toBe(false);
    expect(nav().selection).toEqual({ kind: 'part', path: 'u1/core' });
  });

  it('names the wire that is meant, and forgets it with the next request', () => {
    nav().showCircuit('u1/core/execute', true, 7);
    expect(nav().circuitNet).toBe(7);
    expect(nav().selection).toEqual({ kind: 'net', path: 'u1/core/execute', net: 7 });
    nav().showCircuit('u1/core');
    expect(nav().circuitNet).toBeNull();
  });
});

describe('address bar', () => {
  it('writes and reads the same place', () => {
    expect(writeHash('computer', ['code', 'machine'])).toBe('#computer/code,machine');
    expect(readHash('#computer/code,machine')).toEqual({ section: 'computer', panes: ['code', 'machine'] });
    expect(readHash('#lab')).toEqual({ section: 'lab', panes: null });
  });

  it('ignores what it does not know', () => {
    expect(readHash('')).toBeNull();
    expect(readHash('#nonsense/code')).toBeNull();
    expect(readHash('#computer/code,nonsense,code,code')).toEqual({ section: 'computer', panes: ['code'] });
  });
});

describe('a saved layout', () => {
  afterEach(() => vi.unstubAllGlobals());

  it.each<[string, object, string[]]>([
    ['with views that no longer exist', { computer: ['screen', 'gone', 'code'] }, ['screen', 'code']],
    ['without any known view', { computer: ['gone'] }, ['screen', 'explorer']],
    ['of the wrong shape', { computer: null }, ['screen', 'explorer']],
    ['with a view twice and too many panes', { computer: ['code', 'code', 'machine', 'screen', 'files'] }, ['code', 'machine', 'screen']],
  ])('%s is repaired', async (_, saved, expected) => {
    vi.resetModules();
    vi.stubGlobal('localStorage', { getItem: () => JSON.stringify(saved), setItem: () => undefined });
    const fresh = await import('./navigation');
    expect(fresh.useNavigation.getState().panes).toEqual(expected);
  });
});

describe('the Back button', () => {
  /** A browser history with just enough behaviour. */
  function browser(first = '') {
    const entries = [first];
    let at = 0;
    const target = new EventTarget();
    const write = (hash: string): void => {
      location.hash = hash;
    };
    const location = { hash: first };
    vi.stubGlobal('location', location);
    vi.stubGlobal('history', {
      pushState: (_: unknown, __: string, hash: string) => {
        entries.splice(at + 1, Infinity, hash);
        at++;
        write(hash);
      },
      replaceState: (_: unknown, __: string, hash: string) => {
        entries[at] = hash;
        write(hash);
      },
    });
    vi.stubGlobal('addEventListener', target.addEventListener.bind(target));
    vi.stubGlobal('removeEventListener', target.removeEventListener.bind(target));
    const go = (by: number): void => {
      at += by;
      write(entries[at]);
      target.dispatchEvent(new Event('popstate'));
    };
    return { entries, go };
  }
  let stop: () => void;
  afterEach(() => {
    stop();
    vi.unstubAllGlobals();
  });

  it('leads out of a section that was opened from an address without a place', () => {
    const { go } = browser();
    stop = rememberPlace();
    nav().setSection('lab');
    go(-1);
    expect(nav().section).toBe('computer');
    go(1);
    expect(nav().section).toBe('lab');
  });

  it('shows the panes of that time and keeps the way forward', () => {
    const { go, entries } = browser('#computer/screen,explorer');
    stop = rememberPlace();
    nav().setSection('lab');
    nav().setSection('computer');
    nav().setPanes(['code']);
    const before = [...entries];
    go(-2);
    expect(nav().panes).toEqual(['screen', 'explorer']);
    expect(entries).toEqual(before);
    go(2);
    expect(nav().panes).toEqual(['code']);
  });
});
