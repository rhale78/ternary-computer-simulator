# Watching the machine

TernarySim shows one moment at eight depths at once. This page explains each view and ends with a walk that follows one instruction from its fetch to the register.

## The depth rail

The rail on the left is a core sample through the computer: eight bands from glass to silicon. Each band has the name of its level and one live line.

| Band | Opens | Live line, for example |
|---|---|---|
| 1 Screen | the Screen view | the program that runs on the console |
| 2 C | Code view, C only | the line of C that runs |
| 3 Assembly | Code view, assembly only | the instruction and its place |
| 4 Machine | Registers and memory | one register: its name, its number and its 18 trits as boxes; the two flags in words |
| 5 Board | Circuits, at the whole board | what the CPU does on the bus |
| 6 CPU | Circuits, at the unit that does the main work | what that unit does in this cycle |
| 7 Gates | Circuits, at one gate of that unit | the name of the gate, where it is, its inputs and its output |
| 8 Transistors | Circuits, inside that gate | which of its transistors conduct, and which level each one passes |

Click a band, or press **Alt+1** to **Alt+8**. The band of an open view has a gold edge. While the machine runs fast, the lines change at most four times per second so that they stay readable; the drawing changes more often and may be a little ahead. After a stop both show the same cycle. The fold button at the bottom of the rail shrinks it to 52 px; a tooltip then shows the live line. Alt+number needs the focus outside the TernDOS screen (Ctrl+Alt).

**Machine.** In the row of boxes a block above the line is +, a block below it is -, an empty box is 0. While the machine runs faster than 3 Hz you always see register A. While it stands still or runs slower, you see the register that the last step changed, and "changed last" beside the name of the band. "Last result" is the S flag: the sign of the last result that set the flags. "Carry" is the C flag: what did not fit into 18 trits.

**CPU, Gates and Transistors** speak of one place, and the line above them says which:

- *This instruction*: the unit that does the main work of the present instruction, and one telling gate in it.
- *Your selection*: what you selected in the circuit, or the gate whose transistors fill the view. A gate, a flip-flop or a bus driver is shown itself; for a module you see the most telling gate in it. RAM, ROM, video and disk are simulated as whole blocks, so there is no gate to show, and the band says that. For a chip other than the processor, band 6 is called Chip.

**Follow the instruction** goes back to the instruction, **Show my selection** returns to your part. Alt+6 to Alt+8 always open what the bands show. The selection counts while a Circuits view is open.

**Transistors.** Each bar is one transistor. A dark one does not conduct. A lit one conducts, and the place of the light tells the level it passes: at the top +, in the middle 0, at the bottom -. The lines below count them, for example "6 of 16 conduct: 4 pass +, 0 pass 0, 2 pass -". Sometimes a transistor conducts *between* two levels: a gate made for two levels that gets a 0 switches on both its halves, current flows, and the two ends of the transistor differ. Such a bar is lit at both levels.

