import type { CellDto } from '../../net/protocol';
import { PartLibrary } from '../model/library';
import cells from './cells.json';

/** The gates exactly as the server describes them (GET /api/cells), for the tests. */
export const library = new PartLibrary(cells as unknown as CellDto[]);
