# 6. Consoles, windows, pins and the network

**Level:** Advanced.
**You need:** [Chapters 2 and 3](03-traps-and-system-calls.md) (sleeping, waking, interrupts). [Part 3, C 4](../3-programming/c-4-hardware.md) used the pins and the network from a program; this chapter shows what stands behind those calls.

An ordinary program may not use ports ([chapter 3](03-traps-and-system-calls.md#the-harmless-forbidden-instruction)), and two programs could not know about each other if they did. So everything that is shared, the screens, the keyboard, the pins, the network, goes through the kernel, and the kernel has a **rule for each**: who may use it, what happens when two want it, what happens when the user ends. All four follow the same pattern. Look for it as you read: **a thing belongs to the first program that uses it, until that program ends**, or **a thing has a queue and an interrupt handler, and the program sleeps on the queue**.

## 1. Consoles

TernDOS has **three consoles**, one for each screen (Alt+F1 to Alt+F3), and nine more consoles for windows (numbered 3 to 11). A console is a `struct console` in the kernel with a text page of 80 × 25 cells.

- A **cell** is one word: the character plus 19,683 × the attribute (colours, and so on).
- The text page of screen `n` is at `VRAM + 75452 + 4374·n`. With `VRAM` = 1,594,323 the first one is at 1,669,775. During a long output it slides through the free memory in front of that, so that a scroll is a new number for the video chip and not a copy of the whole screen ([kernel.md](../../os/kernel.md#consoles-keyboard-mouse)).
- Graphics mode has one picture of 243 × 162 at `VRAM + 19683`; fine graphics one of 648 × 486 at `VRAM - 88573`. A console in such a mode shows the picture instead of its text. There is only **one picture memory**: `painter` in `console.c` names the console whose picture is in it. A program in graphics mode can ask for a second picture in the room of the fine one and draw there out of sight ([kernel.md](../../os/kernel.md), `con_flip`).
- The console on the screen is the **active** console. A process belongs to one console, and its children inherit it. What a process writes to an inactive console goes to that console's page, which is shown when you switch to it.

**Text output** (`con_write` → `put_text`) understands control characters (`\n \r \b \t \a ESC`; `\a` is a bell of 880 Hz for 10 ticks), and a subset of the ANSI escape sequences: cursor moves, position, clear screen and line, save and restore cursor, hide and show cursor, and colours (`ESC [ … m` with the codes 0, 1, 2, 4, 5, 7, 22, 24, 25, 27, 30–37, 39, 40–47, 49, 90–97, 100–107). The same ANSI text that works on a terminal on another system works here, which is the reason: a program written for a terminal prints, and a screen appears.

`con_write` draws text in chunks of 2,187 trytes and, between chunks, may `yield()`. That keeps a program that prints a megabyte from holding the whole machine, because the kernel is not preemptive ([chapter 2](02-processes-and-scheduling.md#6-the-kernel-is-not-preemptive)). A lock for each screen (`screen1` to `screen3`) keeps one chunk unbroken.

**Line editing is in the kernel.** When a program reads from the console, `line.c` collects a whole line (at most `LINEMAX` = 243 trytes) with the editing keys: arrows, Home, End, Insert, Delete, Backspace, Esc to clear, Up and Down for the last `HISTORY` = 16 lines. The line is echoed, and the program gets it when the user presses Enter. Ctrl+Z on an empty line is end-of-file, and Ctrl+C gives `E_INTR`. This is the reason a program written with `gets()` has command-line history for free, and it is also why a program that reads single keys (`dos_readkey`) bypasses it: it reads from a queue of `KEYQ` = 81 key events per console.

When that queue is full, the **keyboard interrupt stalls**: it stops accepting keys until the reader has taken one. That is a deliberate design: it is better to make the keyboard wait than to lose a key. One exception exists: while the queue is full, if Ctrl or Alt is held, the timer's `kbd_tick` throws the typed-ahead keys away, so that Ctrl+C and the Alt keys can never be locked out by a program that does not read.

**Ctrl+C** (`stop_programs` in `kbd.c`) marks as killed the programs of the active console that are not background programs and not parents of a running foreground child (the child is the one to stop). `SYSTEM` is never killed. A killed program ends at its next return to program code ([chapter 3](03-traps-and-system-calls.md#6-before_user)) and prints `^C`.

**Panic.** `panic(message, value)` in `console.c` writes `Kernel panic: message value` and `The system has stopped.` in white on dark red at the cursor of the active screen, writes `PANIC: message value` to the debug port, and halts. A fault inside the kernel ends in a panic; so do `Kernel stack overflow in process`, `Lock taken twice by process` and `An ended process came back`.

## 2. Windows, as the kernel sees them

A window console is a console whose text page lies in **ordinary memory**, 4,000 trytes (`PAGE_SIZE` in `window.c`: 80 × 25 cells of one word, two trytes each), and only 1 to 80 columns and 1 to 25 rows of it are visible. The program in it notices nothing: it prints, asks for the size, or writes into the page, as it would on a screen. One program, the **window manager**, makes the windows and copies what they show to its own screen. In this system the manager is WIN or DESK. What the kernel does for the manager is stated in the header of `os/kernel/window.c`:

1. It brings keys and the mouse **straight to the program** in the window that has the focus, without waking the manager.
2. It says when there is something new to copy, **without waking the manager for every character**.
3. It cleans up when the manager ends, however that happens.

The system calls for it are numbers 46 to 52 and 63 to 65 ([chapter 15](15-index.md#system-calls)). The reference page `docs/os/desk.md` has the table; in short: `winopen` makes a window and returns its number, `winclose` ends the programs in it, `winsize`, `winfocus` and `winkeys` (up to 27 keys that always go to the manager) set the layout, `wininfo` returns the page address, size, cursor, the rows printed since the last call, and the front program, and `winwait(ms)` **sleeps until there is news** and returns flags: 1 a key or the mouse, 3 output in a window, 9 a window or program started or ended, 27 another program wrote to the manager's screen.

The central idea is **two kinds of news**. What a program *printed* is certain, and the kernel knows the rows. But a program that knows the address of its page may *write there directly* without telling anyone. So whenever such a program has run (`note_run` in `sched.c` checks the field `uses`), something **may** be new, and the manager says how patient it wants to be about that second kind. The constants `FRAME` = 3 ticks (while programs are busy) and `FRAME_IDLE` = 2 (when the processor has nothing else to do) set the rhythm: the manager looks every 20 to 30 ms. `pick_next` calls `win_early()` just before it would choose IDLE ([chapter 2](02-processes-and-scheduling.md#5-the-scheduler)), because then the update costs nothing.

Rules to remember:

- **One manager per screen.** A second `winopen` from another program gets `E_DENIED`, as does one from a background program. A program in a window may open another window for a program it is about to start (this is how the file manager opens an editor), and then the manager learns of the window through the `WIN_CHANGE` flag.
- **Pages must outlive programs.** The pages belong to process 1 (`SYSTEM = 1` in `window.c`). When the opener takes back a window that the manager still shows, the page is not freed at once: it stays until the manager has asked about the window and heard `E_NOTFOUND`, or until the manager ends (`UNNOTICED`). Otherwise the manager would read memory that the page guard no longer lets it use ([chapter 4](04-memory-and-protection.md#5-the-page-guard)).
- **A program that does not read its 81 queued keys for half a second** has newly typed keys dropped, so that the manager's keys still arrive.
- When the manager ends, for whatever reason, all its windows are closed and the programs in them are ended.

[Chapter 8](08-win-inside.md) shows the other side: how WIN uses these seven calls.

## 3. Pins and counters

The processor board has a **pin chip**, U18, with 18 pins in two banks, and a **counter chip**, U17, with three counters ([hardware page](../../hardware/pins-and-counters.md)). `os/kernel/pins.c` (278 lines) is what lets two programs use them without knowing of each other. The rule is in its first lines:

> a pin or a counter belongs to the **first program that uses it**, until that program ends. Everybody may look.

The state is one array, `owner[NPIN + NCOUNTER]` (21 entries): the pid of the owner, or 0. The function `take(first, which)` is the whole access check: for every pin whose trit is set in `which`, if it has another owner, return 0 (and the call returns `E_DENIED`); otherwise **mark all of them as this program's**. Two programs asking for different pins never meet. `pins_read` needs no `take`: reading changes nothing.

**All 18 pins are one word**, a trit each: pin *i* of bank A is trit *i*, pin *i* of bank B is trit 9 + *i*. `pins_write(which, levels)` has a mask, `which`, and the levels: only the pins named in the mask change. The helper `mix` combines the old word with the new under the mask using the ternary operators `@` and `+` of Tern C ([Part 3](../3-programming/c-2-ternary-c.md)). A trit has three values, so a pin has three modes: `+` output, `-` input, `0` leave alone. This is why `pins_mode` can set a few pins and leave the others as they are, in one call.

**Waiting.** `pins_wait(which, ms)` sleeps until one of the pins changes, for at most `ms` milliseconds (or for ever, when negative), and returns `+` for every pin that changed. The structure is worth reading, because it is the pattern for every device that can wait:

```c
    int f = irq_off();
    while ((changed = pin_in(CHANGED) @ which) == 0 && ticks < until && result == 0) {
        pin_out(ENABLE, pin_in(ENABLE) | which);       /* switch the interrupt on */
        current->wake_at = until;
        result = sleep_on(&pin_news, 1);              /* sleep, interruptibly */
        current->wake_at = 0;
    }
    pin_out(ENABLE, mix(pin_in(ENABLE), which, 0));     /* switch it off again */
    ...
```

Test and sleep with interrupts off (no lost wake-up), the interrupt **enabled only while somebody waits**, and the time limit as `wake_at` so that the timer wakes the sleeper. The interrupt handler is as small as it can be:

```c
void pins_interrupt(void)
{
    pin_out(ENABLE, 0);
    wakeup(&pin_news);
}
```

It switches the interrupt off and wakes everybody. What has happened **stays in the chip** (the `CHANGED` register) until the waiting program looks. The source says why: "Until it looks, no pin asks again: a loose contact must not stop the machine." A bouncing contact that changes a thousand times produces **one** interrupt, and the program that waits sees one change. Counters follow the same design: `counter_wait` returns 1 when the counter has come to its end, 0 when the time is over, `E_FAILED` when it stands still and will never get there.

**Cleanup.** When the program ends, `pins_leave(pid)` puts everything it owned back as after a reset: its pins become inputs with their interrupt off and level 0, and its counters are stopped. The next program finds the chip as it would after power-on.

## 4. The network

The network chip, U16, joins up to 13 computers. The reference page `docs/hardware/network.md` tells it in four layers: the wire and chip (a **frame**, up to 363 trytes and a check tryte), the **kernel** (a **datagram** with a port), the library (a reliable **stream**), and the programs `NET` and `PING`. This chapter is the kernel layer, `os/kernel/net.c`. TCP/IP, which uses the same frames at port 4, is in `inet.c` ([kernel.md](../../os/kernel.md#tcpip-in-the-kernel)).

A frame carries one datagram. Its first four trytes are addresses, the rest is the program's data:

```text
   [0] to station   [1] from station   [2] to port   [3] from port   [4...] data
```

A **station** is a computer; a **port** is a mailbox of a program in it. Station 0 stands for everybody. **Port 1 belongs to the kernel itself**, which answers `PING` and the question *who is there*: so a computer where nobody is typing can still be found. Nothing here promises that a datagram arrives. A program that needs "everything, once, in order" uses the stream layer in `<net.h>`, built on top.

The tables are small and fixed:

| Constant | Value | Meaning |
|---|---|---|
| `NPORT` | 9 | open ports in the whole system |
| `QUEUE` | 9 | datagrams waiting at one port |
| `NPACKET` | 54 | packets in the system, all queues together |
| `SPARE` | 18 | packets always kept for what arrives |
| `FRAME` | 364 | the longest frame with its check tryte |
| `FIRST_FREE` | 101 | ports above this go to programs that do not care about the number |

Received frames are packets in the queue of a port; frames to send are packets in one queue for all. **The interrupt handler works on both queues**, so every other piece of code touches them only with interrupts off. This is the rule from [chapter 2](02-processes-and-scheduling.md#6-the-kernel-is-not-preemptive) again: the kernel needs no lock against other processes, but it does against the interrupt, and a lock against an interrupt is "turn interrupts off". The 18 spare packets are a quiet piece of design. A kernel that gave every packet to a sender could run out of buffers while frames arrive, and an arriving frame would be dropped. By reserving 18, **the receive side can always get a buffer**, however busy the senders are.

The interrupt line is 6 (vector -16), with two reasons: `LISTEN` (a received frame waits in the chip) and `TELL` (the sender is at rest, so the next frame may go). Both are switched on only while there is a reason, as with the pins.

Why not use the serial port and a program? Because a serial port asks the processor for attention with every tryte. The network chip takes the whole frame, and the processor deals with it once. That is the sentence with which the hardware page opens, and it is the reason why the kernel can do all the work of a datagram in an interrupt handler of a few dozen lines.

**What was run.** `PINS1` of Part 3 ran as written, and `PING` and `TRACERT` between joined machines behaved as [the network chapter](../3-programming/internet.md) prints them. The rest was read from the sources and the reference pages; the hardware pages hold measured runs.

## Exercises

1. Two programs call `pins_mode` on pin 3, one after the other. What does the second get, and why does the first not need to ask for permission?
2. Why does `pins_wait` switch the pin interrupt on only while a program waits?
3. A program prints 100,000 characters to the screen. Why does the machine still answer Ctrl+C?
4. Why does the kernel reserve 18 packets "for what arrives"?
5. A window manager does `winwait(200)` and the call returns 3. What happened?

**Answers**

1. `E_DENIED`. The first call marked pin 3 as its own in `owner[]` and nothing was asked: the rule is "the first program that uses a pin gets it". The second program finds another pid in `owner[3]`, `take` returns 0.
2. A pin that changes would cause an interrupt every time, and a bouncing contact could ask a thousand times in a millisecond. With the interrupt on only during a wait, and switched off in the handler, one change costs one interrupt, and nobody waiting means no interrupts at all.
3. `con_write` yields between chunks of 2,187 trytes, so other processes run; and Ctrl+C is handled by the keyboard interrupt (`stop_programs`), which marks the program killed. The kill is carried out at the next `before_user()`.
4. If senders could take every packet, a frame that arrives while all are in use would have no buffer and would be lost. The reserve makes sure that receiving is never starved by sending.
5. Flag 3 means "output in a window": some program in a window printed, and the manager should look at the rows that `wininfo` reports. (The flags are sums, 1, 3, 9, 27, from `os/lib/sys.h`.)

Next: [7. The file system, sector by sector](07-file-system.md).
