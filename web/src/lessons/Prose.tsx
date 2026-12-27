import { TritText } from '../design';
import { useNavigation } from '../app/navigation';
import { bookAddress, paragraphs, parse } from './markup';

/** One paragraph of lesson text with its small markup. */
export function Line({ text }: { text: string }) {
  return parse(text).map((piece, i) => {
    switch (piece.kind) {
      case 'bold':
        return <strong key={i}>{piece.text}</strong>;
      case 'code':
        return <code key={i}>{piece.text}</code>;
      case 'trits':
        return <TritText key={i} value={piece.text} />;
      case 'link':
        return (
          <button key={i} type="button" className="part-link" onClick={() => useNavigation.getState().showCircuit(piece.path, true)}>
            {piece.text}
          </button>
        );
      case 'book':
        return (
          <a key={i} className="part-link" href={bookAddress(piece.path)} target="_blank" rel="noopener">
            {piece.text}
          </a>
        );
      default:
        return piece.text;
    }
  });
}

export function Prose({ text }: { text: string }) {
  return paragraphs(text).map((paragraph, i) => (
    <p key={i}>
      <Line text={paragraph} />
    </p>
  ));
}
