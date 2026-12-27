/** A sentence whose numbers stay in one piece. Between the signs of a trit word a line could break otherwise. */
export function Said({ text }: { text: string }) {
  return text.split(/([0+−]{4,})/).map((part, i) => (i % 2 === 1 ? <span key={i} className="said-number">{part}</span> : part));
}