If no gate is being computed, bands 7 and 8 say so and tell why, for example that only the fast engine runs. See [running.md](running.md#engines).

## Code

The **Code** view shows the program on listing paper. The current instruction is gold.

| Control | Effect |
|---|---|
| Language | **C** (the source as written), **Assembly** (one line per instruction), **Both** (C with its assembly under each line) |
| Program | **Follow what runs**, or any program the machine knows: ROM, kernel, loaded programs, also ones compiled inside TernDOS |
| Source file | which source file of the program, when it has several |
| Go to name or address | jumps to a function or an address |
| Trytes | shows the numbers that stand in memory for each instruction |
| Variables | the local variables, beside or under the listing, see below. A click on the name folds them |
| Instruction explained | the card under the listing, see below. A click on its name folds it; the choice is kept |
| Back to what runs | appears after you scroll away or look elsewhere |

Click in the margin to set a breakpoint, or press F9 on a line. A line with no code cannot hold one, and the view says so. Heat marks show which lines run most. Jump arrows show where jumps go; Enter on a jump line goes to its target. More about stepping and breakpoints in [running.md](running.md).

**Variables** shows the parameters and local variables of the function that runs, and under it those of every function that waits for it. Try it: pause a program written in C, or set a breakpoint in one, and press F10 a few times.

- Every value is written by its type: `50`, `'h' 104`, `1.5`, `"hi"`. A pointer shows the address and, if it can be told, the name or the text there: `→630305 pool[1]`.
- The small arrow opens a struct, an array or what a pointer points to, as deep as you like. Large arrays come in pages of 50.
- What has changed since the last stop is marked in gold, and the tooltip says what it was. A closed struct or array is marked when anything inside it has changed (up to 20,000 trytes).
- Point at a name in the C source to see its value. On `n->value` the last word shows the member.
- Click a value to change it. The optimiser may have used the old one already, so this is safest in programs built with `-O0`.
- While the machine runs fast, the values of the last stop stay there in grey.

Three things can stand in the place of a value. *No value yet*: nothing was assigned so far. *Not in memory or a register at this point*: the optimiser did without the variable here, or has just used its register for something else. *A called function has used its register*: nobody can say what was in it. The debugger never guesses. To see every variable all the time, build with `-O0`. Functions in assembly have no variables, and a program needs its `.SYM` file.

**Instruction explained** says in plain words what happens. *Done* is the instruction that has just run: what it read, and every register, flag, memory word and port it wrote, with the value before and after. "Same value" means that it was written with what was there already. *Next* is the one at the gold line, with the values it would read now. The two small buttons walk back through the last instructions, and a click on the grey text behind a line of the listing ("A 41 to 42") opens that execution.

- While the machine runs fast, *Done* is a sample, taken every two seconds.
- An old value shows as ? where nobody can know it: looking at a port could disturb the device, and when the circuits run by themselves a store has already changed memory before its turn comes in the list.
- With circuits and a clock above 2 kHz nothing is written down until you stop or choose a slower clock.

## Registers and memory

The **Registers and memory** view has the registers on top and four tabs below.

- **Registers.** Each register shows its 18 trits, one cell per trit, and its value. The notation (decimal, trits, base 27) follows the choice in the settings, and a tooltip always gives all three. A tooltip on a trit cell tells its place and weight. Click a trit cell or type in the number field to change a register while the machine stands. Changed values get a gold underline that fades within a second. The flags S (sign), C (carry), I (interrupts) and M (mode: the kernel, a trusted program or an ordinary program) are explained in words.
- **Memory.** A scrollable grid of trytes in decimal, trits or base 27, with characters. Go to an address or a name, edit a value, see where `SP` points. A menu lists places worth a look, and regions are named.
- **Memory as text.** The notation **Text** shows what the trytes say when they are characters. Beside it you choose how the text is packed, from one character per word to four digits in a tryte or seven base-64 characters in three ([09-packed-text.md](../spec/09-packed-text.md)). The text that begins at the marked cell is coloured, and the line above shows all of it with its size in trytes, the end included. Where several trytes form a group, a group begins at the marked cell. `#` is a mark in the packed text; mark its cell and the line says what it means. Enter or F2 changes the text from this cell on and writes the end behind it; a text that you make longer covers what stands behind it. The sample `PACKED.C` puts the same text into memory in every packing.
- **Memory by type.** The notation **By type** shows every value the way the program declared it: floats as `2.75`, characters as letters, addresses with an arrow, coded decimals as digits. Values of two trytes take two cells. Nothing in memory changes, only how it is shown. What no program declares stays decimal and is dimmed; your own map wins over the program. The line above names the place, for example `people, 1 of 3, char 1 of 10`. Enter or F2 takes a new value in the same form and says why when it does not fit. The types come from the `.SYM` file beside the program, so a program without one shows numbers. Local variables come and go on the stack and are not marked here; the code view shows them.
- **Strings** searches a program, the ROM or a whole memory for texts, as they stand at this moment. Choose one packing or every packing, and the fewest characters. Click an address to see the text in memory; the pin beside it puts the text into your map. In most packings nearly every number is some letter, so the search weighs how likely the trytes are as written text. That has three limits. A short packed text looks like any other numbers and can be missed: search a smaller place, or choose its packing. A few finds are machine code or tables that happen to read like text. And a text without an end is not found. Small letters and capitals are the same trytes, so *Every packing* shows them as capitals.
- **Map** is your own list of places in memory: a name, where it is, what stands there (a tryte, a word, a table of words, a float, a coded decimal, or a text in one of the packings) and how long it is. An empty length means a text until its end. The values are live. Where: a name of the program (`total`, `table+4`), an address, or `+120` for the 120th tryte after the beginning of the program, which stays right when the program is loaded somewhere else. Named places are underlined in the memory view, and the line above it says the name. *Show*, *Give the marked place a name* fills in the marked cell. Every program has its own map, which is saved and there again at the next start. The server sends 12 stretches of memory for it at most; an entry that is too far from the others says so.
- **Variables of the program** follow your entries on the *Map* tab: every variable the program declares, with its type and its live value. Type a part of a name to find one among many; 80 are shown. Click an address to see the place by type.
- **Calls.** The stack frames of the running function and its callers.
- **Watches.** Type the name of a variable, a way to a part of it such as `p->next->value` or `v[i]`, or a sum such as `total * 3` or `[SP+2]`. Its value is shown after every stop. Names mean the local variables of the function that runs, then the global ones. Structs and arrays can be opened. A local variable called `A` or `x` hides the register of that name only when it is written exactly so.
- **Breakpoints.** All breakpoints, also on data and ports. See [running.md](running.md).

## Pipeline

The **Pipeline** view needs the circuits (not the fast engine). It shows the five stages as they are now: fetch, decode, execute, memory, writeback, each with the instruction it holds. Below is the classic diagram, one row per instruction and one column per clock cycle, one colour per instruction.

| What you see | Meaning |
|---|---|
| a gap in a row | a stall: the stage waited, and the view says why |
| a thrown-away instruction | fetched on a wrong path after a wrong guess |
| an arrow labelled "passed on" | forwarding: a fresh result goes straight to the next instruction |

A sentence under the diagram explains what happened in this cycle. **Step one clock cycle** advances by one cycle.

## Caches

The **Caches** view draws all 2,187 entries of the instruction cache and of the data cache as grids (729 with the small caches). Hits and misses flash. Pointing at an entry shows its tag and data. The totals of hits and misses since the last reset are shown too. The address is split like this: the last trit chooses the bank, six trits the row (five in the small caches), and the rest is stored as the tag.

## Operating system

The **Operating system** view reads TernDOS's own tables from memory without disturbing it: **Processes** with state and share of time (threads stand below their program, with the mutex they wait for; a deadlock is named, also when all threads of a program wait for semaphores or conditions that nobody is left to signal), **Locks** with owner and waiting queue, also of the mutexes that programs share by name, **Memory** map, **Consoles**, and **What happened**, a log of events.

## Processor view

The **Processor** view draws the T18 block by block with its five stages. Every value and every selector is the one the nets have in this clock cycle. It needs the circuits: with only the fast engine, it offers **Compute the circuits too**. While the machine runs fast, the picture is a snapshot, less than two per second. Pause it or step to see cycle after cycle.

| Control | Effect |
|---|---|
| **Next quarter** | one quarter of a clock cycle |
| **Next cycle** | to the next moment when registers change |
| **Next instruction** | until one more instruction is finished |
| **Follow this instruction** | puts the present instruction at the start of its fetch, alone in the pipeline; **Next cycle** then takes it from stage to stage |
| **Stop following** | appears while an instruction is followed |
| **Smaller**, **Larger**, **Whole drawing** (lower right corner), or the keys `-`, `+`, `0` | size of the drawing |
| mouse wheel, scroll bars | see [Moving over a drawing](#moving-over-a-drawing) |
| click a block | opens that part in the Circuits view |
| tab **This cycle** | one sentence per stage: what it does now |
| tab **Control lines** | every control line with its value |
| tab **The way of ...** | after Follow: a list of what happened to the instruction |

The colour of a stage is the colour of its instruction in the Pipeline view. Control lines are shown by name and level, in the decoder and in every stage that still carries them.

**The clock strip** above the drawing shows the four quarters of one clock cycle, and which one is now:

| Quarter | Clock level | What happens |
|---|---|---|
| 1 | `-` | logic settles: the registers hold still while new values run through the gates |
| 2 | `0` | both halves of every register are closed |
| 3 | `+` | registers that were told to load show their new value |
| 4 | `0` | both halves are closed again |

Point at a quarter for a longer explanation. The [logic analyser](tools.md#logic-analyser) draws the same four quarters but begins a cycle at `+`, where the registers change.

**Pointing at a line, a selector, a block or one of the tall registers between two stages** opens a card: name, value, where it comes from, where it goes, and why it is used or not used in this cycle. The register between Fetch and Decode is the instruction register; its card shows the instruction it holds. A click on a line opens the Circuits view with that wire marked in gold. With the keyboard, Tab reaches the lines and the arrow keys follow the data path.

## Moving over a drawing

The circuits, the schematic, the processor, the lab and the transistors of a lab gate all move in the same way.

| Do this | Effect |
|---|---|
| wheel | zoom toward the pointer, or scroll: choose in **Settings**, **Drawings** |
| Shift and wheel | move sideways |
| Ctrl and wheel, or pinch | zoom, whatever the setting is |
| drag the drawing | move (in the lab: with the right button) |
| drag a scroll bar, or click beside its thumb | move, or go on by almost one window |
| the three keys in the lower right corner | smaller, larger, everything |

Scroll bars appear when a part of the drawing is out of sight. In the circuits they lead over the part that is open, not over the whole computer. In a narrow window the schematic and the processor begin at a size that can be read, at their left edge.

## Circuits: the circuit explorer

The **Circuits** view is one continuous canvas from the board down to the transistors.

| Do this | Effect |
|---|---|
| wheel, pinch, drag, scroll bars, keys in the lower right corner | see [Moving over a drawing](#moving-over-a-drawing) |
| double-click a part | dive into it |
| Esc or Backspace | go one level up |
| arrow keys | move between parts; Shift and arrow pans |
| Enter | go inside the selected part |
| W, Shift+W | next and previous wire; the card tells what it carries |
| + and -, Home | zoom in and out, show everything |
| / or typing a letter | search for a part by name, such as `adder` or `program counter` |
| Alt+Left, Alt+Right | back and forward through places |
| click a part or wire | select it; the inspector opens |

The path at the top shows where you are; every step of it leads back up. A part that is large enough shows its inside within its outline. A small one is a labelled box, tinted by activity. Wires continue across borders.

Memories and device chips have no gates inside, because the simulator computes them as a whole. They open into a live block diagram instead: go into U5 while a program runs in single steps, and you see which of the 729 lines opens and which tryte the column selector takes. The two lines below the drawing remind you that it is worked out from the pins. Three real circuits have both: for the register file (U1, core, registers), the page guard (U1, core, guard) and the interrupt controller (U9) you can choose between **Circuit** and **Blocks** beside the path. The blocks of U9 name the device at each of the nine lines, say which requests wait and which lines are enabled, and mark the one that wins.

### Board and Schematic

At the board, a switch at the right of the path chooses **Board** (a drawing like a real circuit board, with chips, traces and silkscreen) or **Schematic** (the same circuit as a diagram). Inside a chip there is only one drawing.

### Names and values

Every wire, bus and pin has a name in the drawing, and more names appear as you zoom in. Where a drawing is so full that a name stands far from its wire, the name waits: point at the wire, or zoom in, and it is there. Every bus shows its present number, and it is the true one. A bus wider than 3 trits is one thick wire that splits into trits when you come closer. A floating or conflicting wire says so in words instead of showing a number.

**Pointing at a wire or a pin** opens a card beside the pointer: name, what it is for, the value in decimal, trits and base 27, the value before the last step if it was different, who drives it and who reads it. The whole net lights up. The card also appears for keyboard focus.

A click keeps the selection and shows the same facts in the **inspector**. For a wire, the button **Watch in the logic analyser** at the bottom of the inspector adds it to the [logic analyser](tools.md#logic-analyser). For a part the inspector gives pins with live values, what it does, how it works, size and speed (gates, transistors, delay) and where else the part is used. A truth table with the current row marked is shown for gates. For a wire it gives **Carries now**, **Driven by** and **Read by**, and a button that adds the wire to the logic analyser.

### What the colours mean

Red and blue appear nowhere else in the app, so a coloured thing is always a live value.

| Level | Colour | Second cue |
|---|---|---|
| + | red | thick line |
| 0 | grey | thin line |
| - | blue | thick line |
| floating | grey, dashed | `~` |
| conflict | magenta, zigzag | `!` |

Gold marks what is selected. Gold underline marks a value that has just changed.

### Electron flow

Moving dots are electrons. They run from the - side toward the + side, and only while charge moves. At rest nothing moves, because this kind of circuit draws no steady current. The legend says so. With reduced motion set in your system, the dots are static arrows.

### Filters and overlays

The **Show** menu hides or shows classes of things. Hidden classes leave gaps; nothing moves.

| Group | Entries |
|---|---|
| Wires | Data, Address, Control, Clock and reset, Flags, Power |
| Drawing | Small parts, Names, Values, Electrons, Activity (busy parts are lighter), Slowest path (the gates that limit the clock) |

**Legend** explains all marks. **Follow** sends the camera to the part that does the main work of the current instruction while you step, or while the clock is at 3 Hz or less. The link button in the inspector copies an address that opens the same place.

## Following one instruction

This walk takes about ten minutes. It follows one addition from the program down to three transistors. The numbers below were seen on the machine with the program `SORTS`; yours may differ in the details, but the shape is the same. You need the circuits, not only the fast engine (see [running.md](running.md#engines)).

### Find the ADD

1. Set the layout **Watch** (screen and circuits). Start `SORTS`.
2. Open **Code**, press **Alt+3** for assembly only, and set a breakpoint with F9 on a line `ADD B, E`. Start the machine. It stops at the first one. (Or pause it at any ADD.)
3. Read the registers in **Registers and memory**. In our run, `B` held 141 and `E` held 2. The sum must be 143.

### In the Processor view

4. Open the **Processor** view. The clock strip at the top shows the four quarters of a cycle: `-` logic settles, `0` both halves of every register closed, `+` registers change, `0` closed again. The quarter that is now has a gold mark.
5. Click **Follow this instruction**. The ADD goes back to the start of its fetch, alone in the pipeline. The tab **The way of ADD B, E** has one line: what Fetch does.
6. Click **Next cycle**. The instruction moves to Decode, and the tab gets a second line. Open the tab **Control lines** and find the line that sets the ALU operation (here: add). Each line shows its name and level, and the list says what that level orders.
7. Click **Next cycle** again: the instruction is in Execute. The selectors in front of the ALU show which input they let through. Read the values on the two inputs and on the output: 141, 2 and 143.

### In the ALU and the adder

8. Click the ALU. The **Circuits** view opens inside it, in the same clock cycle. Do not step now, or the ADD moves on.
9. Point at the output wire of the ALU. The card gives the value in decimal (143), in trits and in base 27, and says who drives the wire and who reads it. Press **W** to go to the next wire and **Shift+W** to go back.
10. Double-click the adder. It has blocks of 3 to 6 trits; each block after the first adds for all three carries at once and then picks a result (see [datapath.md](../hardware/datapath.md#carry-select-adder)). Double-click `block0`, a plain row of **full adders**, one per trit. A full adder adds two trits and a carry from the trit before it. With **Carry-select adder** off in Hardware the whole adder is one such row of 18.

### One full adder, one gate

11. Look at the lowest trit, trit 0. In our run `A0` was `0` and `B0` was `-`, and the sum trit `sum0` was `-`. Point at each of the three wires and read the card.
12. Double-click the full adder. Inside is the gate `half_sum`, which adds two trits without a carry. Click it: the inspector marks the row of its truth table that is true now. For `0` and `-` the output is `-`.

### The transistors

13. Double-click the gate, or press **Alt+8** (Transistors), which always leads to the gate that the left edge of the window names. The drawing shows the transistors of the gate. A conducting transistor is a solid bar with the colour and the sign of the level it passes; three thin strokes mean that it does not conduct. In our run **18 of the 36 transistors** conducted.
14. Follow the path from the supply to the output. The output was pulled to **-5 V** through three N transistors in series: **N14, N16 and N18**. That is how the gate says `-`: a path of conducting N transistors from the output to the - supply.
15. Click the output wire of the gate. In the inspector, **Watch in the logic analyser** adds it to the analyser. Open the **Logic analyser** (see [tools.md](tools.md#logic-analyser)) to see it change over several cycles.

### Back up

16. Press Esc to go up one level at a time. Open **Processor** again and click **Next cycle** until the instruction has passed Memory and Writeback. In **Registers and memory**, register `B` now shows 143, with the gold underline.

Going from the instruction to a register is the same as going from level 3 to level 4 in the rail. Going from the adder to a transistor is level 6 to level 8.
