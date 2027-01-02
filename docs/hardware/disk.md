# The disk controller (U12)

A disk is slow and brings its trytes in blocks of 729, called sectors. U12 stands between the disk and the memory. A program says which sectors and which place in RAM, and goes on with something else. The chip moves the trytes over the bus by itself and rings when it is done.

The contract is in [02-machine.md](../spec/02-machine.md), sections k=6 and "Sharing the bus". The sources are `src/TernarySim.Hardware/Board/DiskChip.cs` and `BusMasterChip.cs` (the circuit) and `src/TernarySim.Machine/Devices/DiskController.cs` (the same for the fast engine).

## Summary

| | U12 |
|---|---|
| Ports | 53 to 58 |
| Interrupt | line 2, a pulse of one cycle |
| Gates / flip-flops | 1,385<!--=u12.gates--> / 67 |
| Transistors | 27,613<!--=u12.transistors--> |
| One sector | about 810 cycles at two wait states while the processor sleeps, 0.16 milliseconds, and 1,470 while it works; in a copy on the disk 729 |
| Not made of gates | `u12/platter`: the disk, and room for one sector |

Counted on 2027-01-01. Bus drivers have transistors here, but are not counted as gates. Until that day the whole chip was a macro.

## Registers

| Port | Register | Writing | Reading |
|---|---|---|---|
| 53 | SIZE | nothing | sectors on the disk |
| 54 | COMMAND | 1 reads the disk, 2 writes it, 3 copies on the disk | the lowest two trits of what was written |
| 55 | SECTOR | the first sector | the sector that comes next |
| 56 | ADDRESS | the first address in RAM; for a copy the first sector of the target | the address, or the sector, that comes next |
| 57 | COUNT | how many sectors | how many are left |
| 58 | STATUS | nothing | 0 ready, 1 busy, -1 bad request, -2 no disk |

**SECTOR, ADDRESS and COUNT go on with the transfer.** So the chip needs no second set of counters. The price: a program writes all three before every order.

## Inside

| Part | Gates / flip-flops / transistors | What it does |
|---|---|---|
| `access` | 16 / 0 / 90 | finds out which register a write is meant for |
| `places` | 183 / 54 / 6,780<!--=u12/places.transistors--> | SECTOR, ADDRESS and COUNT, each with a way to count |
| `order` | 879 / 2 / 17,136<!--=u12/order.transistors--> | can this order work? It answers in the cycle of the write |
| `master` | 36 / 6 / 662 | asks for the bus, takes it, and gives it back after 27 moves, or keeps it while the processor sleeps. Without that it is the same part as in U16 and U19 |
| `round` | 15 / 3 / 371 | counts the nine bursts of a sector and the pauses between them |
| `progress` | 42 / 2 / 600 | busy or not, the next sector, the end |
| `pins` | 49 / 0 / 196 | puts address, direction, size and data on the bus while the chip owns it |
| `chosen_register` | 93 / 0 / 1,320<!--=u12/chosen_register.transistors--> | picks the register that a program reads |
| `chosen_sector` | 18 / 0 / 108 | the sector for the platter: SECTOR while it reads, the target while a copy writes |
| `platter` | macro | the disk and its buffer of 243 rows with three trytes each |

**Almost two thirds of the gates only say no.** `order` adds COUNT to SECTOR and compares with SIZE, works out the last address and compares its block with that of the first, and for a copy it asks three more questions about the target. A wrong order is refused before it has touched anything.

## One sector, step by step

| Step | Cycles |
|---|---|
| Preparing. A real disk would move its head here | 81 |
| The chip asks for the bus, the pipeline of the processor runs empty | a few |
| One cycle in which nobody drives the wires | 1 |
| Burst: 27 moves of three trytes | 27 · (1 + wait states) |
| Pause: the processor has the bus. Left out while it sleeps, except before the next sector | 3 · 27 = 81 |
| Nine bursts, then the pulse on line 2 | 1 |

A sector is 243 moves, and 243 = 9 · 27. So the counters need no comparison: three trits run from -13 to 13 for the moves, two more for the nine bursts. One more trit counts the three pauses before each burst, and because after + comes - it is ready for the next three by itself.

**The price of honesty.** Before 2026-12-26 a transfer took 81 + 27 cycles for each sector, and all trytes arrived in one instant. The wires of this board cannot do that: 243 transactions with two wait states take 729 cycles. For 738 cycles of each sector the bus is away. Reading a file of 60,000 trytes under TernDOS takes 85,078 cycles, where fewer than 21,000 were enough before. The machine is not slower than it should be; it was too fast.

**How long should the pause be?** The length of it has changed twice, and each time for a good reason.

| Time | Pause | A program without caches keeps | Reading and writing a file of 180,000 trytes | `TIDE /?` |
|---|---|---|---|---|
| first day, 2026-12-26 | 27 cycles | 26 % | 159 ms | 143 ms |
| until 2026-12-31 | 162 | 68 % | 278 ms | 173 ms |
| since 2027-01-01 | 81 | 52 % | 207 ms | 153 ms |

