# User guide

This guide explains how to use the TernarySim web app: how to start, how to look at the machine, how to run and stop it, and how to use the other tools. It describes what the app does, not how the computer inside it is built. For that, see the other documentation folders.

The guide is for everybody from a first-year student to a PhD student. Each page starts with the simple things and goes deeper below.

## The pages

| Page | Read it when |
|---|---|
| [start.md](start.md) | you start the app for the first time, and want a first look at TernDOS and the eight levels |
| [watching.md](watching.md) | you want to see inside: depth rail, code, registers, pipeline, Processor view, circuit explorer, colours, electron flow |
| [running.md](running.md) | you want to control the machine: engines, clock speed, stepping, breakpoints, step back, hardware switches |
| [bare.md](bare.md) | you want to run your own machine code without TernDOS and step through it |
| [tools.md](tools.md) | you need the logic analyser, the lab, the performance view, the files view, the serial cable, the network or the settings |
| [internet.md](internet.md) | you want programs in the machine to reach the internet or your home network, and to know what that opens |
| [teaching.md](teaching.md) | you teach, or study alone, and want to know which lesson fits which course and what to try |

## Words used in the app

| Word | Meaning |
|---|---|
| trit | one ternary digit: `-` (minus), `0` or `+` (plus) |
| tryte | 9 trits, a number from -9,841 to 9,841; the unit of memory |
| word | 18 trits, two trytes; the size of a register |
| base 27 | three trits written as one digit; 27 is 3 to the power of 3 |
| level | one of the eight depths at which the same moment is shown |
| pane | one view in the workspace; up to three stand side by side |
| engine | what computes the machine: fast, gates or transistors |

Numbers can be typed in these forms in every number field: `42`, `0t1T0` or `0t+-0` (trits), `0z01M` (base 27), `0x1F` (hexadecimal) and `'A'` (a character).

## Where the rest of the documentation is

| Folder | Content |
|---|---|
| [../hardware/README.md](../hardware/README.md) | how the circuits work, from the trit to the board |
| [../os/README.md](../os/README.md) | TernDOS: shell, tools, file system, writing programs |
| [../toolchain/README.md](../toolchain/README.md) | Tern C, the assembler, file formats |
| [../simulator/README.md](../simulator/README.md) | the engines, the server, the `tern` command line |
| [../spec/07-ui.md](../spec/07-ui.md) | the design of the interface |
