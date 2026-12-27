export interface Span {
  kind: 'plain' | 'word' | 'comment' | 'text';
  text: string;
}

const WORDS = new Set(
  (
    'auto break case char const continue default do else enum extern for goto if int long register return short signed sizeof static struct ' +
    'switch trit typedef union unsigned void volatile while branch neg zero pos asm #include #define #if #ifdef #ifndef #elif #else #endif #undef #error'
  ).split(' '),
);
const TOKENS = /\/\/.*|\/\*.*?(?:\*\/|$)|"(?:\\.|[^"\\])*"?|'(?:\\.|[^'\\])*'?|#\s*\w+|[A-Za-z_]\w*|[^"'#/A-Za-z_]+|./g;

/** The lines of a C source, cut into words of the language, comments, texts and the rest. */
export function colourC(source: string): Span[][] {
  let inComment = false;
  return source.split('\n').map((line) => {
    const spans: Span[] = [];
    const add = (kind: Span['kind'], text: string): void => {
      const last = spans.at(-1);
      if (last?.kind === kind) {
        last.text += text;
      } else if (text) {
        spans.push({ kind, text });
      }
    };
    let rest = line;
    if (inComment) {
      const end = rest.indexOf('*/');
      add('comment', end < 0 ? rest : rest.slice(0, end + 2));
      rest = end < 0 ? '' : rest.slice(end + 2);
      inComment = end < 0;
    }
    for (const [token] of rest.matchAll(TOKENS)) {
      if (token.startsWith('//') || token.startsWith('/*')) {
        add('comment', token);
        inComment = token.startsWith('/*') && !(token.length >= 4 && token.endsWith('*/'));
      } else if (token[0] === '"' || token[0] === "'") {
        add('text', token);
      } else {
        add(WORDS.has(token.replace(/\s/g, '')) ? 'word' : 'plain', token);
      }
    }
    return spans;
  });
}

export interface NamePart {
  text: string;
  /** What to ask the machine for, such as n or n->value. Null when the part is no variable. */
  expression: string | null;
}

const NAMES = /0[A-Za-z]\w*|\d\w*|[A-Za-z_]\w*/g;
/** list[i].next-> at the end of a text: the way to a member. */
const WAY = /([A-Za-z_]\w*(?:\s*\[\s*\w+\s*\])*(?:\s*(?:->|\.)\s*[A-Za-z_]\w*(?:\s*\[\s*\w+\s*\])*)*)\s*(->|\.)\s*$/;

/** The names in a piece of C, each with the variable or member it stands for. */
export function namesIn(text: string): NamePart[] {
  const parts: NamePart[] = [];
  let end = 0;
  for (const { 0: name, index } of text.matchAll(NAMES)) {
    const before = text.slice(0, index);
    let expression: string | null = /^\d/.test(name) || /^\s*\(/.test(text.slice(index + name.length)) ? null : name;
    if (expression !== null && /(?:->|\.)\s*$/.test(before)) {
      const way = WAY.exec(before);
      const whole = way !== null && !/(?:->|[.\])])\s*$/.test(before.slice(0, way.index));
      expression = whole ? `${way[1]}${way[2]}${name}`.replace(/\s+/g, '') : null;
    }
    if (index > end) {
      parts.push({ text: text.slice(end, index), expression: null });
    }
    parts.push({ text: name, expression });
    end = index + name.length;
  }
  if (end < text.length) {
    parts.push({ text: text.slice(end), expression: null });
  }
  return parts;
}

export const isAssemblyFile = (file: string): boolean => /\.(asm|inc)$/i.test(file);

/** In assembly only comments and texts stand out. */
const colourAsm = (source: string): Span[][] =>
  source.split('\n').map((line) => {
    const spans: Span[] = [];
    for (const [token] of line.matchAll(/;.*|"(?:\\.|[^"\\])*"?|'(?:\\.|[^'\\])'|[^;"']+|./g)) {
      const kind = token[0] === ';' ? 'comment' : token[0] === '"' || (token[0] === "'" && token.length > 1) ? 'text' : 'plain';
      const last = spans.at(-1);
      if (last?.kind === kind) {
        last.text += token;
      } else {
        spans.push({ kind, text: token });
      }
    }
    return spans;
  });

export const colourSource = (file: string, source: string): Span[][] => (isAssemblyFile(file) ? colourAsm(source) : colourC(source));

export function colourAssembly(text: string): { name: string; operands: string } {
  const end = text.search(/\s/);
  return end < 0 ? { name: text, operands: '' } : { name: text.slice(0, end), operands: text.slice(end).trim() };
}