All three were measured again on 2027-01-01, at two wait states. With 27 cycles WIN could not ask a question while it copied a file, because every program stood still during a burst. That is over: since 2026-12-31 the processor goes on from its caches while another chip has the bus, and a program that fits into them keeps all of its speed, whatever the pause is. What still feels the disk is a program that reads much memory, or a machine whose caches are switched off. Half of its speed is left to it. At eight wait states a burst takes 244 cycles, and then it is about a quarter.

**When the processor sleeps.** A program that waits for its file does nothing, and then a pause helps nobody. So the chip has a wire to the processor, HALTED, and a flip-flop, `stays`. At the beginning of every burst it notes whether the processor sleeps. If it did, the next burst follows at once, and a sector takes 81 + 1 + 243 · 3 = 811 cycles. An interrupt wakes the processor in the middle of a burst: that burst may still be followed by one more, then the pause comes back. Between two sectors there are always 81 cycles, in which U16 and U19 get their turn.

| 2027-01-01, at two wait states | Pause always | None while the processor sleeps |
|---|---|---|
| Reading a file of 60,000 trytes | 133,126 cycles | 85,078 |
| Writing one | 170,770 | 119,753 |
| Starting a program of 60,000 trytes | 193,781 | 141,276 |
| Reading and writing a file of 180,000 trytes | 207 ms | 147 ms |
| `TIDE /?`, `BASIC /?` | 153, 245 ms | 139, 229 ms |

Why is that noted at the beginning of a burst and not at its end? Both would work in gates. But the fast engine lets the chips run ahead to the end of a burst before the program goes on from its caches, so at the end it does not know yet what the program has done meanwhile.

**Reading and writing are not mirror images.** For a read the drive has the whole sector in its buffer before the first burst. For a write the buffer fills up with nine bursts, and the last move puts the sector on the disk as a whole. So a sector on the disk is never half new.

## A copy on the disk

To copy a file, a program could read every sector into RAM and write it back to another place. Then every tryte goes over the bus twice, although nobody wants to look at it. Command 3 leaves the RAM out: a sector goes from the disk into the buffer, and from the buffer to its new place.

The chip had almost everything for it already. ADDRESS holds the target, so no new register was needed. The counters of the pauses give the time:

| Part of a sector | Cycles |
|---|---|
| Getting ready to read | 81 |
| Reading, one row of the buffer per cycle | 243 |
| Getting ready to write | 81 |
| Writing | 243 |
| The way back to the next sector | 81 |

That is 9 · 81 = 729 cycles, and `round` counts them like nine bursts that nobody sees on the bus. A program that runs meanwhile loses nothing. The same sector read and written takes about 2,900 cycles, and the bus is away for half of them.

New are the questions in `order`: does the target exist, and do the two places lie apart? One must end before the other begins. An overlap is refused, because the chip copies from the first sector to the last, and would write over what it has still to read. These checks are the price: 879 of the 1,385<!--=u12.gates--> gates of the chip.

## Where the machine ends

`platter` is a macro, because the disk is a file on your computer. What a real drive does is left out: a motor, a head that has to find its track, a sector that has to come round. The buffer gives and takes a whole sector in one cycle.

## Who may have the bus

Three want it besides the processor: U12, the network controller U16 and the block mover U19. The page about [U19](block-mover.md#asking-for-the-bus) shows how the chain works. U12 stands before U16 and U19, because a disk cannot wait as easily as a copy in memory.

## Looking at it

In the circuit explorer choose "Find a part" and type `u12`, then "Look inside". **Circuit** shows the parts of the table above, **Blocks** a block diagram with the values of the wires. `platter` opens into a drawing that says that it has no gates. Stop the machine while a program loads and step cycle by cycle: OWNS goes to +, and the address counts in steps of three.

## How it was checked

`DiskChipTests` runs the chip and the device of the fast engine side by side through whole transfers and compares registers, RAM and disk; it tries wrong orders at every border, and lets J2, U12, U16 and U19 all ask for the bus at once and looks for two drivers on one wire. The same runs with the transistor simulation. `BusTransferTests` holds the contract: times, bursts, failing disks, snapshots and steps back in the middle of a transfer. The lockstep tests compare the whole board with the fast engine.

## Questions

1. (School) A program reads one sector into address 2,000. What is in ADDRESS afterwards? (Answer: 2,729.)
2. (College) Why does the chip let go of the bus after 27 moves, although it could finish sooner without? (Answer: while it has the bus, the processor cannot fetch the handler of an interrupt, nor anything else that its caches do not have. The longest wait is one burst, a little more than 81 cycles at two wait states, and not a whole transfer.)
3. (College) A program orders the same sector twice and writes only COMMAND the second time. What happens? (Answer: COUNT is 0 after the first transfer, so the order is refused with -1.)
