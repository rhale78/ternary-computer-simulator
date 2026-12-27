/**
 * Functional storage only: things the user set, on this computer. Nothing is written before the user changes something.
 * Anything else has to go through consent.ts; consent.guard.test.ts checks that.
 */
export function load<T extends object>(key: string, fallback: T): T {
  try {
    const text = localStorage.getItem(`ternarysim.${key}`);
    return { ...fallback, ...(text ? (JSON.parse(text) as Partial<T>) : null) };
  } catch {
    return fallback;
  }
}

export function save(key: string, value: object): void {
  try {
    localStorage.setItem(`ternarysim.${key}`, JSON.stringify(value));
  } catch {
    // Private windows may refuse storage. The setting then lasts until the page closes.
  }
}

/** Tells when another tab saved something under this key, so that tabs do not overwrite each other's changes. */
export function whenSavedElsewhere(key: string, run: () => void): void {
  if (typeof window !== 'undefined') {
    window.addEventListener('storage', (event) => {
      if (event.key === `ternarysim.${key}`) {
        run();
      }
    });
  }
}
