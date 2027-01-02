# The processor as Verilog

Verilog is the language in which most real chips and FPGA designs are written. TernarySim can write its processor in it. An independent simulator then runs programs on the exported circuit, and the result is compared with our own simulator, down to the number of clock cycles. This page says how, and what is still missing before it runs on a real FPGA board.

An **FPGA** is a chip full of small lookup tables and flip-flops that can be wired up as any circuit. It is binary. So every trit has to become bits.

## Exporting

```
tern export verilog -o verilog              the processor with memory controller, RAM, ROM and a test bench
tern export verilog Alu -o verilog-alu      one module of the board and everything in it, by name
tern export verilog u1/core/execute         or by path
```

| File | Contents |
|---|---|
| `cells.v` | the gates, the flip-flops and the bus driver |
| `rows.v` | rows of equal cells, one per trit, such as `MUX2x18_S` |
| `Alu.v`, `T18.v`, ... | every other module, one file each, with its description as a comment |
| `files.f` | the list of all these files, for `iverilog -c files.f` |
| `testbench.v` | the test bench (not for a single module) |

With `--fast-adder` the processor gets its faster adders. Modules that contain one are then called `AluFast`, `T18Fast` and so on; the plain name still finds them. With `--every-gate` the chips for video and memory can be exported as circuits, one at a time (`tern export verilog VideoChip --every-gate`); their arrays come out as black boxes without contents. With `--small-cache` it gets the [small caches](processor.md#small-and-large-caches), and the names end in `Small`, or in `FastSmall` with both. With `--large-guard` it gets the [large page guard](processor.md#usual-and-large-page-guard), and the names of the modules around it end in `Guard`.

`--program file.asm` also assembles a program for the test bench and runs it on our own gate-level board, so that there is something to compare with. `tern help export` shows all options.

## Two bits for one trit

| Trit | Code | Upper bit "it is −" | Lower bit "it is +" |
|---|---|---|---|
| − | `10` | 1 | 0 |
| 0 | `00` | 0 | 0 |
| + | `01` | 0 | 1 |
| not a trit | `11` | | |

Why this code?

- Negating a trit swaps its two bits.
- 0 is `00`, so an ordinary pull-down resistor pulls a bus to 0, as the resistors on the TERN-1 board do.
- The clock runs −, 0, +, 0. Its lower bit rises exactly once per cycle, and that is the edge all flip-flops use.

The code `11` is never made. A gate that receives it answers `xx` ("unknown") in simulation, and the test bench would print an impossible number.

A word of 18 trits is a vector of 36 bits. Trit *i* is the bits `[2*i+1 : 2*i]`. Signals that only use − and + are written with two bits as well. That wastes some logic, but there is only one rule.

**Example.** MIN, the ternary AND, gives the lower of its two inputs. In `cells.v` it is its truth table and nothing else:

```verilog
        case (in) // B, A
            4'b10_10: truth = 2'b10;     // min(-, -) = -
            4'b10_00: truth = 2'b10;     // min(-, 0) = -
            4'b10_01: truth = 2'b10;     // min(-, +) = -
            4'b00_10: truth = 2'b10;     // min(0, -) = -
            4'b00_00: truth = 2'b00;     // min(0, 0) = 0
            4'b00_01: truth = 2'b00;     // min(0, +) = 0
            4'b01_10: truth = 2'b10;     // min(+, -) = -
            4'b01_00: truth = 2'b00;     // min(+, 0) = 0
            4'b01_01: truth = 2'b01;     // min(+, +) = +
            default: truth = 2'bxx;
        endcase
```

(The comments on the right were added for this page.)

## What is real structure and what is only behaviour

| Part | In Verilog |
|---|---|
| Gates | one small module per kind, made from its truth table. `T3_` stands in front of the name, because FPGA libraries have an `AND2` of their own |
| Flip-flops | a register with one clock edge per cycle, with enable and reset as in the design. They start at their reset value, or at 0, as in our simulator |
| Modules | the same modules, parts, wires and names as in the design. `u1/core/registers/sp` is `u1.core.registers.sp` |
| Bus drivers | `z` when they are off. The bus itself is a `tri0` net, which reads 0 when nobody drives it. Where a bus ends at a port of the outermost module, such as `D` when you export `T18` alone, `pulldown` parts do the same. Both are for simulation only |
| Cache memory (6 × 729 entries, or 6 × 243) | **behaviour**: an array, plus one flip-flop per entry for "in use" |
| RAM and ROM | **behaviour**: arrays, only for simulation |
| Devices, video, clock chip, reset button | not in the test bench. No interrupts arrive, and ports read as 0. If you export a module that contains such a part, the part is an empty box |

**Names.** A character Verilog does not allow becomes `_`, and a Verilog keyword gets `_` behind it. In the design a wire may have the same name as the part that drives it; in Verilog it may not, so the wire gets `_w` behind its name.

**One extra input.** In the design the memory blocks are not wired to the clock, because the simulator tells them when it rises. In Verilog they need the wire, so the caches have an additional input `CLK`, marked with a comment.

**The caches do not fit block RAM.** The large memories in an FPGA answer one clock edge after they get the address. Our pipeline wants the answer in the same cycle. So the tools must build the caches from small distributed memories, which cost logic. Using block RAM would mean changing the pipeline.

## The proof

```
tools/verilog-check.sh            some minutes; needs the .NET SDK and Docker
tools/verilog-check.sh --synth    also translates the processor for an FPGA, some minutes more
tools/verilog-check.sh --random   random programs and random pins instead, compared wire by wire
```

The script exports the circuit, compiles it with [Icarus Verilog](https://steveicarus.github.io/iverilog/) in a throwaway container with all warnings on, and runs three programs from `src/TernarySim.Hardware/Export/Programs`, assembled with our own assembler:

| Program | What it exercises |
|---|---|
| `arithmetic` | carries, MUL with overflow, MULH, DIV, MOD, a trap for division by zero, shifts, logic. The flags are stored after every step |
| `sorting` | loops, loads and stores of words and trytes at odd addresses, CALL and RET, recursion |
| `caches` | switches pipeline, forwarding, prediction and both caches on through CFG, then stores to cached addresses, changes its own code and switches everything off again |

Each runs with three settings of wait states and CFG. The expected result comes from the `GateEngine`, which simulates the whole board. Compared are the clock cycles from the end of the reset to HLT, the number of finished instructions, 9 registers, PC, the flags, 8 special registers, and **every** tryte of RAM that is not 0. The two texts must be equal character by character.

This is the output of a run with `--synth` on 2026-12-24, from the compilation on; the synthesis part follows further down:

```
== Compile: Icarus Verilog version 11.0 (stable) ()
93 files, 0 warnings
== Run and compare
same   arithmetic, 2 wait states, CFG 0: CYCLES 925 INSTRUCTIONS 106 and 76 registers and trytes (23 s)
same   caches, 2 wait states, CFG 0: CYCLES 1899 INSTRUCTIONS 741 and 97 registers and trytes (61 s)
same   sorting, 2 wait states, CFG 0: CYCLES 3959 INSTRUCTIONS 477 and 77 registers and trytes (67 s)
same   arithmetic, 0 wait states, CFG 121: CYCLES 249 INSTRUCTIONS 106 and 76 registers and trytes (15 s)
same   sorting, 0 wait states, CFG 121: CYCLES 1000 INSTRUCTIONS 477 and 77 registers and trytes (46 s)
same   caches, 0 wait states, CFG 121: CYCLES 1350 INSTRUCTIONS 741 and 97 registers and trytes (59 s)
same   arithmetic, 5 wait states, CFG 13: CYCLES 967 INSTRUCTIONS 106 and 76 registers and trytes (18 s)
same   sorting, 5 wait states, CFG 13: CYCLES 4388 INSTRUCTIONS 477 and 77 registers and trytes (48 s)
same   caches, 5 wait states, CFG 13: CYCLES 2741 INSTRUCTIONS 741 and 97 registers and trytes (53 s)
All the same.
```

"0 warnings" means that Icarus Verilog had nothing to say with `-g2001 -Wall`. The seconds depend on how busy the computer is. "Registers and trytes" is the number of compared lines after the first two.

Does the check notice a mistake? To find out, one line of one gate was changed by hand: consensus of + and + gave 0 instead of +. The first program then did not reach HLT within 2,000 cycles; it should take 925.

### Random programs, compared wire by wire

The nine runs above were also the same with `--fast-adder`.

Three programs written by hand test what their author thought of. `tools/verilog-check.sh --random` runs programs that nobody chose:

| Runs | What happens in them |
|---|---|
| 32 random programs | sensible code: loops, calls, traps, code that changes itself, words at any address |
| 32 chaos programs | a ROM full of instructions that make no sense together |
| 2 programs with extreme values | MUL, MULH, DIV and MOD of the largest and smallest numbers, words across the ends of the memories |
| 8 runs with random pins | the processor alone. READY, interrupts, HOLD, CFLUSH, resets and the answers to all reads are noise |

Every combination of the five switches in CFG occurs, with 0 to 8 wait states and with both kinds of adder. A third of the programs is reset in the middle. In every clock cycle the address, data and most control wires of the processor must be equal. At the end of a program (and before a reset in the middle) every output of every gate, flip-flop and module is compared too, except the outputs of single bus drivers, whose bus is compared instead. A wire that is `x` or `z` counts as a difference.

On 2026-12-24 all 74 runs were the same in every cycle: the 66 programs in one run, the 8 with random pins in a separate one. Together that takes seven to ten minutes. Some of the lines (adder, wait states, CFG, cycles, cycle of the second reset or -1, CFG after it, finished instructions):

```
same random1 fast 5 1 600 97 120 59
same chaos3 ripple 3 4 600 -1 117 38
same random3 fast 6 4 600 -1 117 58
same extremes0 ripple 0 121 2500 -1 0 230
same extremes1 fast 0 0 2500 -1 0 230
```

What this does not show: both sides come from the same design, so a mistake in the design itself would be in both. That is what the tests against the instruction set are for (`processor.md`). The devices, the video memory and the rest of the mainboard are not in the comparison. Nor is the circuit that yosys makes: only the exported source was simulated, not the result of the synthesis.

## How large would it be?

The script with `--synth` lets [yosys](https://yosyshq.net/yosys/) translate the processor alone, with caches but without RAM, ROM and devices, into the parts of a Lattice ECP5, a middle-sized FPGA:

```
   Number of cells:              22035
     $_TBUF_                        54
     CCU2C                         192
     L6MUX21                       707
     LUT4                        14923
     PFUMX                        2451
     TRELLIS_DPR16X4               864
     TRELLIS_FF                   2844
```

| Part | Meaning |
|---|---|
| `LUT4` | a lookup table with four inputs: the logic. Almost 15,000 of them |
| `PFUMX`, `L6MUX21` | small selectors that sit beside the lookup tables and join them |
| `TRELLIS_FF` | flip-flops, one bit each. 1,458 of the 2,844 are the "in use" marks of the caches |
| `TRELLIS_DPR16X4` | 16 × 4 bits of distributed memory: the caches. Each is made of lookup tables too, at least four |
| `CCU2C` | binary carry chains. They compute the row numbers of the cache memories |
| `$_TBUF_` | the three-state drivers of the 27 data trits, which belong at the pins |

Logic and caches together need at least 14,923 + 4 × 864 = 18,379 lookup tables. The ECP5 family has chips with about 24,000, 44,000 and 84,000. By this estimate the smallest one would be very full and the middle one comfortable. yosys gives one warning, that its support for three-state logic is limited; its own check of the finished circuit reported 0 problems.

This is only the translation into parts. The parts were not placed and wired, so **we do not know the clock rate**, and nothing has run on a real FPGA.

## What is missing for a real board

1. **Memory.** 6,377,292 trytes of RAM (with the upper RAM) at 18 bits are 114.8 million bits, more than an ECP5 has inside. It needs a memory chip and a controller that answers with READY. The processor waits for READY as long as necessary, so slow memory is no problem.
2. **Pins.** The processor has 66 trits of pins, 132 bits. Memory and processor should therefore sit in the same FPGA.
3. **The shared data bus.** FPGAs have three-state drivers only at their pins. Inside, the bus has to become a selector. A tool can do that by itself, but then a bus nobody drives does not read 0, as it does here. For reads from empty addresses this has to be written explicitly.
4. **Clock and reset.** `CLK` is a trit: connect `{1'b0, clk}`. `RST` must be `01` for at least one rising edge and `10` afterwards.
5. **Speed.** Place and route with real timing limits, and probably work on the longest paths (`timing.md`).
6. **Devices.** At least a serial port or some lamps, or nobody will see that it works.
