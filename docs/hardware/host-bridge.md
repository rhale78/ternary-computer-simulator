# The host bridge (U13)

U13 is the way from the simulated machine to files on the real computer. Drive H of TernDOS is built on it. It is the smallest chip on the board that keeps something, so it is a good one to begin with: every part of it fits into one drawing.

The contract, with all operations, is in [02-machine.md](../spec/02-machine.md), section k=7. The sources are `src/TernarySim.Hardware/Board/HostChip.cs` (the circuit) and `src/TernarySim.Machine/Devices/HostBridge.cs` (the same for the fast engine, and the work on the request itself).

## Summary

| | U13 |
|---|---|
| Ports | 63 COMMAND, 64 REQUEST |
| Interrupt | line 4, a pulse of one cycle |
| Gates / flip-flops | 77 / 19 |
| Transistors | 1,665<!--=u13.transistors--> |
| After a reset | REQUEST is 0, no pulse |
| Not made of gates | `u13/folder`, which works on the files |

Counted on 2026-12-26 with `TransistorTotals.Under(design.Find("u13"))`. Bus drivers are counted as gates. Until that day the whole chip was a macro.

## Registers

| Port | Register | Writing | Reading |
|---|---|---|---|
| 63 | COMMAND | the word 1 runs the request, any other word does nothing | 0 |
| 64 | REQUEST | address of a request block in RAM | the same address |

## Inside

| Part | Transistors | What it does |
|---|---|---|
| `access` | 64 | finds out which register is meant, and whether it is read or written |
| `request` | 1,134 | 18 flip-flops with the address |
| `order` | 182 | + when the word 1 is written to COMMAND |
| `folder` | macro | reads the request block, works on the file, writes the answer into RAM |
| `drive_request` | 72 | puts the address on the bus when a program reads port 64 |
| `done` and the amplifiers | 213 | the pulse for the interrupt line, and one gate for each wire that comes from the board |

**Why `order` looks at 18 trits.** The number 1 is a + in the lowest trit and 0 in all others. A detector that looked at the lowest trit only would take 4 (`++`) and -2 (`-+`) for an order, too, and a program with a mistake in it would then change real files. The test is one detector for + and 17 detectors for 0, joined by ANDs with up to three inputs.

## One request, cycle by cycle

| Cycle | What happens |
|---|---|
| n | the last cycle of `OUT 63, A` with A = 1. READY is +, so `WRITE_COMMAND` is +, and with it RUN. RUN leaves the chip as FLUSH |
| the clock edge at its end | `folder` runs the whole request. The caches are emptied, because RAM may have changed. `done` takes + |
| n + 1 | IRQ is +. The interrupt controller U9 keeps it until the kernel has time |
| n + 2 | IRQ is - again |

The answer is in the block when the next instruction runs, so a program need not wait for the interrupt.

## Where the machine ends

`folder` is a macro, because behind it there is no machine any more but your computer. All of a request happens at one clock edge. A real chip could not do that: it would borrow the bus from the processor, as U19 does, need a bus transaction for every three trytes, and wait for the other computer. The disk controller [U12](disk.md) and the network controller [U16](network.md) were simplified in the same way until 2026-12-26; now they borrow the bus. How that is done is explained at U19 ([block-mover.md](block-mover.md)).

## Looking at it

In the circuit explorer choose "Find a part" and type `u13`, then "Look inside".

* **Circuit** shows the parts of the table above. `access` and `order` open into gates, and each gate into transistors.
* **Blocks** shows the same chip as a block diagram. Its values are read from the wires of the circuit; only the name and the result of the last request come from the simulator.
* `folder` opens into a block diagram, too. It is not simulated as gates, and the drawing says so.

## How it was checked

`HostChipTests` runs the chip and the device of the fast engine side by side, 90,000 cycles with random accesses, and compares REQUEST, FLUSH, IRQ, the answers on the bus and, after each request, all of RAM. A second test lets the two take over from each other in the middle, also while the pulse is on the wire. The same is done with the transistor simulation, and with a program on the whole board that sleeps until line 4 wakes it.

## Questions

1. (School) A program writes 1 to port 63 before it has written anything to port 64. Which address does the chip use? (Answer: 0, if there was a reset before and nobody has written the register since.)
2. (College) Why does FLUSH come one cycle before IRQ? (Answer: the caches must be empty when the next instruction reads the answer. The interrupt only tells that something is finished, and may come later.)
3. (College) Replace `order` with a detector for the word 0. Which gates stay? (Answer: all of them, but the lowest trit gets a detector for 0 instead of one for +.)
