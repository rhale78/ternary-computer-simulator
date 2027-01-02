// Programs in the book: a little colour, the copy button, and what to type to try them in the machine.
import { tag } from './html.mjs';

const NAMES = { __proto__: null, tercet: 'Tercet', c: 'C', asm: 'Assembly', basic: 'BASIC', python: 'Python', csharp: 'C#', ts: 'TypeScript', json: 'JSON', bash: 'Shell', verilog: 'Verilog', diff: 'Changes', markdown: 'Markdown', html: 'HTML', bat: 'Batch file' };
export const LANGUAGES = [...Object.keys(NAMES), 'text', 'mermaid', ''];
const ENDINGS = { __proto__: null, bas: 'basic', c: 'c', h: 'c', asm: 'asm', tct: 'tercet', py: 'python', bat: 'bat', txt: 'text', md: 'markdown', mjs: 'ts', csv: 'text' };
export const languageOf = (name) => ENDINGS[/\.(\w+)$/.exec(name)?.[1].toLowerCase()];

const words = (text) => new Set(text.split(' '));
const C_WORDS = 'if else for while do return break continue switch case default struct union enum typedef sizeof static const extern void int char float double long short goto trit branch negative zero positive include define ifdef ifndef endif';
const KEYWORDS = {
  __proto__: null,
  tercet: words('let var fun if else elif for in while match say ask return and or not yes no maybe nothing class role choice try catch fail always live on when once together defer import use true break continue is as to by until with new self super erase table packed assert'),
  c: words(C_WORDS),
  csharp: words(`${C_WORDS} public private class using namespace new foreach string bool null true false readonly sealed override internal protected`),
  ts: words('const let var function return if else for while import export from new class interface type await async true false null undefined'),
  python: words('def return if elif else for in while import from as class and or not True False None with try except raise pass lambda print yield break continue'),
  basic: words('PRINT INPUT LET IF THEN ELSE ELSEIF END FOR TO STEP NEXT WHILE WEND DO LOOP UNTIL SUB FUNCTION CALL DIM DATA READ RESTORE GOTO GOSUB RETURN SELECT CASE BRANCH NEGATIVE ZERO POSITIVE SCREEN LINE CIRCLE PSET PLAY SOUND OPEN CLOSE AS REM AND OR NOT SHARED CONST TYPE USING LOCATE COLOR CLS EXIT ON ERROR'),
};
const COMMENT = { __proto__: null, tercet: '//[^\\n]*|#[^\\n]*', c: '//[^\\n]*|/\\*[\\s\\S]*?\\*/', csharp: '//[^\\n]*|/\\*[\\s\\S]*?\\*/', ts: '//[^\\n]*|/\\*[\\s\\S]*?\\*/', verilog: '//[^\\n]*', python: '#[^\\n]*', bash: '#[^\\n]*', asm: ';[^\\n]*', basic: "'[^\\n]*|\\bREM\\b[^\\n]*" };

function coloured(text, lang) {
  if (!COMMENT[lang]) {
    return text;
  }
  const quote = lang === 'basic' ? '"[^"\\n]*"' : '"(?:[^"\\\\\\n]|\\\\.)*"|\'(?:[^\'\\\\\\n]|\\\\.)*\'';
  const pattern = new RegExp(`(${lang === 'tercet' ? COMMENT.tercet.split('|')[0] : COMMENT[lang]})|(${quote})|([A-Za-z_]\\w*)`, 'g');
  const made = [];
  let at = 0;
  for (const match of text.matchAll(pattern)) {
    const [whole, comment, string, word] = match;
    const kind = comment ? 'c' : string ? 's' : KEYWORDS[lang]?.has(word) ? 'k' : null;
    made.push(text.slice(at, match.index), kind ? tag('span', { class: kind }, whole) : whole);
    at = match.index + whole.length;
  }
  return [...made, text.slice(at)];
}

const PROMPT = /^([A-Z]:\\[^>\n]*>)(.*)$/;

/** How to run a program of this language, when its file has this name. */
export function commandsFor(name) {
  const [, stem, ending] = /^(.+)\.(\w+)$/.exec(name);
  return { __proto__: null, BAS: [`BASIC ${name}`], C: [`CC ${name}`, stem], ASM: [`ASM ${name}`, stem], TCT: [`TCT /R ${name}`] }[ending.toUpperCase()] ?? null;
}

