# The clock chip (U23)

The timer U10 beats a hundred times a second and does not know what time it is. U23 does: it holds the date, the time of day and one alarm, and it counts them on in gates. Programs can set it, and the time outlives switching off.

The contract is in [02-machine.md](../spec/02-machine.md), section k=8. The sources are `src/TernarySim.Hardware/Board/ClockChip.cs` (the circuit) and `src/TernarySim.Machine/Devices/ClockDevice.cs` (the same for the fast engine).

## Summary

| | U23 |
|---|---|
| Port base | 72, ports 68 to 76 |
| Interrupt | line 9, held while RANG is on |
| Gates / flip-flops | 625 / 84 |
| Transistors | 12,970<!--=u23.transistors--> |
| After a reset | the time goes on. HOLD, the alarm bank and the alarm are off |
| Not made of gates | `u23/receiver`, which brings the time of the real computer |

Counted on 2026-12-26 with `TransistorTotals.Under(design.Find("u23"))`. Bus drivers are counted as gates.

## Registers

| Port | Register | |
|---|---|---|
| 68 | CONTROL | see below |
| 69 | WEEKDAY | 0 Sunday to 6 Saturday |
| 70, 71 | YEAR, MONTH | |
| 72 | MILLIS | milliseconds of real time since power on. The only one that cannot be written |
| 73, 74, 75 | SECOND, MINUTE, HOUR | |
| 76 | DAY | |

CONTROL is a word of orders. Each trit has a switch of its own: **+ turns it on, - turns it off, 0 leaves it alone.** So a program changes one of them without reading first. A binary chip needs two bits for each switch, or a read before the write.

| Trit | Worth | Name | Reading: + when |
|---|---|---|---|
| 0 | 1 | HOLD | the time stands still, because a program is setting it |
| 1 | 3 | ALARM BANK | ports 70, 71 and 73 to 76 lead to the alarm instead of the time |
| 2 | 9 | ARMED | the alarm waits for its time |
| 3 | 27 | RANG | the alarm has gone off. Write -27 to acknowledge |
| 4 | 81 | FOLLOW | (only written) the difference to the real time goes away |

A switch that is off reads 0.

**To set the time:** write 1 to CONTROL, write the fields, write -1. No carry can come between two fields, and a whole new second begins when HOLD ends.

**To set the alarm:** write 3 - 9 = -6 (alarm bank, not armed), write the fields, write 9 - 3 = 6 (armed, back to the time).

## Inside

| Part | Gates / flip-flops | What it does |
|---|---|---|
| `access` | 37 / 0 | which register, read or write |
| `control` | 23 / 5 | the switches, and TOUCHED: "a program has written the time" |
| `divider` | 76 / 18 | counts 5,000,000 cycles down: one second |
| `time` | 240 / 32 | seven counters |
| `alarm` | 88 / 29 | six registers and one comparison |
| `chosen_register` and the `shown_...` selectors | 125 / 0 | what a read answers |

**The carries are real.** Each counter has an "add one", a detector for its last value, and a CARRY that steps the next counter in the same cycle. At midnight on New Year's Eve all seven change on one clock edge.

**The last day of the month** depends on the month and, in February, on the year. A table in gates (`time/month_end`) knows it.

**Leap years cost more than in binary.** There a look at the two lowest bits is enough to see that a number can be divided by four. In ternary every trit counts: 1, 3, 9, 27 leave the remainders 1, -1, 1, -1. So `time/leap` goes through all trits and adds and subtracts them in turn. The rule "every fourth year" is right from 1980 to 2099, the years that TernDOS allows.

**The alarm is one comparison.** Year, month, day, hour, minute and second side by side are one number of 29 trits, and the later moment is the larger number. To subtract, the alarm goes through one inverter per trit; no "add one" is needed as in two's complement. The question is "reached?" and not "equal?", so an alarm is not missed when somebody sets the clock past it. The edge that notes RANG takes ARMED away: it goes off once.

A program that writes a value that does not exist, such as second 75, gets a counter that runs on until its trits overflow. The kernel does not write such values.

## Where the time comes from

A real chip of this kind has a small crystal of its own and a battery the size of a coin. It goes on while the computer is off. The simulator plays both, because U23 is clocked by the crystal of the board and the simulated machine seldom runs at exactly 5 MHz.

The part `receiver` hands in the time of the real computer, as a radio clock gets it from a transmitter. **Hardware**, "When the clock takes over the real time", says how often:

| Choice | What happens |
|---|---|
| **Every second** (at the start) | The divider rests, and every new second comes from the real computer. The clock is right at any speed |
| **Every five minutes** | The chip counts by itself. Every five minutes it is put right |
| **Never** | It only counts. At another speed than 5 MHz, or while the machine stands still, it goes wrong. **Sync now** puts it right |

Slow the clock of the board to 1 MHz, choose **Never**, and watch: a second then takes five.

**The difference stays.** When a program sets the clock, the receiver notes how far that is from the real time and adds it to all that it hands in from then on. So a clock set two hours ahead stays two hours ahead. FOLLOW (`DATE /HOST`) takes the difference away.

**The battery.** The server stores time, difference and setting. After switching off, and after a new start of the server, the clock has gone on. A saved moment and stepping back hold the registers, too. No alarm can switch the computer on.

**Both engines agree** cycle by cycle on what the chip counts itself. What comes from the real computer reaches the gates up to three cycles later than the fast engine, because it goes through flip-flops there. Nobody can say in which cycle a real second begins, so no program can rely on it.

## Using it

Ordinary programs may read ports 69 to 76. They set the clock and wait with calls of the kernel ([system-calls.md](../os/system-calls.md#time-sound-and-the-rest)):

| | |
|---|---|
| `dos_gettime(&now)`, `dos_settime(&then)` | read and set |
| `dos_wait_until(&then)` | sleeps until the clock shows this time or a later one |
| `DATE`, `TIME`, `AT` | the same at the prompt |

The kernel has one alarm for all who wait. It sets the chip to the earliest time, and interrupt line 9 tells it when RANG goes on ([kernel.md](../os/kernel.md#waiting-for-a-time-of-day)).

## How it is tested

| Test | What it covers |
|---|---|
| `ClockTests` (Machine) | carries, month ends, leap years, holding, the alarm, the three settings, the battery, old snapshots |
| `ClockChipTests` (Hardware) | the chip against the device in every cycle, in gates and in transistors; the end of every month from 1980 to 2099 |
| `ClockBoardTests` (Hardware) | the whole board against the fast engine with programs that set the clock and the alarm |
| `ClockSettingTests` (Server) | the setting, "Sync now", and what is stored |
| `WaitUntilTests` (SystemImage) | `dos_wait_until` and `AT`, with the clock set forward and back |

## Exercises

1. The divider has 18 trits. How many would it need at least for 5,000,000?
2. Which number do you write to CONTROL to acknowledge the alarm and arm it again with one write?
3. How does a chip that knows only "equal" miss an alarm?

**Answers.** 1. 15: they reach (3^15 - 1) / 2 = 7,174,453, and 14 reach only 2,391,484. 2. -27 + 9 = -18. 3. Somebody sets the clock from before the alarm to after it. The equal moment never comes.
