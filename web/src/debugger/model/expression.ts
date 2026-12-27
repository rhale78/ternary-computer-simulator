/** What the server says about a watch, with the reason that a beginner needs. */
export const explainError = (error: string): string =>
  /^Unknown name/.test(error) ? `${error} Neither the present function nor the program has a variable with this name here.` : error;
