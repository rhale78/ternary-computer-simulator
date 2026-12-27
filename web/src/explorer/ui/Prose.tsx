import { useMemo } from 'react';
import { parseMarkdown, type Span } from './markdown';

const show = (spans: Span[]) =>
  spans.map(({ text, style }, i) =>
    style === 'strong' ? <strong key={i}>{text}</strong> : style === 'em' ? <em key={i}>{text}</em> : style === 'code' ? <code key={i}>{text}</code> : text,
  );

export function Prose({ text }: { text: string }) {
  const blocks = useMemo(() => parseMarkdown(text), [text]);
  return (
    <div className="prose">
      {blocks.map((block, i) => {
        switch (block.kind) {
          case 'text':
            return <p key={i}>{show(block.spans)}</p>;
          case 'heading':
            return <h4 key={i}>{show(block.spans)}</h4>;
          case 'list':
            return <ul key={i}>{block.items.map((item, k) => <li key={k}>{show(item)}</li>)}</ul>;
          case 'table':
            return (
              <table key={i}>
                <thead>
                  <tr>{block.head.map((cell, k) => <th key={k}>{show(cell)}</th>)}</tr>
                </thead>
                <tbody>
                  {block.rows.map((row, k) => <tr key={k}>{row.map((cell, n) => <td key={n}>{show(cell)}</td>)}</tr>)}
                </tbody>
              </table>
            );
        }
      })}
    </div>
  );
}
