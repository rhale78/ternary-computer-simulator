import { readHash, writeHash } from '../../app/navigation';

/** An address that opens the explorer at one part. The panes stay in the hash, the part goes into the query. */
export function placeLink(address: string, path: string, inside: boolean): string {
  const url = new URL(address);
  url.searchParams.set('part', path);
  if (inside) {
    url.searchParams.set('inside', '1');
  } else {
    url.searchParams.delete('inside');
  }
  const place = readHash(url.hash);
  if (!place?.panes?.includes('explorer')) {
    url.hash = writeHash('computer', ['explorer']);
  }
  return url.href;
}

export function readPlace(search: string): { path: string; inside: boolean } | null {
  const query = new URLSearchParams(search);
  const path = query.get('part');
  return path === null ? null : { path, inside: query.get('inside') === '1' };
}
