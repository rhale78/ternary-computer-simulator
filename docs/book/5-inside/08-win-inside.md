# 8. WIN from the inside

**Level:** Advanced.
**You need:** [Chapter 6](06-consoles-windows-pins-network.md) (the kernel's window calls) and [Part 2, WIN](../2-using/10-win.md) (what WIN looks like). Reading C.

WIN is the graphical desktop of the TERN-1. It is an **ordinary program** in `C:\BIN`, written in Tern C, with 99 lines of assembly for the innermost loops. It has no privileges that your programs do not have. The window system of a computer is usually a part of the operating system, and mostly invisible; here you can read all of it: about 13,000 lines in `os/bin/win/`, of which 2,080 are the drawings of letters and icons turned into data. This chapter explains the five ideas that make it work, and then follows one mouse click through the whole machine.

**What was not run for this chapter.** WIN draws pictures, and the screen capture used for this book is text. So this chapter has **no screenshots**, and no run output of WIN. Everything below is read from `docs/os/win.md` and the sources, and the file and line facts were checked against the sources of this tree.

## 1. The simple story

A table in a school canteen is crowded with trays. You want to see each tray as if it were alone, but trays overlap. A very tidy waiter does this: nobody puts down or lifts a tray by themselves. They say "this corner of my tray changed". The waiter notes the corners on a list, and when the room is quiet, walks the table from the top tray down and tidies each corner once, using the topmost tray that covers it. WIN is that waiter.

## 2. Idea one: one thing at a time

The main loop of WIN is three lines: **wait for an event, hand it to its window, again**. No second event is looked at before the first one is done. So no part of WIN ever finds another part half finished, and **there are no locks in WIN at all**.

The price is that a window that computes for one second stops all the others for that second. A fully multitasking desktop gives each program a process and sends events as messages. WIN does that only for **terminals**, where the kernel does the work: a program in a terminal is a real process, and its window is a console of the kernel ([chapter 6](06-consoles-windows-pins-network.md#2-windows-as-the-kernel-sees-them)). The other programs of WIN (Files, Notes, Calculator, Paint, Clock, System, Colours) are **not processes**. They are parts of WIN, each with a function that is called when something happens to its window. (A program written with `<gui.h>` can also bring its own window; that one is a process, and `guest.c` talks with it.) This is a trade the designers chose, and it is why the whole program is small.

The wait is in `next_event` (`os/bin/win/event.c`, 137 lines). Its loop, in order:

1. a key waiting? → a key event, return;
2. a mouse change? → a mouse event, return;
3. a repeating button? → an `E_MOVE`, return;
4. otherwise: compute how long to sleep (`timers()`), **paint** whatever is damaged (`paint()`), and **sleep** in `dos_winwait(pause)`.

The sleep is the system call from [chapter 6](06-consoles-windows-pins-network.md): it returns flags when a key, the mouse, a terminal's output, or a change happens. When a flag says "another program had the screen", WIN marks the whole screen damaged. A negative result means "somebody ends us", and WIN leaves.

## 3. Idea two: nobody draws when they like

A window **never draws by itself**. It says "this part of me is no longer right" by calling `window_part()`, and the rectangle goes onto a list of at most 12 (`MOST_DAMAGE`). In `damage()` (`window.c`), two rectangles become one when that costs few extra pixels:

```c
        join(&both, &r);
        more = area_of(&both) - area_of(&damages[i]) - area_of(&r);
        ...
    if (best >= 0 && (least <= 600 || damage_count == MOST_DAMAGE)) {
```

The rectangle `both` is the smallest one that holds the two. `more` is the number of extra pixels it would cover. If the best merge costs 600 pixels or fewer, or the list is full, merge. And the sides are first moved to **multiples of three**, because one tryte holds three pixels, and so a rectangle always consists of whole trytes.

When no event waits, `paint()` empties the list. For each rectangle it goes **from the front window to the back**. The first window that touches the rectangle paints the common part. What is left over is cut into up to four smaller rectangles (`damage_rest` does the cutting, four calls to `damage`), and these go to the next window, and finally to the desktop. Three good effects follow, as `win.md` lists them:

- Each pixel is painted **once**, by the window it belongs to. A window in the back cannot spoil one in front.
- Ten changes between two pictures cost one painting.
- A window needs **no copy of what it covers**. When it goes away its place is damaged and those behind paint themselves again. A copy of each window would take 105,000 trytes for a full screen.

**No flicker.** If the paper were painted first and the letters after, the eye would see an empty field for a moment. So a small part is drawn in rows 684 to 758 of the video memory, below the picture and never shown, and then the finished part is copied. Parts larger than 45,000 pixels are painted directly, because the copy would take longer than it helps. **Moving and scrolling** copy pixels that are already right; only the strip that comes into view is painted.

## 4. Idea three: six pixels in one instruction

The screen is 648 × 486 pixels in fine graphics. A pixel has **three trits**: red, green and blue, each off, half or full, so 27 colours. A tryte (nine trits) holds three pixels, and a word (two trytes) holds six. A row of the picture is 216 trytes.

A letter is kept as a **mask**: a word with 1 in every trit where the letter has ink and 0 elsewhere. The instruction `MSK` multiplies trit by trit, so `mask × colour` is the ink of six pixels at once. The paper under the letter is taken away in the same way. This is the heart of `win_strip` in `os/bin/win/loops.asm`:

```asm
.row:   LD    A, [X]+            ; the mask for the next row of six pixels
        MSK   A, Y               ; only what is also in "keep"
        JEQ   .next              ; nothing in the mask: leave these pixels alone
        LD    C, [D]             ; the six pixels on the screen now
        MOV   E, A
        MSK   E, C               ; the old pixels in these places ...
        SUB   C, E               ; ... go
        LD    E, [B]             ; the colours to paint
        MSK   E, A
        ADD   C, E               ; ... and the new ones come
        ST    [D], C
.next:  ADD   B, B, 2
        ADD   D, D, 216          ; the next row of the picture
        DJNZ  FP, .row
```

Ten instructions for six pixels, and the only branch skips words that have no ink at all. On a binary machine the same job is a bit-mask `(old & ~mask) | (new & mask)`. On this machine, with a mask of 1s and 0s, subtraction and addition do it: `paper - mask*paper + mask*ink`. `MSK` in the instruction set is "tritwise product: a mask trit 1 keeps, 0 clears, -1 negates" ([instruction-set.md](../../toolchain/instruction-set.md)); a mask trit of -1 would negate the colour. It is an example of an instruction that the machine has because the software wanted it.

27 colours are few, so the palette helps: six numbers that text programs hardly use are mixed anew for faces of buttons, shadows, titles and the desktop. Changing the desktop colour takes no painting at all, only a palette write, and that is why Paint has 21 colours and not 27. When WIN ends or another screen is shown, the kernel puts the old palette back.

## 5. Idea four: the program is a table of functions

Each program in WIN has a function that receives events for its window: `W_PAINT`, `W_COMMAND`, `W_GONE`, `W_FOCUS`, and so on. To add a program, `win.md` says: copy `clock.c` (107 lines), write the function, a struct for its data, and an `open` function that calls `window_open()`, add it to the table in `manager.c` and to `win.h`. Two rules: do not draw outside of `W_PAINT`, and give the memory back at `W_GONE`. The main modules, each doing one thing:

| File | Lines | Job |
|---|---|---|
| `window.c` | 877 | the pile of windows, frames, damage, moving and sizing |
| `control.c` | 799 | buttons, check boxes, lists, fields, scroll bars |
| `screen.c` | 595 | drawing inside one part of the screen, the pointer, the colours |
| `event.c` | 137 | waiting for keys, mouse, time and news from the terminals |
| `main.c` | 304 | start and end, and which window gets an event |
| `loops.asm` | 99 | the inner loops: six pixels at a time |
| `art/*` → `art.asm` | 2,080 | letters, icons and pointers, drawn with characters and turned into data by `node os/bin/win/art/make.mjs` |

(Line counts from `wc -l` on this tree.) The programs, Files, Notes (a text editor for up to 100,000 characters), the Calculator (eight decimal digits, exact fractions), Paint (432 × 288 pixels in 21 colours), Clock, Terminal, System and Colours, make up the other files.

## 6. Idea five: files are never lost

WIN uses the rules of the file system ([chapter 7](07-file-system.md#5-the-order-of-writing-and-the-power-cut)): a file is written under another name first and takes the place of the old one when complete. On a full disk the old file stays, a message says why, and the text is still in its window. A read-only file is not overwritten. Closing a window asks when something is not saved. What WIN cannot do is protect against `KILL` from another screen: it has no chance to ask. The screen and the memory come back in any case, because the **kernel** cleans up, not WIN ([chapter 6](06-consoles-windows-pins-network.md#2-windows-as-the-kernel-sees-them), "when the manager ends").

## 7. Following one click

You press the mouse button over "OK" in a window. The reference page `docs/os/win.md` follows the click in ten steps; here they are as a path through **the whole system**, with this book's chapters at each stop.

| # | Where | What happens |
|---|---|---|
| 1 | the browser | the mouse handler in `web/src/screen/ScreenView.tsx` works out the machine pixel under the mouse and sends place and buttons to the simulator ([chapter 12](12-server-and-web.md)) |
| 2 | the simulator | The mouse port holds only one state. If the button goes down and up faster than the machine looks, the second change is held back until the first has been read, so that no click is lost. It sets `PX`, `PY` and `BUTTONS` (ports 35, 34, 38) and pulls interrupt line 3 |
| 3 | the processor | finishes its instruction, saves `EPC` and `EFL`, jumps to the slot for vector -13 ([chapter 3](03-traps-and-system-calls.md#2-the-door-81-slots)) |
| 4 | the kernel | `mouse_interrupt` reads the ports. The screen belongs to a window manager, so the event is noted for it. A change of the buttons goes into a short queue, **with the time it happened**, so that a quick click is not lost while WIN is busy. Then WIN is woken |
| 5 | WIN | was asleep in `dos_winwait()`. `next_event` asks for the mouse with `dos_mouse()`, compares with the last state, finds "left down": `E_DOWN`, or `E_DOUBLE` if the last press was less than 450 ms ago at the same place (`near`, within 4 pixels). The time used is that of the press (`dos_mousetime()`), **not the time at which WIN gets round to it** |
| 6 | WIN | `dispatch` calls `window_at(x, y)`, which goes through the pile from the top and takes the first frame around the point; `window_raise` brings it to the front |
| 7 | WIN | `part_at` says title, menu bar, edge, or the area of the program. The area: the place is counted from its corner from now on, and this window is the `holder`: it gets every movement until the button is up, also outside of its frame |
| 8 | WIN | `controls_mouse` finds "OK", marks it pressed, notes its rectangle as damaged. **Nothing has been drawn yet** |
| 9 | WIN | No other event waits, so `next_event` calls `paint()`, and the button appears pressed in |
| 10 | the button goes up | The same way again. The mouse is still over "OK", so the control calls `send(w, W_COMMAND, number, 0)`, which calls the function of the window. Only now does something happen. If the mouse had moved away before, nothing would |

The exact time in step 5 is a good example of a design decision that crosses layers. A double-click needs two times. If WIN took the time when it got round to the event, a busy WIN would see two slow clicks as one fast one. So the kernel stamps each button change with the time it came, and `dos_mousetime()` tells it. The fix is in a system call, number 91.

## Exercises

1. Why does WIN draw in a hidden area of video memory (rows 684 to 758) and then copy?
2. A rectangle of damage has `left` = 100. Which `left` does `damage()` store?
3. Why does a mask of 1s and 0s let `SUB` and `ADD` do the work of "and" and "or"?
4. Ten windows each call `window_part()` once between two paintings. How many paintings does that cost?
5. What does it mean that WIN has no locks, and when would that break?

**Answers**

1. Because painting paper first and letters after would show an empty field for a moment. The area is below the picture and never shown. The finished part is copied in one go. For parts larger than 45,000 pixels WIN paints directly, because the copy would cost more than it saves.
2. 99: `r.left -= r.left % 3` takes 100 down to a multiple of three (100 % 3 = 1). A rectangle's sides are moved to whole trytes, so the copy needs no shifting.
3. Where the mask is 1 the value passes through `MSK`, and where it is 0 it becomes 0. `old - mask*old` clears exactly the masked trits, and `+ mask*new` puts the new ones there. In binary the same is `(old & ~mask) | (new & mask)`. The ternary version uses the arithmetic the processor does well, with no inverse of the mask needed.
4. One. The ten rectangles go on the list (merged where cheap, at most 12), and `paint()` runs when no event waits, once.
5. Only one event is handled at a time, and a window's function runs to the end before the next event is looked at, so no part of WIN is half done when another runs. It would break if a second thread or process called into WIN's data. It does not happen, because the programs in WIN are not processes, and terminals are separated by the kernel.

Next: [9. The compiler](09-compiler.md).
