# The schematics of the TERN-1

Ninety-four SVG pictures of the machine, from the whole board down to single transistors. Most are **generated from the design**, not drawn from memory. This page says which ones, how, and how to make them again.

## What each picture is made from

| Pictures | How they were made | Agrees with the design? |
|---|---|---|
| `gate-*.svg` (9 files) | **Generated.** The generator reads the structural Verilog of `tern export verilog TERN1`, takes one module, and lays its parts out in layers by data flow. Wires between neighbouring layers are drawn; other nets are labelled stubs. | Yes, by construction: every part and net is in the netlist |
| `block-alu.svg`, `block-core.svg`, `chip-u*.svg` (22 files) | **Generated** the same way, one level only: the parts of the module are boxes. Chips that are macros (RAM, ROM, video, input, disk, system port) have no parts: only their pins are drawn | Yes |
| `board.svg` | **Boxes placed by hand**, six bus rails, and the taps (which chip is on which bus) read from the netlist of `TERN1` | Taps: yes. Positions: chosen by hand |
| `board-wires.svg` | **Generated**: the 60 nets that are shared by several chips, against the chips | Yes |
| `transistors/<CELL>.svg` (31 files) | **Generated** from `tern export transistors`, which writes the placement that the web client's circuit view uses (`Schematic.For`, `SchematicPlacer`): the same devices, wires and rails as the explorer in the browser | Yes |
| `transistors/<CELL>-states.svg` (24 files: the gates with one or two inputs; not AND3, OR3, MUX2, MUX3, the flip-flops and TBUF) | **Generated** from the same file: one panel per input combination, with the conducting devices in green and every wire coloured by its level (blue −, grey 0, orange +). The levels come from the switch solver | Yes |
| `wave-clock.svg`, `wave-bus-cycle.svg`, `wave-video-frame.svg` | **Drawn by the generator from stated rules** (the clock phases of `docs/hardware/board.md`, the 1 + W cycles of a transaction, the numbers of the video beam in `docs/spec/02-machine.md`). They are not captured from a running machine | Follows the specification |
| `wave-serial-character.svg` | **Computed** by the generator from the line code of `docs/hardware/serial.md` (the tryte 5 and the tryte −42) | Follows the code of the line |
| `wave-bus-handover.svg` | **Data copied** from the capture printed in `docs/hardware/block-mover.md` (cycles 36 to 52 and 64) | Yes, it is that capture |
| `diagram-network-check.svg` | **Hand-drawn** from `NetworkPort.NextCheck` in `src/TernarySim.Machine/Devices/NetworkPort.cs` | Follows the code; not generated |

`MANIFEST.txt` lists every file with a title, the number of parts and the module it came from.

## Things to know

* **A "slice" of the ALU** is not drawn as a single-trit slice. The ALU is drawn as its block (`block-alu.svg`) and the logic unit at gate level (`gate-logic-unit.svg`), because the design has no separate one-trit module of the ALU.
* The **layered layout** of the gate-level pictures is simple. It is clear for the small modules (full adder, register, interrupt line) and gets crowded for the larger ones (the port decoder, the bus unit). Look at the Verilog when in doubt.
* Instance counts of gates differ between two tables of `docs/hardware/gates.md` (INV 101 in the summary table and 68 in the table of binary cells, for example). The book does not quote instance counts of gates; it quotes only transistors per cell, which come from the transistor files.

## How to make them again

You need the built CLI (`dotnet build src/TernarySim.Cli`) and Node (no packages).

```
node tools/book-schematics/main.mjs --tern artifacts/cli/bin/TernarySim.Cli/debug/tern.dll
```

Options: `--out` (default `docs/book/4-machine/schematics`), `--work` (default `artifacts/book-schematics`, where the Verilog and the transistor JSON are written), `--reuse` (do not export again if the work folder has the files). The program then writes all pictures and `MANIFEST.txt`.

The tables of chapters 3 and 13 come from the same exports:

```
node tools/book-schematics/tables.mjs gates artifacts/book-schematics
node tools/book-schematics/tables.mjs pins  artifacts/book-schematics
```

The export of the transistor drawings is `tern export transistors [cell] [-o folder]` (the test is `TransistorDrawingJsonTests` in `tests/TernarySim.Circuits.Tests/Export`).

## Index

| Level | Files |
|---|---|
| Board | [board.svg](board.svg), [board-wires.svg](board-wires.svg) |
| Chips | [U1](chip-u1-t18.svg), [U2](chip-u2-system-controller.svg), [U3](chip-u3-memory-controller.svg), [U4 to U6](chip-u4-u6-ram-bank.svg), [U20 to U22](chip-u20-u22-upper-ram-bank.svg), [U7](chip-u7-rom.svg), [U8](chip-u8-video.svg), [U9 and U24](chip-u9-interrupt-controller.svg), [U10](chip-u10-timer.svg), [U11](chip-u11-keyboard-mouse.svg), [U12](chip-u12-disk.svg), [U13](chip-u13-host-bridge.svg), [U14](chip-u14-system-port.svg), [U15](chip-u15-serial.svg), [U16](chip-u16-network.svg), [U17](chip-u17-counters.svg), [U18](chip-u18-pins.svg), [U19](chip-u19-block-mover.svg), [U23](chip-u23-clock.svg), [U25](chip-u25-math.svg), [U26](chip-u26-watch.svg), [U27](chip-u27-binary.svg) |
| Parts of the processor | [core](block-core.svg), [ALU](block-alu.svg) |
| Gate level | [full adder](gate-full-adder.svg), [ripple adder](gate-ripple-adder-3.svg), [word register](gate-word-register.svg), [port decoder](gate-port-decoder.svg), [bus unit](gate-bus-unit.svg), [logic unit](gate-logic-unit.svg), [interrupt line](gate-interrupt-line.svg), [hazard unit](gate-hazard-unit.svg), [condition check](gate-condition-check.svg) |
| Transistor level | [STI](transistors/STI.svg), [NTI](transistors/NTI.svg), [PTI](transistors/PTI.svg), [BUF](transistors/BUF.svg), [MIN](transistors/MIN.svg), [MAX](transistors/MAX.svg), [NMIN](transistors/NMIN.svg), [NMAX](transistors/NMAX.svg), [SUM](transistors/SUM.svg), [CONS](transistors/CONS.svg), [ANY](transistors/ANY.svg), [MUL](transistors/MUL.svg), [LEAD](transistors/LEAD.svg), [SAME](transistors/SAME.svg), [GATE0](transistors/GATE0.svg), [MUX2](transistors/MUX2.svg), [MUX3](transistors/MUX3.svg), [ISZ](transistors/ISZ.svg), [ISP](transistors/ISP.svg), [INV](transistors/INV.svg), [AND2](transistors/AND2.svg), [AND3](transistors/AND3.svg), [OR2](transistors/OR2.svg), [OR3](transistors/OR3.svg), [NAND2](transistors/NAND2.svg), [NOR2](transistors/NOR2.svg), [XOR2](transistors/XOR2.svg), [XNOR2](transistors/XNOR2.svg), [TBUF](transistors/TBUF.svg), [DFF](transistors/DFF.svg), [DFFERZ](transistors/DFFERZ.svg). Gates with one or two inputs have a `-states.svg` twin |
| Waves and diagrams | [clock](wave-clock.svg), [bus cycle](wave-bus-cycle.svg), [bus hand-over](wave-bus-handover.svg), [serial character](wave-serial-character.svg), [video frame](wave-video-frame.svg), [network check](diagram-network-check.svg) |
