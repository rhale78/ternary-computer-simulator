# Keyboard and mouse (U11)

U11 listens to two things on your desk that never ask whether it is a good moment. It writes down what happens, rings the processor, and waits until a program looks.

The contract is in [02-machine.md](../spec/02-machine.md), sections k=3 and k=4. The sources are `src/TernarySim.Hardware/Board/InputChip.cs` (the circuit) and `src/TernarySim.Machine/Devices/` (`KeyboardDevice`, `MouseDevice`) for the fast engine.

## Summary

| | U11 |
|---|---|
| Ports | keyboard 27 to 29, mouse 34 to 40 |
| Interrupts | line 1 while a key waits, line 3 while the mouse has news |
| Gates / flip-flops | 502 / 63 |
| Transistors | 11,343<!--=u11.transistors--> |
| Not made of gates | `u11/keys`, your keyboard and mouse, and the cells of the queue |

Counted on 2026-12-26. Until that day the whole chip was a macro.

## The two halves work differently

| | Keyboard | Mouse |
|---|---|---|
| What counts | every event, in the right order | where it is now |
| So the chip keeps | a queue of up to 243 events | one place, and two counters for what would get lost |
| Reading takes away | the oldest event | WHEEL and EVENTS go back to 0 |
| When nobody reads | event 244 is lost | nothing is lost but the way |

Reading changes something here. That is why ports never go through the data cache: the cache would give the same key twice.

## The queue

Two pointers chase each other around a memory of 243 places. FILL says where the next event goes, TAKE where the oldest one lies. Both have five trits, and 243 is 3 to the power of 5: behind the last place the first one follows by itself, without a comparison. A third counter holds how many events wait. It is needed, because the two pointers are equal when the queue is empty, and also when it is full.

The counters are gates (`queue`: 85 gates, 16 flip-flops). The cells are a small memory, `u11/queue/key_events`. Made of flip-flops they would be 4,374 trits with 275,562 transistors, about as many as the whole board has without its memories.

## The mouse

`place` holds column, row, the two pixel numbers and the buttons. It takes them over only when the mouse says something. WHEEL and EVENTS are the same module `MouseCounter` twice. It adds, starts again at 0 when it is read, and stops at the largest number instead of beginning again from below. When the wheel turns in the very cycle in which a program reads, the new step is kept for the next read.

## Where the machine ends

`keys` is a macro: it hands in what your browser reports. An event reaches the circuit at the next clock edge. A real keyboard would send its key codes trit by trit over a wire, as the [serial port](serial.md) does, and its contacts would bounce. Both are left out. So is the calculation from the place on the screen to column and row; the page does it.

## How it was checked

`InputChipTests` lets keys and mouse movements arrive at random while a program reads at random, and compares chip and devices in every cycle, also with a full queue and with a change of engine in the middle. The same runs with the transistor simulation.

## Questions

1. (School) You press and release one key. How many events wait? (Answer: 2. Releasing is an event, too.)
2. (College) Why does EVENTS stop at its largest number? (Answer: if it began again it could come to 0, and the interrupt line would say that nothing has happened.)
