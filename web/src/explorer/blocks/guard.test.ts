import { describe, expect, it } from 'vitest';
import { GUARD } from './guard';
import { dice, PARTS, pinsOf, wiresOf, type Levels } from './testing';

const cell = PARTS['PageGuard']!;
const GROUPS = ['minus', 'zero', 'plus'];

/** The frames that belong to the three entries. */
const FRAMES = [-700, 12, 1093];

/** An entry as the flip-flops keep it: the right is the lowest trit, the tag stands above it. */
const stored = (right: number, tag: number): number => right + 3 * tag;

/** The nets as PageGuard.cs wires them. */
function guard(asks: { check: number; fetch?: number; access: number; page: number }, kept: { right: number; tag: number }[], extra: Levels = {}): Levels {
  const tag = Math.round(asks.page / 9);
  const holds = kept.map((entry) => entry.right >= 0 && entry.tag === tag);
  const denies = kept.map((entry, i) => !(holds[i] && (asks.access >= 0 || entry.right > 0)));
  // The frame of the last group that holds the page, and that of the first when none does.
  const chosen = Math.max(0, holds.lastIndexOf(true));
  return {
    CHECK: asks.check,
    CHECK_FETCH: asks.fetch ?? -1,
    ACCESS: asks.access,
    PAGE: asks.page,
    WRITE: -1,
    NEW_RIGHT: 0,
    NEW_PAGE: 0,
    WRITE_FRAME: -1,
    NEW_FRAME: 0,
    frame: 0,
    NEXT: -1,
    ...Object.fromEntries(GROUPS.map((name, i) => [`group_${name}.Q`, stored(kept[i]!.right, kept[i]!.tag)])),
    ...Object.fromEntries(GROUPS.map((name, i) => [`frames_${name}`, FRAMES[i]!])),
    FRAME: FRAMES[chosen]!,
    KNOWN: holds.includes(true) ? 1 : -1,
    REFUSED: asks.check > 0 && !denies.includes(false) ? 1 : -1,
    REFUSED_ANY: (asks.check > 0 || (asks.fetch ?? -1) > 0) && !denies.includes(false) ? 1 : -1,
    ...extra,
  };
}

describe('the block view of the page guard', () => {
  it('comes to the same answer as the circuit, by way of its own blocks', () => {
    const next = dice(31);
    const seen = new Set<string>();
    for (let round = 0; round < 1500; round++) {
      const page = next(-1093, 1093);
      const own = Math.round(page / 9) + 0;
      const kept = GROUPS.map(() => ({ right: next(-1, 1), tag: next(0, 2) > 0 ? own + next(-1, 1) : own }));
      const pins = pinsOf(cell, guard({ check: next(0, 1) * 2 - 1, fetch: next(0, 1) * 2 - 1, access: next(-1, 1), page }, kept));
      const facts = GUARD.derive(pins, null, 'guard');
      expect(facts.known).toBe(pins.on('KNOWN'));
      expect(facts.checks && !facts.allowed).toBe(pins.on('REFUSED'));
      expect((facts.checks || facts.checksFetch) && !facts.allowed).toBe(pins.on('REFUSED_ANY'));
      expect(facts.frame).toBe(pins.value('FRAME'));
      expect(9 * facts.asked! + facts.set!).toBe(page);
      expect(facts.kept.map(({ right, tag }) => ({ right, tag }))).toEqual(kept);
      seen.add(`${facts.answer}, held ${facts.kept.filter(({ holds }) => holds).length} times`);
      const wires = wiresOf(GUARD, cell, pins, facts);
      // In this circuit no is -, as on its real wires.
      GROUPS.forEach((name, i) => {
        expect(wires.value(`entry_${name}`)).toBe(stored(kept[i]!.right, kept[i]!.tag));
        expect(wires.value(`frame_${name}`)).toBe(FRAMES[i]);
        expect(wires.value('holds', i, 1)).toBe(facts.kept[i]!.holds ? 1 : -1);
        expect(wires.value('denies', i, 1)).toBe(facts.kept[i]!.denies ? 1 : -1);
      });
      expect(wires.value('fills')).toBe(-1);
    }
    // A page may be there twice, and then the wider right counts.
    expect(seen).toContain('lets it pass, held 2 times');
    expect(seen).toContain('refuses, held 2 times');
    expect(seen).toContain('refuses, held 0 times');
    expect(seen).toContain('does not look, held 1 times');
  });

  it('tells what is done with the entries, and which group is next', () => {
    const quiet = { check: -1, access: 0, page: 0 };
    const kept = GROUPS.map(() => ({ right: 0, tag: 0 }));
    const rows = (extra: Levels): string[] => {
      const face = GUARD.faces(GUARD.derive(pinsOf(cell, guard(quiet, kept, extra)), null, 'guard')).new_entries!;
      return face.kind === 'rows' ? face.rows.map(([, value]) => value.trim()) : [];
    };
    expect(rows({})).toEqual(['nothing', 'group -', '0']);
    expect(rows({ WRITE: 1, NEW_RIGHT: 1, NEW_PAGE: 9 * 5 - 4, NEXT: 0 })).toEqual(['fills set -4', 'group 0', '0']);
    expect(rows({ WRITE: 1, NEW_RIGHT: -1, NEXT: 1, frame: -1093 })).toEqual(['empties all', 'group +', '-1,093']);
    expect(rows({ WRITE_FRAME: 1, NEW_FRAME: 5 })).toEqual(['takes a frame', 'group -', '0']);
  });

  it('keeps the width of every value', () => {
    const next = dice(5);
    const widths = new Set<string>();
    for (let round = 0; round < 200; round++) {
      const kept = GROUPS.map(() => ({ right: next(-1, 1), tag: next(-120, 120) }));
      const asks = { check: next(0, 1) * 2 - 1, access: next(-1, 1), page: next(-1093, 1093) };
      const faces = GUARD.faces(GUARD.derive(pinsOf(cell, guard(asks, kept, { WRITE: next(0, 1) * 2 - 1, NEW_RIGHT: next(-1, 1), NEW_PAGE: next(-1093, 1093), NEXT: next(-1, 1), WRITE_FRAME: next(0, 1) * 2 - 1, frame: next(-1093, 1093) })), null, 'guard'));
      widths.add(Object.values(faces).map((face) => (face.kind === 'rows' ? face.rows.map(([, value]) => value.length).join() : '')).join(';'));
    }
    expect(widths.size).toBe(1);
  });
});
