/** Something that must not get into the book. It stops the build; a mere complaint does not. */
export class Refusal extends Error {
  /** @param {string} message @param {number} [line] of the text, when it is known */
  constructor(message, line) {
    super(message);
    this.name = 'Refusal';
    this.line = line;
  }
}

/** A file or a place that is not there, or a drawing that is not understood. It harms nobody: the words stay as they are, and the build goes on with a complaint. */
export class Missing extends Refusal {}

/** Runs with the name of a file, so that whatever is refused says where it stands. */
export function inFile(file, run) {
  try {
    return run();
  } catch (error) {
    if (error instanceof Refusal && !error.placed) {
      error.message = `${file}:${error.line ?? 1}: ${error.message}`;
      error.placed = true;
    }
    throw error;
  }
}
