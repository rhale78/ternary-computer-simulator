# Why ternary?

**Level:** Start to School. The table is for everybody, the numbers behind it for readers who like them.
**Time:** 10 minutes
**You will have:** an honest list of what three states win and what they lose, and the reason that nearly every computer in the world is binary.

## The short answer

There is no good reason to prefer ternary for a phone. There are good reasons to **learn** with it: it makes you look at things that binary hides. This page says what is true on both sides.

## What ternary wins

| Advantage | Why it is real | How big |
|---|---|---|
| **Negative numbers are free.** | In balanced ternary the digit itself can be minus. You turn every sign around and you have the negative. No sign bit, no "two's complement" trick | A real simplification of every adder and of the rules for subtraction |
| **Rounding is cutting.** | Cut digits off the right and the number is the nearest one. No rounding rule | Nice for numbers with a point |
| **Compare in one step.** | "Less, equal, more" is one sign, not two questions. The T18 has an instruction, `BR3`, that jumps three ways | Fewer instructions in some loops |
| **A digit holds more.** | A trit holds log₂ 3 = 1.585 bits. Fewer wires and digits for the same number | 18 trits hold 387,420,489 values, as 28.5 bits would |
| **Radix economy.** | If you count "number of digits times the number of states of a digit", the best base is e = 2.718. Of the whole numbers, 3 wins against 2 | **5.4 % less** than binary for large numbers, in this model |
| **Three states are natural for some things.** | yes, maybe, no; true, unknown, false; less, equal, greater | Tercet and the three-valued logic of the book use that |

## What ternary loses

| Disadvantage | Why it is real | How big, here |
|---|---|---|
| **A switch with three positions is harder to build.** | Binary needs a transistor that is on or off. Ternary needs two thresholds | In the gate library of this machine an inverter has 8 transistors against 2 in binary, a minimum gate 16 against 6, a sum cell 36 against 12. **Per bit of information a ternary gate costs 1.7 to 2.5 times as much** |
| **The radix economy is only a model.** | It assumes that a part with three states costs 3/2 of one with two. The real parts cost much more than that | The book measures it ([part 6, chapter 1](../book/6-deep/01-radix-economy.md)): the 5.4 % gain is gone |
| **Less room for noise.** | Three levels in the same range of voltage: each margin is half as wide | To make the same number of errors, the circuit must be about twice as quiet ([part 6, chapter 11](../book/6-deep/11-noise-margins.md)) |
| **Slower, for the same size.** | Moving between levels takes longer when the margin is a bit smaller and the swing is shared | A factor of about 2 in the simple timing model of this machine |
| **Nothing to run on it.** | All the programs, compilers, protocols and files of the world assume bits and bytes | Everything here had to be written again. Even sending a file to another computer needs a translation ([binary.md of the book](../book/3-programming/binary.md)) |
| **No factory.** | Billions have been spent to make binary chips small and cheap | There is no ternary chip behind TERN-1. It exists only as a simulation |

## Why the world is binary

1. **A two-state switch is the simplest thing that works.** On or off. It has the widest margin for noise, and a part that is only on or off is easy to make small.
2. **Boolean logic and the tools came first.** Truth tables, minimising gates, test patterns, languages for describing chips: all were built for two values and are known by millions of engineers.
3. **Size and cost compound.** Every year binary chips became cheaper, which paid for the next year of research in binary chips. A rival has to beat not one machine but fifty years of that.
4. **Software.** Programs, data formats and networks speak bytes.

Some places do use more than two levels:

- **Flash memory.** A cell that stores three bits tells eight levels of charge apart, and one that stores four bits tells sixteen ([Wikipedia, Multi-level cell](https://en.wikipedia.org/wiki/Multi-level_cell)).
- **Three levels in a graphics card.** The wires of GDDR7 memory carry three voltage levels (PAM3), two of them for every three bits. Four levels would carry more, but they are harder to tell apart in the noise ([AnandTech, 2023](https://www.anandtech.com/show/18759/cadence-derlivers-tech-details-on-gddr7-36gbps-pam3-encoding), [Wikipedia, GDDR7](https://en.wikipedia.org/wiki/GDDR7_SDRAM)).

The extra levels pay there because the cell or the wire is the expensive part. In the processor itself, where the gate is the expensive part, binary has won so far.

## A little history

| When | What | How sure |
|---|---|---|
| 1840 | **Thomas Fowler** in England built a calculating machine of wood that worked in balanced ternary | from [Wikipedia, Ternary computer](https://en.wikipedia.org/wiki/Ternary_computer), which lists it; not checked with a primary source |
| 1958 | **Setun**, at Moscow State University, with Nikolay Brusentsov as its lead designer. About 50 were built | [Wikipedia, Setun](https://en.wikipedia.org/wiki/Setun) and [Ternary Computers: The Setun and the Setun 70](https://link.springer.com/chapter/10.1007/978-3-642-22816-2_10) |
| 1969 | Donald Knuth, in *The Art of Computer Programming*, volume 2: "Perhaps the prettiest number system of all is the balanced ternary notation" | the sentence as [Simple Talk](https://www.red-gate.com/simple-talk/opinion/opinion-pieces/power-three-wooden-computer/) quotes it from the third edition; the book itself was not looked up |

TERN-1 is a new design in the same number system. It is not a copy of Setun.

## So why this project?

Because the differences make you see. When negative numbers are free, you notice how many tricks binary needed. When a gate costs four times as much, you notice why nobody builds it. When you can open a gate and see its transistors, the rest of computing stops being magic. The book has a box **Compare with binary** where it matters, and it says "binary is better here" when it is.

## Next

[What is included](what-is-included.md) · [Limits](limits.md) · [The book, part 6](../book/6-deep/README.md)
