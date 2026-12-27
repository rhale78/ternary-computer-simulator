import { isSwitching, type CellDto, type DesignDto, type TransistorDto } from '../../net/protocol';

/** The whole design of a running server, for tests that go through every module. Only the tests use this file. */
export interface WholeDesign {
  design: DesignDto;
  cells: Map<string, CellDto>;
  transistors: Map<string, TransistorDto>;
}

/** `from` is the address of a server. */
export async function wholeDesign(from: string): Promise<WholeDesign> {
  const get = async <T>(path: string): Promise<T> => (await (await fetch(`${from}/api${path}`)).json()) as T;
  const design = await get<DesignDto>('/design');
  const cells = new Map<string, CellDto>();
  let names = [design.top];
  while (names.length > 0) {
    for (const cell of await get<CellDto[]>(`/cells?names=${names.slice(0, 60).map(encodeURIComponent).join(',')}`)) {
      cells.set(cell.name, cell);
    }
    names = [...new Set([...cells.values()].flatMap((cell) => (cell.instances ?? []).map((i) => i.cell)))].filter((name) => !cells.has(name));
  }
  const transistors = new Map<string, TransistorDto>();
  for (const cell of cells.values()) {
    if (isSwitching(cell)) {
      transistors.set(cell.name, await get<TransistorDto>(`/cells/${encodeURIComponent(cell.name)}/transistors`));
    }
  }
  return { design, cells, transistors };
}
