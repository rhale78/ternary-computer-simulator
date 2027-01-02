# Pins (U18) and counters (U17)

Every other chip on the board has one job. These two have none until a program gives them one. U18 has 18 pins that a program can set or read, each on its own. U17 has three counters that measure time, count pulses and make pulses while the processor does something else. Both end at the header J10, where the view **Pins** plugs in a bench with switches and lamps.

The contract is in [02-machine.md](../spec/02-machine.md), sections k=0 and k=13. The sources are `src/TernarySim.Hardware/Board/PinsChip.cs` and `CounterChip.cs` (the circuits) and `src/TernarySim.Machine/Devices/PinsDevice.cs`, `CounterDevice.cs` and `PinHeader.cs` (the same for the fast engine).

## Summary

| | U18, pins | U17, counters |
|---|---|---|
| Port base | 0, ports -4 to 3 | 117, ports 116 to 121 |
| Wires to J10 | 18: A0 to A8, B0 to B8 | 6: OUT and IN of each counter |
| Interrupt | line 8, held while an enabled input has news | line 7, held while a counter that may ask has ended |
| Gates / flip-flops | 396 / 126 | 804 / 190 |
| Transistors | 10,696<!--=u18.transistors--> | 23,063<!--=u17.transistors--> |
| After a reset | every pin is an input | every counter stands still, OUT is 0 |

Counted on 2026-12-25 with `TransistorTotals.Under(design.Find("u17"))`. Bus drivers are counted as gates.

## What the third level buys

| Place | Two levels | Three levels |
|---|---|---|
| an output | on, off | +, - or nothing: one wire turns a motor left, right or not at all |
| CHANGED | two flags for an input, "rose" and "fell" | one trit: + rose, - fell, 0 nothing new |
| the pin of a counter | high, low | + and - are the pulse, 0 says that the counter stands still |
| choosing one of three counters | two bits, one code unused | one trit |
| what a counter counts | two bits | one trit: 0 cycles, + edges at IN, - the ends of the counter before |

## The pins

Trit i of a port is pin i of the bank.

| Port A | Port B | Register | Meaning |
|---|---|---|---|
| 0 | -1 | PINS | read the levels, write the output latch |
| 1 | -2 | DIRECTION | + output, otherwise input |
| 2 | -3 | CHANGED | which way each input moved last; write the word back to acknowledge it |
| 3 | -4 | ENABLE | + lets a change of this input ask for an interrupt |

**Out.** `u18/bank_a/latch` holds what was written, and `drivers` (nine TBUF) put it on the wires of the outputs. Write the level first and the direction afterwards: then the wire never shows a wrong level.

**In.** The world outside does not know the clock. A wire may move just as a flip-flop looks at it, and the flip-flop can then hang between two levels for a moment (metastability). So each input goes through two flip-flops in a row (`bank_a/inputs/first`, `second`), and the chip sees a change two cycles late. The simulation has no such moments, because it settles every net in zero time; the circuit is built as a real one has to be.

**News.** A third flip-flop holds the level of the cycle before. An ANY gate gives the sign of now minus before, and `bank_a/changes` keeps it until the program acknowledges. A change in the very cycle of the acknowledgement wins, so none is lost. Two quick changes leave only the later one.

An open input is pulled to 0 by a resistor (rn7, rn8, and rn9 for the IN pins).

## The counters

| Port | Register | Meaning |
|---|---|---|
| 116 | ENDED | one trit for each counter; write + to acknowledge |
| 117 | CHANNEL | -1, 0 or 1: the counter that the next four ports belong to |
| 118 | COUNT | what is left (read only) |
| 119 | RELOAD | the period |
| 120 | COMPARE | OUT is + while COUNT is greater |
| 121 | MODE | trit 0 run, trit 1 only once, trit 2 what to count, trit 3 ask for an interrupt |

A counter goes from RELOAD down to 1 and begins again, so a period is exactly RELOAD steps. OUT is + for the first RELOAD - COMPARE of them. With RELOAD 90 and COMPARE 60 that is a third of the time.

**A row of counters.** With trit 2 at - a counter counts the ends of the one before it: 0 follows -1, +1 follows 0, and -1 follows +1. A counter alone reaches 193,710,244 cycles, about 39 seconds at 5 MHz; two in a row reach that many times that many. The three stand in a ring, so the news of an end passes a flip-flop (`just_ended`) and arrives one cycle later. Without it the ring would be a loop of gates that never settles.

**Changing the pulse.** Writing + to MODE loads COUNT only when the counter stood still. So a program can change the width, or switch the interrupt, without a dent in the pulses.

Where the transistors are:

| Part | Gates / flip-flops / transistors |
|---|---|
| one counter (`u17/counter_zero`), three of them | 191 / 62 / 6,695 |
| the register selector (`u17/chosen_register`) | 93 / 0 / 1,320 |
| one bank of pins (`u18/bank_a`), two of them | 135 / 63 / 4,593 |

## J10 and the bench

On a real bench each switch has a resistor in its lead, so that an output of the chip wins against it. This simulation knows only wires that are driven or not. The bench therefore lets go of a pin as soon as the chip drives it (`j10/switches_a`), and 18 extra wires, DRIVES, tell it when. A real header does not have them.

The switches are outside the computer. They stay where they are through a reset and work while the machine stands still. The server keeps them (message `pins` in [06-web.md](../spec/06-web.md)).

Stepping back also turns back the registers of the two chips, and those of the timer, so the same interrupts come again when you go forward. What is connected to the pins from outside stays as it is. A saved state contains the registers, too.

## Using them

| From | How |
|---|---|
| the browser | the view **Pins**: start LIGHTS or PULSE, move the switches |
| C | `#include <pins.h>` ([c-library.md](../os/c-library.md#pinsh)); the samples are `LIGHTS.C` and `PULSE.C` |
| a program without TernDOS | `OUT` and `IN` on the ports above |
| a lesson | "Pins and counters" |

Under TernDOS an ordinary program may not touch ports. It uses the calls 66 to 73 ([system-calls.md](../os/system-calls.md#pins-and-counters)), and a pin or counter belongs to the first program that uses it until that program ends.

## How it is tested

| Tests | What they hold |
|---|---|
| `PinsAndCountersChipTests` | circuits and devices agree in every cycle under random traffic, on gates and on transistors, also when they take over from each other |
| `PinsBoardTests` | the same on the whole board, with a sleeping processor and after a reset |
| `PinTests`, `PinLibraryTests` | the system calls, the owners, `pins.h`, both samples |

## Exercises

1. **Watch.** Start LIGHTS and pause. Open `u18/bank_a` and find the two outputs that are not 0. Which word did the program write?
2. **Compute.** The clock runs at 5 MHz. Which RELOAD gives 50 pulses in a second, and which COMPARE makes them 1.5 thousandths of a second long? (Answer: 100,000 and 92,500.)
3. **Change.** LIGHTS uses `pins_wait`. Write it with a loop that calls `pin_read` all the time and compare how much time the processor has left (`PS`).
4. **Think.** An input is seen two cycles late. How short may a pulse at IN be if it must never be missed? (Answer: it has to last at least one whole cycle; a shorter one can fall between two looks.)
