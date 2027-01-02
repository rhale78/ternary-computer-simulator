# TernarySim: the simulator

TernarySim simulates a balanced-ternary computer, the **TERN-1**, from the transistor up to an operating system, **TernDOS**. The back end is C# on .NET 11; the front end is a web app in TypeScript. This folder documents the **simulator side**: the C# projects, their command-line tool and the server that the web app talks to. The architecture of the machine itself is in `docs/spec/` (01 instruction set, 02 machine, 03 toolchain, 04 operating system, 05 circuits, 06 web, 07 UI, 08 programming interfaces). **When the code and the spec disagree, the code is right** and this documentation follows the code.

Readers: developers who want to change the code, and advanced students who want to see how a simulator like this is put together. A few words used everywhere:

| Word | Meaning |
|---|---|
| trit | one balanced-ternary digit: -1, 0 or +1 (written `T`, `0`, `1` in text) |
| tryte | 9 trits, -9,841 to +9,841; the unit of memory (`short` in C#) |
| word | 18 trits, -193,710,244 to +193,710,244; the size of a register and an address (`int` in C#) |
| sector | 729 trytes, the unit of a disk |
| engine | something that executes the processor: the fast engine, the gates or the transistors |
| port | a number that `IN` and `OUT` use to talk to a device |

## Pages

| Page | What it covers |
|---|---|
| [engines.md](engines.md) | The three ways to compute, what they share, how the server switches between them, what they cost, how they are kept in agreement |
| [fast-engine.md](fast-engine.md) | The fast engine: predecoding, the inner loop, exact timing, caches, breakpoints, step back, snapshots |
| [devices.md](devices.md) | Every device from the C# side, how the browser feeds them, how to add one |
| [storage.md](storage.md) | Disk images, the TFS file system, the shared folder, the SQLite database, what is where on the computer |
| [command-line.md](command-line.md) | Every command of `tern.exe` with options, examples and output |
| [server.md](server.md) | The server: start-up, REST, WebSocket protocol, safety rules, configuration, logs |
| [in-the-browser.md](in-the-browser.md) | The whole simulator as a web page without a server: how it is built, what works in it, what it keeps |
| [book-format.md](book-format.md) | How to write chapters, slides, worksheets, quizzes and exams for the readable book, and how it is made |
| [development.md](development.md) | Requirements, build, run, test, conventions, recipes for a new instruction, system call, gate and lesson |

## The solution

`TernarySim.slnx` holds ten source projects and nine test projects (one per source project except `Cli`).

| Project | Role |
|---|---|
| `TernarySim.Core` | Balanced-ternary arithmetic (`T3`) and the contracts that other projects share: `ISectorStore`, `IHostFiles`, `HostError`, `CpuState` |
| `TernarySim.Isa` | The T18 instruction set as data (`InstructionSet`), instruction encoding and decoding, the reference arithmetic (`Semantics`), the disassembler |
| `TernarySim.Circuits` | A hardware description language (`Design`, `ModuleBuilder`), the standard cells (`Gates`), the gate-level simulator, the transistor-level simulator (`Transistors/`), timing analysis, schematic placement |
| `TernarySim.Machine` | The computer: `Computer`, `MemorySystem`, the devices, the fast engine and its timing model, snapshots |
| `TernarySim.Hardware` | The TERN-1 as circuits: the T18 CPU (pipeline, ALU, caches, predictor), the board with its chips, and `GateEngine`, which clocks it |
| `TernarySim.Toolchain` | Assembler, C compiler, program builder, program and symbol file formats |
| `TernarySim.Storage` | The TFS file system, disk images, the shared-folder bridge, the SQLite database |
| `TernarySim.SystemImage` | Builds TernDOS from `os/` into a ROM and a disk; `HeadlessSession`, which boots it without a browser; `KeyMap` |
| `TernarySim.Cli` | `tern.exe` |
| `TernarySim.Server` | The ASP.NET Core server: REST, WebSocket, the machine thread |

There is no separate persistence project: persistence is `AppDatabase` in `TernarySim.Storage`.

```mermaid
flowchart TD
    Core[Core]
    Isa[Isa] --> Core
    Circuits[Circuits] --> Core
    Machine[Machine] --> Core
    Machine --> Isa
    Storage[Storage] --> Core
    Toolchain[Toolchain] --> Core
    Toolchain --> Isa
    Hardware[Hardware] --> Core
    Hardware --> Isa
    Hardware --> Circuits
    Hardware --> Machine
    SystemImage[SystemImage] --> Machine
    SystemImage --> Toolchain
    SystemImage --> Storage
    SystemImage --> Isa
    Cli[Cli<br/>tern.exe] --> Hardware
    Cli --> SystemImage
    Server[Server<br/>ASP.NET Core] --> Hardware
    Server --> SystemImage
```

Arrows point at what a project depends on. To keep the diagram readable, `Cli` and `Server` are shown with their two most important dependencies; both reference every other source project (`Core`, `Isa`, `Circuits`, `Hardware`, `Machine`, `Toolchain`, `Storage`, `SystemImage`). The important structure is that `Machine` knows nothing about circuits, and `Hardware` builds the circuits on top of `Machine`'s device objects.

The web app is not part of the .NET solution. It lives in `web/` and talks to the server over REST and one WebSocket.

## What a run looks like

```mermaid
flowchart LR
    subgraph Browser
        UI[React views]
        WS1[WebSocket client]
    end
    subgraph Server["TernarySim.Server"]
        S[ClientSession]
        H[MachineHost<br/>machine thread]
    end
    subgraph Machine
        C[Computer<br/>memory and devices]
        F[FastEngine]
        G[GateEngine]
    end
    UI <--> WS1 <-->|JSON and binary frames| S <--> H
    H --> F --> C
    H --> G --> C
    H -.->|files| D[(data folder:<br/>disk.tfs, share,<br/>ternarysim.db)]
```

The server owns **one** machine, with one thread (`MachineHost`) that runs it in slices of 5 ms. Browsers are only windows onto that machine: any number of them can connect, and each says which blocks of information it wants and how often.

## From a key press to pixels

The path of one key press, with the files that do each step. The example is a user typing `c` at the TernDOS prompt in the Screen view.

| # | Where | What happens |
|---|---|---|
| 1 | `web/src/screen/keyboard.ts` | `Keyboard.handle` turns the browser's `KeyboardEvent` into a machine key code (0 to 121) and a character. Letters are mapped by what they print, so other layouts work; F1 to F12 are codes 96 to 107. |
| 2 | `web/src/screen/ScreenView.tsx` | Sends `{"t":"key","code":67,"char":99,"down":true,...}` through `connection.send`, and again with `down:false` on release. Typed or pasted text goes as `{"t":"text","text":"..."}`. |
| 3 | `web/src/net/client.ts` | `MachineConnection` sends the JSON text frame on the WebSocket `/ws`. Subscriptions from all views are merged and sent once per microtask. |
| 4 | `src/TernarySim.Server/Machine/ClientSession.cs` | `ReceiveLoop` reads the message (at most 1 MiB) and deserialises it. |
| 5 | `MachineHost.Receive` | Does not touch the machine. It posts the work to the **machine thread** (`Post`). |
| 6 | `MachineHost.Obey` and `Key` (`MachineHost.Commands.cs`) | On the machine thread: `Computer.Keyboard.Press(code, char, shift, ctrl, alt)`. Text is queued and `FeedKeyboard` presses and releases one key at a time, when the keyboard queue is empty. |
| 7 | `src/TernarySim.Machine/Devices/KeyboardDevice.cs` | Queues the event word and holds **interrupt line 1**. `ExpectChange` asks for the next frame early, so the key shows its effect soon. |
| 8 | `FastEngine.RunUntil` | At the next round, the CPU has I set and `InterruptPending` is true, so `AcceptInterrupt` runs: it saves the state and jumps to the vector `-10 - line` = -11. |
| 9 | `os/kernel/trap.asm`, `os/kernel/irq.c` | `trap_entry` saves the registers; `interrupt(line, ...)` calls `kbd_interrupt()`. |
| 10 | `os/kernel/kbd.c` | `kbd_interrupt` reads `PORT_KEYSTATUS` and `PORT_KEYDATA`, skips releases and plain modifiers, handles hot keys (switching consoles), and puts the event in the queue of the visible console with `put_key`, which wakes a program that waits for it. |
| 11 | The program | The shell reads the key with `SYS_READKEY` (`kbd_read`) or a line editor (`os/kernel/line.c`), and echoes the character through `con_write` (`os/kernel/console.c`). |
| 12 | `console.c` | `con_write` writes the character and its colour attribute into the console's page in **VRAM** (centre address 1,594,323) and updates the cursor register of the video device. |
| 13 | `MachineHost.Frames.cs` | Every frame (default 30 per second, at most 60), `BuildFrame` calls `AddScreen`: it reads `Video.Start`, `Cursor`, `Shape`, `Border` and the palette, and copies the 2,000 cells (or the 243 × 162 pixels in graphics mode) out of VRAM into a **screen block** of the frame. |
| 14 | `ClientSession.SendLoop` | Sends the whole frame as one binary WebSocket message. While a frame is on its way, no new frame is built for that browser. |
| 15 | `web/src/net/client.ts`, `frames.ts` | `decodeFrame` splits the frame into blocks and routes the screen block to `web/src/screen/feed.ts`. |
| 16 | `feed.ts`, `painter.ts`, `picture.ts` | `feed.ts` keeps the latest picture as an `Int16Array` and tells listeners; `Painter` draws the cells with the glyphs of `font.ts` onto a canvas; graphics mode is drawn from the pixels by `picture.ts`. |

The same typed line, measured through a real server and a WebSocket client (`calc 6 * 7` and Enter sent as one `text` message; times in ms since connecting): the message left at 1545, the server announced `COMMAND` as the current program at 1568, `calc` loaded at 1581 and ended at 1592. About 47 ms from the text to the end of the program, with the machine running at its normal 5 MHz and the fast engine. One measurement, over localhost, not a benchmark.

Typed text reaches the machine one key at a time, not all at once: the keyboard queue holds only 243 events, and the program reads them as fast as it runs.

## The web app, by view

The web app has fourteen views (`web/src/app/views.ts`). Each lives in its own folder, subscribes to the blocks it needs and ignores the rest. The server builds a block only when someone wants it.

| View | Title | Folder | Blocks it asks for |
|---|---|---|---|
| `screen` | Screen | `web/src/screen` | `screen`, `status` |
| `explorer` | Circuits | `web/src/explorer` | `status`, plus nets and transistors it watches |
| `datapath` | Processor | `web/src/datapath` | `status`, `pipeline` (the live picture of the processor: what each stage holds, with the `where` fields `stage` and `busNote`) |
| `code` | Code | `web/src/debugger` (`CodeView`) | `status`, `cpu`, `trace` |
| `machine` | Registers and memory | `web/src/debugger` (`MachineView`) | `status`, `cpu`, `os`, memory windows |
| `pipeline` | Pipeline | `web/src/debugger` (`PipelineView`) | `status`, `pipeline` |
| `caches` | Caches | `web/src/debugger` (`CachesView`) | `status`, `pipeline`, `caches`, `stats`, `os` |
| `system` | Operating system | `web/src/debugger` (`SystemView`) | `status`, `os` |
| `performance` | Performance | `web/src/performance` | `status`, `stats` |
| `scope` | Logic analyser | `web/src/scope` | `status`; the waves come from `POST /api/capture`, which runs on a copy of the board and does not move the machine |
| `signals` | Video signals | `web/src/signals` | `screen`, `devices`, `status`; the traces are computed in the browser |
| `lessons` | Lessons | `web/src/lessons` | `status`, `screen` |
| `lab` | Circuit lab | `web/src/lab` | none; the lab simulates in the browser and saves its circuits through `/api/lab` |
| `files` | Files | `web/src/files` | `status`, `os` |

The serial link (the cable to a second TernarySim, `GET` and `PUT /api/link`, `/ws/link`) is not a view: it is set in the settings dialog (`web/src/link/SerialCable.tsx`), and so is the network (`/api/network`, `/ws/network`, `web/src/network/NetworkPlug.tsx`). The connection, the frame decoder and the stores that all views share are in `web/src/net/` (`client.ts`, `frames.ts`, `protocol.ts`, `stores.ts`, `api.ts`). The protocol is in [server.md](server.md).

## Where to start reading the code

| If you want to know | Start in |
|---|---|
| What an instruction does | `src/TernarySim.Isa/InstructionSet.cs`, `Semantics.cs` |
| How the fast engine runs | `src/TernarySim.Machine/Engine/FastEngine.cs`, then `FastEngine.Loop.cs` |
| How a device works | `src/TernarySim.Machine/Devices/` and `Computer.cs` |
| How the CPU is built from gates | `src/TernarySim.Hardware/Cpu/T18.cs`, `PipelineCore.cs` |
| How the board is wired | `src/TernarySim.Hardware/Board/Board.cs` |
| How the machine is switched between engines | `src/TernarySim.Server/Machine/MachineHost.Run.cs` |
| How a program is built | `src/TernarySim.Toolchain/ProgramBuilder.cs` and the `tern` commands |
| How TernDOS boots | `os/bios/bios.asm`, `os/kernel/main.c` |
