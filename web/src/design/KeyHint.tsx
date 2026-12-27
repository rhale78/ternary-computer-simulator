import './controls.css';

/** Keys the user can press: "Ctrl+Alt" or "F10". */
export function KeyHint({ keys }: { keys: string }) {
  return (
    <span className="keys">
      {keys.split('+').map((key, i) => (
        <kbd key={i}>{key}</kbd>
      ))}
    </span>
  );
}
