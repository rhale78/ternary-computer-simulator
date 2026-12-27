import { describe, expect, it } from 'vitest';
import { Keyboard, type KeyInput, type KeyMessage } from './keyboard';

const press = (code: string, key: string, more: Partial<KeyInput> = {}): KeyInput => ({
  type: 'keydown', code, key, repeat: false, shiftKey: false, ctrlKey: false, altKey: false, metaKey: false, altGraph: false, isComposing: false, ...more,
});
const release = (code: string, key: string, more: Partial<KeyInput> = {}): KeyInput => ({ ...press(code, key, more), type: 'keyup' });

function type(...events: KeyInput[]): { sent: string[]; results: string[]; keyboard: Keyboard } {
  const sent: string[] = [];
  const keyboard = new Keyboard((message: KeyMessage) => {
    const mods = `${message.shift ? 'S' : ''}${message.ctrl ? 'C' : ''}${message.alt ? 'A' : ''}`;
    sent.push(`${message.down ? '+' : '-'}${message.code}${message.char ? `:${String.fromCodePoint(message.char)}` : ''}${mods && ` ${mods}`}`);
  });
  const results = events.map((event) => keyboard.handle(event));
  return { sent, results, keyboard };
}

describe('Keyboard', () => {
  it.each<[string, KeyInput, string]>([
    ['a letter', press('KeyA', 'a'), '+65:a'],
    ['a capital', press('KeyA', 'A', { shiftKey: true }), '+65:A S'],
    ['a digit', press('Digit1', '1'), '+49:1'],
    ['a shifted digit', press('Digit1', '!', { shiftKey: true }), '+49:! S'],
    ['Enter', press('Enter', 'Enter'), '+13:\r'],
    ['Backspace', press('Backspace', 'Backspace'), '+8:\b'],
    ['Tab', press('Tab', 'Tab'), '+9:\t'],
    ['Escape', press('Escape', 'Escape'), '+27:\x1b'],
    ['Space', press('Space', ' '), '+32: '],
    ['an arrow', press('ArrowLeft', 'ArrowLeft'), '+37'],
    ['Delete', press('Delete', 'Delete'), '+46'],
    ['F1', press('F1', 'F1'), '+96'],
    ['F12', press('F12', 'F12'), '+107'],
    ['minus', press('Minus', '-'), '+108:-'],
    ['slash', press('Slash', '/'), '+118:/'],
    ['Alt with F2', press('F2', 'F2', { altKey: true }), '+97 A'],
    ['Ctrl with C', press('KeyC', 'c', { ctrlKey: true }), '+67:c C'],
    ['a number pad digit', press('Numpad7', '7'), '+55:7'],
    ['the number pad without NumLock', press('Numpad7', 'Home'), '+36'],
    ['number pad Enter', press('NumpadEnter', 'Enter'), '+13:\r'],
    ['the key beside the left Shift on European keyboards', press('IntlBackslash', '<'), '+112:<'],
  ])('sends %s', (_, event, expected) => {
    expect(type(event).sent).toEqual([expected]);
  });

  it('follows the printed letters of other layouts, and the position of the other keys', () => {
    // German Z stands where the American Y is; French digits need Shift.
    expect(type(press('KeyY', 'z', { ctrlKey: true })).sent).toEqual(['+90:z C']);
    expect(type(press('Digit1', '&')).sent).toEqual(['+49:&']);
    expect(type(press('Semicolon', 'ö')).sent).toEqual(['+113:ö']);
    // A Russian layout has no Latin letter to follow.
    expect(type(press('KeyA', 'ф')).sent).toEqual(['+65:ф']);
  });

  it('releases the key it pressed, even when Shift changed in between', () => {
    const { sent } = type(press('ShiftLeft', 'Shift', { shiftKey: true }), press('KeyA', 'A', { shiftKey: true }), release('ShiftLeft', 'Shift'), release('KeyA', 'a'));
    expect(sent).toEqual(['+16 S', '+65:A S', '-16', '-65']);
  });

  it('repeats keys but not modifiers', () => {
    const { sent } = type(press('KeyA', 'a'), press('KeyA', 'a', { repeat: true }), press('ShiftLeft', 'Shift', { shiftKey: true }), press('ShiftLeft', 'Shift', { shiftKey: true, repeat: true }));
    expect(sent).toEqual(['+65:a', '+65:a', '+16 S']);
  });

  it('treats AltGr as part of the character, not as Ctrl and Alt', () => {
    // Windows reports a left Ctrl first and AltGraph right after it.
    const both = { ctrlKey: true, altKey: true, altGraph: true };
    const { sent, results } = type(
      press('ControlLeft', 'Control', { ctrlKey: true }),
      press('AltRight', 'AltGraph', both),
      press('KeyQ', '@', both),
      release('KeyQ', '@', both),
      release('ControlLeft', 'Control', { altGraph: true }),
      release('AltRight', 'AltGraph'),
    );
    expect(sent).toEqual(['+17 C', '-17', '+81:@', '-81']);
    expect(results).not.toContain('leave');
  });

  it('leaves dead keys and input methods to the browser and takes the finished character', () => {
    const { sent, results, keyboard } = type(press('Quote', 'Dead'), press('KeyE', 'é'), press('KeyA', 'Process'), press('KeyA', 'a', { isComposing: true }));
    expect(sent).toEqual(['+69:é']);
    expect(results).toEqual(['pass', 'taken', 'pass', 'pass']);
    keyboard.releaseAll();
    expect(sent).toEqual(['+69:é', '-69']);
  });

  it('lets go with Ctrl+Alt and releases everything that is down', () => {
    const { sent, results, keyboard } = type(press('KeyA', 'a'), press('ControlLeft', 'Control', { ctrlKey: true }), press('AltLeft', 'Alt', { ctrlKey: true, altKey: true }));
    expect(results).toEqual(['taken', 'taken', 'leave']);
    keyboard.releaseAll();
    expect(sent).toEqual(['+65:a', '+17 C', '-65', '-17']);
  });

  it('leaves copy, paste and unknown keys alone', () => {
    const mods = { ctrlKey: true, shiftKey: true };
    expect(type(press('KeyC', 'C', mods)).results).toEqual(['copy']);
    expect(type(press('KeyV', 'V', mods)).results).toEqual(['pass']);
    expect(type(press('Insert', 'Insert', { shiftKey: true })).results).toEqual(['pass']);
    expect(type(press('MediaPlayPause', 'MediaPlayPause')).results).toEqual(['pass']);
    expect(type(press('KeyV', 'V', mods)).sent).toEqual([]);
  });

  it('sends the printed punctuation of a layout that has it on a letter key', () => {
    // French comma on M, Dvorak quote on Q: Ctrl with that key must not become Ctrl+Q.
    expect(type(press('KeyM', ',')).sent).toEqual(['+116:,']);
    expect(type(press('KeyQ', "'", { ctrlKey: true })).sent).toEqual(["+114:' C"]);
    expect(type(press('KeyQ', '"', { shiftKey: true })).sent).toEqual(['+114:" S']);
  });

  it('keeps Shift down while the other Shift is still held', () => {
    const held = { shiftKey: true };
    const { sent } = type(press('ShiftLeft', 'Shift', held), press('ShiftRight', 'Shift', held), release('ShiftLeft', 'Shift', held), press('KeyA', 'A', held), release('ShiftRight', 'Shift'));
    expect(sent).toEqual(['+16 S', '+65:A S', '-16']);
  });

  it('notices a modifier whose release went to another window', () => {
    const { sent } = type(press('ShiftLeft', 'Shift', { shiftKey: true }), press('ControlLeft', 'Control', { shiftKey: true, ctrlKey: true }), press('KeyA', 'a'));
    expect(sent).toEqual(['+16 S', '+17 SC', '-16', '-17', '+65:a']);
  });

  it('leaves shortcuts with the Windows or Command key to the browser and lets go of what they swallow', () => {
    const command = { metaKey: true };
    const { sent, results } = type(press('KeyB', 'b'), press('MetaLeft', 'Meta', command), press('KeyV', 'v', command), release('MetaLeft', 'Meta'));
    // A Mac never reports the release of a letter that was down together with Command.
    expect(sent).toEqual(['+66:b', '-66']);
    expect(results.slice(1)).toEqual(['pass', 'pass', 'pass']);
  });

  it('understands on-screen keyboards, which name the key but not its place', () => {
    expect(type(press('', 'Backspace'), release('', 'Backspace')).sent).toEqual(['+8:\b', '-8']);
    expect(type(press('', 'ArrowUp')).sent).toEqual(['+38']);
  });

  it('forgets nothing when two unplaced keys are down together', () => {
    const { sent, keyboard } = type(press('', 'Enter'), press('', 'Tab'));
    keyboard.releaseAll();
    expect(sent).toEqual(['+13:\r', '+9:\t', '-13', '-9']);
  });
});
