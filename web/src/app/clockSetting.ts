const UNITS: [name: string, seconds: number][] = [['day', 86_400], ['hour', 3600], ['minute', 60], ['second', 1]];

/** How far a program has set the clock U23 from the real time, in the two largest units. Null when it has not. */
export function aheadText(seconds: number): string | null {
  if (seconds === 0) {
    return null;
  }
  let rest = Math.abs(seconds);
  const first = UNITS.findIndex(([, size]) => rest >= size);
  const parts = UNITS.slice(first, first + 2).flatMap(([name, size]) => {
    const many = Math.floor(rest / size);
    rest -= many * size;
    return many === 0 ? [] : [`${many} ${name}${many === 1 ? '' : 's'}`];
  });
  return `${parts.join(' ')} ${seconds > 0 ? 'ahead of' : 'behind'} the real time`;
}