/** A whole program, or only a piece of one? A piece gets no "Try it". */
const isWhole = {
  __proto__: null,
  c: (text) => /\bmain\s*\(/.test(text),
  asm: (text) => /^\s*(_start|main)\s*:/m.test(text),
  basic: (text) => /^\s*(\d+\s+)?(PRINT|SCREEN|INPUT)\b/m.test(text),
  tercet: (text) => /^\s*say\b/m.test(text),
};
const TRIAL = { c: 'TRY.C', asm: 'TRY.ASM', basic: 'TRY.BAS', tercet: 'TRY.TCT' };

export function codeHtml({ lang: named, info, text }, { fileOf = () => null, complain = () => {} } = {}) {
  const lang = LANGUAGES.includes(named) ? named || 'text' : 'text';
  if (!LANGUAGES.includes(named)) {
    complain(`the language "${named}" of this code is not known; known are ${LANGUAGES.filter(Boolean).join(', ')}`);
  }
  const given = /^file=([A-Z0-9_]{1,8}\.[A-Z0-9]{1,3})$/.exec(info)?.[1];
  if (info !== '' && !given) {
    complain(`"${info}" behind the language is not known; write file=NAME.BAS, with a name of at most 8 letters and 3 behind the dot`);
  }
  const file = given ?? fileOf(text);
  const typed = lang === 'text' ? text.split('\n').map((line) => PROMPT.exec(line)?.[2].trim()).filter(Boolean) : [];
  const inside = typed.length === 0 ? coloured(text, lang) : text.split('\n').map((line, i) => {
    const [, prompt, command] = PROMPT.exec(line) ?? [];
    return [i === 0 ? '' : '\n', command?.trim() ? [prompt, tag('b', {}, command)] : line];
  });
  // Frames and arrows are not in the font of the book; one font for all of them keeps the lines straight.
  const art = /[\u2190-\u2bff]/.test(text) ? ' art' : '';
  // For the printer only, see the end of book.css: about 70 characters fit beside each other on a page, and about 40 lines below each other.
  const lines = text.split('\n');
  const columns = Math.max(...lines.map((line) => [...line].length));
  const paper = `${columns <= 70 ? '' : columns <= 84 ? ' c84' : columns <= 100 ? ' c100' : ' c120'}${lines.length > 40 ? ' long' : ''}`;
  const title = NAMES[lang];
  const oneCommand = lang === 'text' && /^[A-Z][A-Z0-9]*( [^\n]*)?$/.test(text);
  const copies = title !== undefined || typed.length > 0 || oneCommand;
  const head = copies && tag('div', { class: 'code-head' },
    tag('span', {}, typed.length ? 'At the prompt' : (title ?? 'Type this'), file && [' ', tag('b', {}, file)]),
    tag('button', { type: 'button', class: 'copy needs-js', 'data-copy': typed.length ? typed.join('\n') : null }, 'Copy', tag('span', { class: 'unseen' }, typed.length ? ' the commands' : ' this text')));
  const name = file && commandsFor(file) ? file : isWhole[lang]?.(text) ? TRIAL[lang] : null;
  return tag('div', { class: 'code' }, head, tag('pre', { class: `${lang}${art}${paper}` }, tag('code', {}, inside)), name && tryIt(name));
}

function tryIt(name) {
  const typed = ['H:', ...commandsFor(name)];
  const b = (words) => tag('b', {}, words);
  const code = (words) => tag('code', {}, words);
  return tag('details', { class: 'try-code' }, tag('summary', {}, 'Try it in the machine'),
    tag('ol', {},
      tag('li', {}, 'Copy the program. On the web page of the machine open ', b('Files'), ', choose ', b('New text file'), ' on drive H and call it ', code(name), '. Paste the program there and save it with Ctrl+S.'),
      tag('li', {}, 'What to type on the screen of the machine, with Enter after each line:', tag('pre', { class: 'type' }, code(typed.join('\n'))))),
    tag('p', {}, 'Or write it by hand in the machine: ', code(`EDIT ${name}`), ', and F5 runs it.'));
}
