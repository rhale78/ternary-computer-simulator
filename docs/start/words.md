# Words

**Level:** all
**Time:** look-up page
**You will have:** the words of this project in a sentence or two each. The big glossary is [in the book](../book/5-inside/14-glossary.md).

**trit**: one digit with three values: minus, nothing, plus. Written `T`, `0`, `1`. Like a bit, but with three states.

**tryte**: nine trits. The box of memory that has an address. It holds 19,683 values, from −9,841 to +9,841.

**word**: two trytes, 18 trits. The size of a register of the processor, and of most numbers in a program.

**balanced ternary**: counting with the places 1, 3, 9, 27 and so on, where each digit is −1, 0 or +1. Every whole number, also a negative one, has exactly one way to be written.

**base 27**: three trits in one sign. It is to ternary what hexadecimal is to binary. `0z2U` is a number in base 27.

**ternary**: made of threes. A ternary computer has wires with three states.

**binary**: made of twos. Nearly every computer today.

**TERN-1**: the computer that is imagined: processor, board, disk, screen, keyboard and the rest.

**TernarySim**: the program that plays TERN-1 on your own computer, so that you can use it and look into it.

**TernDOS**: the operating system of TERN-1. It looks like the DOS of the 1980s: a prompt, commands and files.

**T18**: the processor of TERN-1. "18" is the width of a word in trits.

**chip**: one part of the board with a job: processor, memory, video, disk. TERN-1 has 25, called U1 to U25.

**gate**: a small circuit that works out one output from its inputs. A processor is made of many thousands. Its parts are transistors.

**transistor**: a switch that another wire turns on and off. Here it is a switch with three voltages: −5 V, 0 V and +5 V.

**macro**: a chip that is computed as code, not gate by gate. Memory is one. A picture of its inside is drawn, but not simulated.

**engine**: the part of TernarySim that computes the machine. The fast engine runs instructions, the gate engine computes every gate, the transistor engine every transistor.

**instruction**: one order to the processor: add, load, jump.

**assembly**: the instructions written as text, one line each. `ASM` turns it into a program.

**compiler**: a program that turns a language like C into instructions. `CC` is the compiler of Tern C.

**register**: a drawer inside the processor. It holds one word and is quick to reach.

**pipeline**: the processor works on five instructions at once, each in another stage, like cooks on an assembly line.

**cache**: a small, quick memory inside the processor that keeps what was used lately.

**interrupt**: a signal that makes the processor stop what it does, answer something, and go back.

**DMA, block mover**: a chip that copies memory by itself, so that the processor can do something else.

**prompt**: the `C:\>` that says the computer waits for a command.

**drive C, drive H**: C is the disk of the machine. H is a folder of your real computer.

**sample**: a short program in `C:\SAMPLES`, to read and change.

**Tern C**: a C for this computer, with extras for threes.

**Tercet**: a language made for this computer: objects, three-valued logic, code that watches data and events.

**gateway**: the way out of the simulated network to the internet. It is off until you switch it on.

**recalled**: in the book, a fact taken from the literature and not checked here. Other numbers are computed by a program that is named, or measured on the running machine.
