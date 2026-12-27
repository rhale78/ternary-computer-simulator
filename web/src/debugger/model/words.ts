export const times = (count: number): string => (count === 0 ? 'not yet' : count === 1 ? 'once' : `${count.toLocaleString('en')} times`);
