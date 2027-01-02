# Sound and system (U14)

U14 holds two small devices that have nothing to do with each other. One makes three tones. The other has the power switch, the progress code of the start, and the way to random numbers.

The contract is in [02-machine.md](../spec/02-machine.md), sections k=9 and k=11. The sources are `src/TernarySim.Hardware/Board/SystemChip.cs` and `VoiceChip.cs` (the circuit) and `src/TernarySim.Machine/Devices/` (`SoundDevice`, `SystemPort`) for the fast engine.

## Summary

| | U14 |
|---|---|
| Ports | sound 80 to 85, system 97 to 103 |
| Gates / flip-flops | 1,849<!--=u14.gates--> / 296 |
| Transistors | 50,069<!--=u14.transistors-->, of which 46,513<!--=u14/sound.transistors--> make sound |
| Output | LEFT and RIGHT, one wire with three levels for each loudspeaker |
| Not made of gates | `u14/outside`: random numbers, the chosen clock speed, the log of the host |

Counted on 2026-12-31. Until 2026-12-26 the whole chip was a macro.

**What you hear does not come from the gates.** The browser makes the same tones from the same registers, because the gate simulation runs at least fifty times slower than the real clock, and a tone would be as many times too low. The oscillators here are real, and they are tested against the arithmetic; nobody listens to them.

## A tone out of an adder

A voice is a number of 14 trits that goes round, the *phase*. In every step FREQUENCY is added. When the adder runs over, the number begins again from below, and one wave is complete. Twice the frequency gets there in half the time.

One round is 3 to the power of 14, that is 4,782,969. The clock has 5,000,000 cycles in a second. If the phase took a step in every cycle, FREQUENCY would be about 4.5 % too high. So `pace` leaves out one cycle in 23. That is not exact, but the error is 0.007 %, far less than an ear can tell.

| Part | Gates / flip-flops / transistors | What it does |
|---|---|---|
| `limits` | 42 / 0 / 463 | makes 0 of a negative frequency and keeps the volume between 0 and 13 |
| `writes` | 11 / 0 / 70 | finds out which register a program writes |
| `pace` | 17 / 3 / 513 | says "step" in 22 of 23 cycles |
| `noise` | 4 / 11 / 753 | a shift register that feeds itself; it repeats after 177,146 steps |
| `voice_minus`, `voice_zero`, `voice_plus` | 387 / 77 / 11,771<!--=u14/sound/voice_minus.transistors--> each | registers, phase, wave, volume and envelope of one voice |
| `mixer_left`, `mixer_right` | 107 / 15 / 3,499<!--=u14/sound/mixer_left.transistors--> each | adds the three and makes one wire out of the sum |

**The wave** comes from the upper four trits of the phase, a number q from -40 to 40. The square is 20 times the sign of q. The triangle is 20 - |q|. The noise takes a new trit from the shift register once in each round.

**Envelope.** A bell begins loud and dies away, a flute swells first. ENVELOPE writes that down as a row of 16 trits, + louder, 0 stay, - softer. It is a shift register: at the end of a beat its lowest trit goes to the volume, and the others move down. The counter of the beat has 15 trits and begins with all of them at -, so its lowest n trits are all + exactly once in 3^n cycles; two trits of the word say how many count. The chip plays the note to its end while the program does something else.

**Left, both, right.** SIDE is one trit. In front of each of the two mixers a gate lets a voice through or not.

**Sound over one wire.** The mixer adds the sum of the voices to a counter of seven trits in every cycle. What is carried out of it is the level of the wire: +, 0 or -. A loud moment gives many + in a row of cycles, a quiet one few. A loudspeaker is much too slow for single cycles and follows the average. This is called sigma-delta modulation, and three levels do it better than two: silence is 0, and not a wild change between + and -.

## The system half

| Part | What it does |
|---|---|
| `post` | 18 flip-flops with the progress code of the start. When a start hangs, the last code says where |
| `power` | remembers 1 (off) or 2 (start again) and ignores every other word |
| `outside` | the macro |

`outside` stays a macro, because a circuit that only follows its inputs cannot make true chance. A real chip would amplify the noise of a resistor. RANDOM is a calculation in the simulator that can be repeated, SECRET comes from the random numbers of your computer. DEBUG and EVENT go to the log and the debugger; no real machine has them.

## Rest costs nothing

While all voices are silent, nothing in this half moves, and the gate simulation leaves the chip out. As soon as one voice sounds, about 1,000 gates are computed in every cycle.

## What is not kept

The phases, the shift register and the counter of the mixer are not part of a saved moment, and the fast engine does not have them. When the gates take over they begin anew. No program can notice, because no port shows them.

## How it was checked

`SystemChipTests` compares chip and devices in every cycle with random reads and writes. For the speaker it works out from the contract what the wire must do, cycle by cycle, for every wave and several volumes, and counts the waves of a tone. The same runs with the transistor simulation.

## Questions

1. (School) What does FREQUENCY 440 do to the phase in one step? (Answer: it adds 440. After 4,782,969 / 440 = 10,870 steps the wave begins again.)
2. (College) Why does a reset set all trits of `noise` to +? (Answer: from all zeros the register would never get away. The difference of two zeros is zero.)
3. (College) Two voices with volume 13 and the same square wave. How large is the sum? (Answer: 20 · 13 · 2 = 520, so the wire is + in 520 of 2,187 cycles.)
