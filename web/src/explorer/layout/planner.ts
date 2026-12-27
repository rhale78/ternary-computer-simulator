import type { CellDto } from '../../net/protocol';
import { arrange, type LayoutEngine } from './arrange';
import { boardLayout, isBoard } from './board';
import { arrangeChain } from './chain';
import { arrangeCore } from './core';
import { drawnAhead } from './drawn';
import { frame } from './frame';
import { SHEET, sheetLayout } from './sheet';
import { leafOutline } from './outline';
import { arrangeRepeated } from './repeat';
import type { CellLayout, Outline } from './types';

export interface LayoutStore {
  load(name: string): Promise<CellLayout | undefined>;
  save(name: string, layout: CellLayout): Promise<void>;
}

/** Lays out cells from the inside out, each one once, because the shape of a box follows from what is in it. */
export class Planner {
  private readonly done = new Map<string, Promise<CellLayout>>();

  constructor(
    private readonly cell: (name: string) => Promise<CellDto>,
    private readonly engine: LayoutEngine,
    private readonly store?: LayoutStore,
  ) {}

  layout(name: string): Promise<CellLayout> {
    let layout = this.done.get(name);
    if (!layout) {
      layout = this.plan(name);
      this.done.set(name, layout);
      layout.catch(() => this.done.delete(name));
    }
    return layout;
  }

  private async plan(name: string): Promise<CellLayout> {
    const known = await this.store?.load(name);
    if (known) {
      return known;
    }
    if (name.endsWith(SHEET)) {
      const board = await this.cell(name.slice(0, -SHEET.length));
      const used = [...new Set(board.instances!.map((i) => i.cell))];
      const sheet = sheetLayout(board, new Map(await Promise.all(used.map(async (n): Promise<[string, CellDto]> => [n, await this.cell(n)]))));
      if (!sheet) {
        throw new Error('This design has no schematic of its board.');
      }
      await this.store?.save(name, sheet);
      return sheet;
    }
    const cell = await this.cell(name);
    if (cell.kind !== 'module') {
      return { outline: leafOutline(cell), inside: null };
    }
    const names = [...new Set(cell.instances!.map((i) => i.cell))];
    if (isBoard(cell)) {
      // The shape of a chip is given by its package, so the board does not have to wait for what is inside.
      const board = boardLayout(cell, new Map(await Promise.all(names.map(async (n): Promise<[string, CellDto]> => [n, await this.cell(n)]))));
      if (board) {
        await this.store?.save(name, board);
        return board;
      }
    }
    const parts = await Promise.all(names.map(async (n): Promise<[string, CellDto, Outline]> => [n, await this.cell(n), (await this.layout(n)).outline]));
    const outlines = new Map(parts.map(([n, , outline]) => [n, outline]));
    const repeated = cell.vectorOf !== undefined && names.length === 1 && cell.instances!.length > 1;
    const chain = names.length === 1 && !repeated ? arrangeChain(cell, outlines.get(names[0]!)!) : null;
    const core = repeated
      ? arrangeRepeated(cell, outlines.get(names[0]!)!)
      : (chain ?? (await drawnAhead(cell, outlines)) ?? arrangeCore(cell, outlines) ?? (await arrange(cell, new Map(parts.map(([n, dto]) => [n, dto])), outlines, this.engine)));
    const { outline, inside } = frame(cell, core);
    const layout: CellLayout = { outline, inside };
    await this.store?.save(name, layout);
    return layout;
  }
}
