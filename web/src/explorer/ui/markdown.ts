/** The part of Markdown that descriptions of cells use: paragraphs, headings, lists, tables, emphasis and code. */
export interface Span {
  text: string;
  style?: 'em' | 'strong' | 'code';
}

export type Block =
  | { kind: 'text' | 'heading'; spans: Span[] }
  | { kind: 'list'; items: Span[][] }
  | { kind: 'table'; head: Span[][]; rows: Span[][][] };

const cellsOf = (line: string): Span[][] => line.replace(/^\s*\|/, '').replace(/\|\s*$/, '').split('|').map((text) => spansOf(text.trim()));

export function parseMarkdown(source: string): Block[] {
  const blocks: Block[] = [];
  for (const chunk of source.trim().split(/\n\s*\n/)) {
    const lines = chunk.split('\n').map((line) => line.trimEnd()).filter((line) => line !== '');
    if (lines.length === 0) {
      continue;
    }
    if (lines[0]!.startsWith('|') && lines.length > 1 && /^\|[\s:|-]+$/.test(lines[1]!)) {
      blocks.push({ kind: 'table', head: cellsOf(lines[0]!), rows: lines.slice(2).map(cellsOf) });
      continue;
    }
    let text: string[] = [];
    let items: string[] = [];
    const flush = (): void => {
      if (text.length > 0) {
        blocks.push({ kind: 'text', spans: spansOf(text.join(' ')) });
      }
      if (items.length > 0) {
        blocks.push({ kind: 'list', items: items.map(spansOf) });
      }
      text = [];
      items = [];
    };
    for (const line of lines) {
      const heading = /^#+\s+(.*)$/.exec(line);
      const item = /^(?:[-*]|\d+\.)\s+(.*)$/.exec(line);
      if (heading) {
        flush();
        blocks.push({ kind: 'heading', spans: spansOf(heading[1]!) });
      } else if (item) {
        if (text.length > 0) {
          flush();
        }
        items.push(item[1]!);
      } else if (items.length > 0) {
        items[items.length - 1] += ` ${line.trim()}`;
      } else {
        text.push(line);
      }
    }
    flush();
  }
  return blocks;
}

function spansOf(text: string): Span[] {
  const spans: Span[] = [];
  let last = 0;
  for (const match of text.matchAll(/\*\*(\S(?:.*?\S)?)\*\*|\*(\S(?:.*?\S)?)\*|`([^`]+)`/g)) {
    if (match.index > last) {
      spans.push({ text: text.slice(last, match.index) });
    }
    spans.push(match[1] !== undefined ? { text: match[1], style: 'strong' } : match[2] !== undefined ? { text: match[2], style: 'em' } : { text: match[3]!, style: 'code' });
    last = match.index + match[0].length;
  }
  if (last < text.length || spans.length === 0) {
    spans.push({ text: text.slice(last) });
  }
  return spans;
}
