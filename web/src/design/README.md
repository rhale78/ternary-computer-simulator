# Shared controls

Import from `../design`. Everything is keyboard operable, uses only tokens, and works on both grounds:
put class `on-board` (green) or `on-film` (paper) on the container and use `--text`, `--text-dim`, `--line`,
`--line-strong`, `--well`, `--accent-text`, `--error-text` and `--t-plus --t-zero --t-minus --t-floating --t-conflict`
inside it, `--focus` for focus rings. These names change with the ground; the raw tokens (`--silk`, `--ink`, ...) do not.

| Control | Use |
|---|---|
| `Button` | `variant` plain, main (gold, one per place), quiet, danger; `size` s, m; `icon`, `pressed`, `tip` |
| `IconButton` | `label` (name and tooltip), `icon` |
| `Toggle` | `checked onChange label help` |
| `Choice` | 2 to 5 options side by side: `label value onChange options=[{value,label,tip}]` |
| `Select` | many options: `label value onChange options showLabel` |
| `Menu` | button with commands: `trigger items=[{id,label,help,keys,checked,onSelect}, 'line']` |
| `Popover` | button with any sheet: `children={(close) => ...}` |
| `Slider` | `label value onChange min max step valueText marks` |
| `ClockSlider` | `hz onChange`; 0 is as fast as possible |
| `NumberField` | reads 42, 0t1T0, 0t+-0, 0z01M, 0x1F, 'x'; `width` in trits, `format`, `resolve` for symbols |
| `TritText` | `value` a number or "+0-~!"; `width`, `group` |
| `ValueText` | one value, `format` decimal, trits or base27; the tooltip shows all three |
| `Changed` | gold underline that fades when `value` changes |
| `Slot` | room of fixed width for a live value: `ch align`; nothing behind it moves. `decimalRoom(trits)` says how much a number needs |
| `Panel` | sheet with header: `title actions ground scroll flush` |
| `Empty` | what to say where there is nothing yet |
| `Split` | draggable panes: `direction sizes onSizes min` |
| `Tabs` | `tabs=[{id,label,content}] value onChange actions`; only the open tab is mounted |
| `Dialog` | `open onClose title actions wide` |
| `Tooltip` | explains any element; controls have `tip`; plain elements may use `data-tip` |
| `toast(...)` | `{ text, level, action }` or a string, callable from anywhere |
| `KeyHint` | `keys="Ctrl+Alt"` |

Helpers: `parseNumber formatValue formatTrits formatBase27 toTrits wrap maxOf formatHz classes`.

Icons: `import { PlayIcon } from '@phosphor-icons/react/dist/csr/Play'`, 16 px, one file per icon so that development
stays fast. Views fill their pane: make the root element `height: 100%`.

## Inside the frame

- `PaneActions` from `../app/Workspace` puts a view's main controls into the header of its pane, beside its name. Use it
  instead of a second header.
- `useSettings` from `../app/settings` has the user's `numberFormat`; `changeSettings({...})` saves a change.
- `useNavigation` from `../app/navigation`: `show(view)`, `showCircuit(path, inside)`, `showCode(address, language)`,
  `select(...)`. `circuitVisit` changes with every request to move the camera, also for the same path; `circuitInside`
  asks for the transistors of a gate instead of the gate among its neighbours.
- Browser storage goes through `load` and `save` in `../app/storage`, never directly; a test checks it. Anything the
  user did not ask for needs `allows(category)` from `../app/consent`.
- The character ROM of the screen: `characterRom()`, `glyphRows(code)`, `glyphPixels(code)` in `../screen/glyphs`.
