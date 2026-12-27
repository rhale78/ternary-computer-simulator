/** Text in the blocks. Each value keeps its width, so nothing moves when it changes. */

/** A whole number with separators, right in `room` letters; "?" while it is not known. */
export const count = (value: number | null, room: number): string => (value === null ? '?' : value.toLocaleString('en-US')).padStart(room);

/** A tryte: -9,841 to 9,841. */
export const tryteText = (value: number | null): string => count(value, 6);
export const wordText = (value: number | null): string => count(value, 12);
