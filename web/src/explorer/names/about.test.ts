import { describe, expect, it } from 'vitest';
import type { CellDto, NetRole } from '../../net/protocol';
import { aboutWire, orderOf } from './about';
import type { WireName } from './words';
import { build } from '../blocks/build';
import { RAM } from '../blocks/ram';
import { PARTS } from '../blocks/testing';
import type { Diagram } from '../blocks/types';

const wire = (own: string, width: number, role: NetRole = 'data'): WireName => ({ text: own, whole: own, short: own, own, net: { id: 0, name: own, width, offset: 0, role } as WireName['net'], low: 0, count: width });
const cell = (name: string, doc = ''): CellDto => ({ name, summary: '', doc }) as unknown as CellDto;

describe('what a wire is for', () => {
  it('goes by the width and the place where a name has several meanings', () => {
    expect(aboutWire(wire('PREDICTED', 18), cell('FetchStage'))).toBe('Where the predictor sends the PC.');
    expect(aboutWire(wire('PREDICTED', 1), cell('BranchUnit'))).toBe('The predictor expected this jump to be taken.');
    expect(aboutWire(wire('NEXT', 18), cell('FetchStage'))).toContain('instruction that follows');
    expect(aboutWire(wire('NEXT', 11), cell('SerialSender'))).toBeNull();
    expect(aboutWire(wire('HIT', 1), cell('DataCache'))).toContain('cache');
    expect(aboutWire(wire('HIT', 1), cell('SerialErrorCounter'))).toBeNull();
  });

  it('takes a sentence of the design, and invents nothing', () => {
    expect(aboutWire(wire('LAMP', 1), cell('Panel', 'Shows things. LAMP shines while it runs.'))).toBe('LAMP shines while it runs.');
    expect(aboutWire(wire('LAMP', 1), cell('Panel'))).toBeNull();
  });

  it('explains a wire of a block diagram with the words of the drawing', () => {
    const { cell: drawn } = build(RAM as Diagram, PARTS['RamBank']!);
    expect(aboutWire(wire('from_cells', 9), drawn)).toBe(RAM.nets['from_cells']!.about);
  });

  it('says nothing about an order while the line has no level', () => {
    expect(orderOf(wire('LAMP', 1, 'control'), '~')).toBeNull();
  });
});
