# 06. Server and web protocol

`web/src/net/protocol.ts` defines every message and data shape. This file explains the behaviour behind them. If you change a shape, change it there and in the C# records in the same edit.

## Server

`src/TernarySim.Server`: ASP.NET Core, one process, `http://localhost:5117`, bound to loopback only. It serves the built web app from `web/dist`, the WebSocket at `/ws` and REST under `/api`. During development Vite (port 5173) proxies `/api` and `/ws`.

Data lives in `data/` in the repository root (git-ignored), or in the folder given with `--data`:

| Path | Content |
|---|---|
| `data/disk.tfs` | drive C, created from the system build on first start |
| `data/system/` | ROM, symbol files (those of the programs in `symbols/`), the record of the system files on drive C (`files.txt`), build stamp. Rebuilt when a file in `os/` or a toolchain assembly is newer |
| `data/share/` | drive H, the shared folder on the real computer |
| `data/ternarysim.db` | SQLite: settings, snapshots, progress, diagnostics |
| `data/logs/` | Serilog files, 7 days |

A rebuild of the system replaces only the files that belong to the system on drive C (kernel, `C:\LIB`, `C:\BIN`, `C:\SAMPLES`, `C:\HELP`, `COMMAND.EXE`); files made by the user stay.

Rules for this update (2026-12-26). The setup writes down which files it has put on drive C, with a hash of each content, in `data/system/files.txt`.

- A file that is in the record but not in the new system is deleted, if its content is still the recorded one.
- A file with another content was changed by the user, and one that is not in the record is the user's. Both stay, even when the new system has a file of this name. A notice names them.
- A record counts only for a disk with the kernel it names. After a backup of drive C or a saved moment of another system was loaded, there is no record.
- Without a record all files of the system are replaced. Deleted are only `C:\BIN\X.SYM` beside a program X of the system and the files of QB in `C:\BIN` and `C:\HELP`, and only if their content or the sources they name show that a system build wrote them. A program in `C:\BIN` whose `.SYM` names a source of the user stays.
- When there is not enough room, nothing is changed: the old system stays whole, and a notice says how many trytes are missing.
- When a program could not be built, nothing is deleted.

A snapshot holds the machine and drive C. Loading one therefore also replaces drive C; drive H stays as it is. It does not hold the caches, the branch history, the recording for `back` or the clock speed. REST: `GET` and `POST /api/snapshots`, `PUT /api/snapshots/{id}` with `{name}` renames (and makes an automatic entry the user's), `POST /api/snapshots/{id}/load` takes an optional `{keep, run}`: `keep` saves the present machine first under that name with `automatic` set and answers that entry, `run` says whether the machine runs after the load. `automatic` entries are replaced by the next one. `DELETE /api/snapshots/{id}`.

**Safety.** The server can read and write the shared folder and runs whatever the page tells it to, so it must not take orders from other websites: reject WebSocket upgrades and every request except GET whose `Origin` is not this server or the Vite development server, and reject requests whose `Host` is not localhost or 127.0.0.1. Sizes are limited (uploads 4 MB, messages 1 MB). Every answer carries a content policy that keeps the page from loading or sending anything elsewhere and from being framed.

**The book** (2026-12-26). `/book/` serves the readable book that the build of the web app puts into `web/dist/book` (`tools/book`, docs/simulator/book-format.md). If it is missing, the answer is a page that says how to build it. There are three policies, and what is on no list gets the strictest one:

| Answer | Policy |
|---|---|
| `index.html` and the addresses of the app, and the built `.js`, `.css` and `.woff2` files in `assets/` | the app's: scripts of this server, which may talk to this server |
| pages of the book | scripts, styles, fonts and pictures of this server; no connection, no form, no frame |
| everything else: `/api`, pictures opened alone, other files | nothing at all (`default-src 'none'; sandbox`) |

A path is answered with 404 when, after decoding, it holds a colon, a backslash or a control character, or a name in it ends with a dot or a blank: Windows would open the same file under such a name.

### Starting it

| What | Command, from the repository root in Git Bash |
|---|---|
| Normal | `dotnet run --project src/TernarySim.Server` |
| **Private copy for development** | `src/TernarySim.Server/run.sh <tag> <port>`, for example `src/TernarySim.Server/run.sh webui 5201` |
| Private copy with a Vite server on another port | `src/TernarySim.Server/run.sh webui 5201 --origin http://localhost:5174` |

The private copy builds into `artifacts/<tag>`, keeps its data in `artifacts/<tag>/data` and does not open a browser. If the build fails because someone is in the middle of an edit, it starts the last good build from `artifacts/server-good`. Stop it with Ctrl+C or by its own PID.

Options: `--port`, `--data`, `--os`, `--web` (folder of the built web app), `--origin` (accept orders from one more page address), `--network` (other computers on the local network may watch, never control: docs/simulator/server.md), `--no-internet` (the gateway is locked off for this run), `--no-browser`.

## The machine thread

One dedicated thread owns the `Computer`, the `FastEngine` and the `GateEngine`. Everything else posts work to it and waits for the answer; nothing else touches the machine. One machine is shared by all browsers.

The loop runs in slices of about 5 ms: apply queued work, run the cycles that are due for the requested clock, build frames for clients whose turn has come. With the clock at 0 (as fast as possible) it runs full slices. When the machine waits in HLT it advances time without burning host CPU.

### Which engine runs

| Mode | Nobody watches circuits | Someone watches circuits |
|---|---|---|
| `fast` | fast engine | fast engine; circuit views show the last known state |
| `gates` | gate engine, as fast as it goes | same |
| `transistors` | transistor engine | same |
| `auto` | fast engine | clock within reach of the gate engine: gate engine only. Faster clock: fast engine, and in every frame a burst of real gate cycles, so what is shown is always a real moment of the running program |

Watching means a `watch` list with circuit items, or a subscription to `pipeline`. While `record` is on, a running machine in `auto` stays on the fast engine, because only that one can record. Engines change over at instruction borders with `GateEngine.Load` and `Store`, or `Rewind` while the machine is paused, so that nothing runs because the user changes something.

`circuitShare` tells the browser how much of the time was computed in circuits, and the browser says so in words.

### The clock chip

The message `clockSync` with `mode` `second`, `five` or `never` says how often U23 takes over the time of the host, and `syncNow` does it once. `status` has `clock: { sync, ahead }`, where `ahead` is the difference in seconds that a program has set. Setting and battery (time, host time at that moment, difference) are stored under the key `clock` when the setting or the difference changes, at power off and when the server ends.

### Stepping

- `phase`: a quarter of a clock cycle, only meaningful with circuits. Phases 0 to 3 are `-`, `0`, `+`, `0`; registers change on the way into `+`.
- `cycle`: one clock cycle in the gate engine.
- `instruction`: fast engine unless circuits are watched. On the circuits an instruction step lets one instruction at a time through: a machine that stands still shows the next instruction alone, with the pipeline held, so that registers, code, pipeline and gates speak of the same instruction. A machine that runs may finish what is in the pipeline.
- `fetch`: goes back to the start of the fetch of the present instruction, alone in the pipeline, with the processor held; clock steps then show its whole way through the CPU. Needs circuits; without them the server says so and does nothing.
- `over`, `out`: run on the fast engine, like `line` and `into`. When circuits are watched they take over the state at the end.
- `line`: until another source line begins in the same or a calling function.
- `into`: until another source line begins, also in a called function.
- `back`: undo one instruction; needs `record`.

The status block carries `where` (address, text, symbol, source line, `unit`, `unitText`, `busText`). When the circuits run it also has `busNote`, the reason why nothing is on the bus, if one is worth telling ("the data cache has the answer"), and `stage`, how far the present instruction has come: `fetch`, `decode`, `execute`, `memory` or `writeback`. `stage` is empty when the circuits do not run; the texts then speak of the instruction as a whole. Shapes: `protocol.ts`.

Stepping while running pauses first. After every step a frame goes out at once. A step of many (`count`) runs in slices like everything else: until it is done the status says running, and `pause` ends it early.

## Frames

A frame holds only blocks that changed. Browsers ask for at most 60 frames per second; 30 is the default. If a browser reads too slowly, skip frames instead of queueing them.

The screen is one block: text 8 KB, graphics 79 KB, fine graphics 210 KB. Of a fine picture only the rows that changed travel, as runs of whole rows; the first block after `subscribe` and after a change of the mode is whole, and the browser puts the runs into the picture it has. The layout is in `protocol.ts`. Measured on 2026-12-25 with a window of 200 x 120 pixels gliding over a picture: 53 KB per frame, under 1 ms of server time for each.

`status` goes out at least twice per second. `stats` and `os` at most 5 times per second.

## Knowing what runs

The kernel reports loaded programs and task switches through port 98 (02-machine.md). The server keeps a list of images (ROM, kernel, programs), reads their symbols from `data/system` (the programs of the system are known by a hash of their content) or from the `.SYM` file on the disk, and uses them for `where`, disassembly, source view, stack and breakpoints by line. Sources come from the `os/` folder, from the disk, or from the shared folder.

`devices` holds the registers of every chip with registers at the cycle on show (`DeviceReader`): keyboard queue, mouse, video with palette and beam, disk, host bridge, clock, sound, system port, serial port, network, counters, pins with what is connected outside, the block mover, and the cables behind their sockets. Reading it takes no key out of the queue, clears no flag and draws no random number. It is built only while somebody is subscribed to it.

The message `pins` moves the switches outside the header J10. With `held` the wires belong to this browser and come off when its connection ends. `levels` has 21 entries: the 18 pins (A0 to A8, B0 to B8), then IN of the counters -1, 0 and +1; `null` takes the wire off, and entries that are left out change nothing. `devices.pins.outside` gives the same list back. The switches are outside the computer: they work without power and while the machine stands still, where the wires show the new level at once, and a reset does not move them.

`os` is read straight from memory at the kernel symbols `proctab`, `locktab` and the memory list, with the layouts from 04-os.md, without disturbing the machine.

## Capturing signals

`POST /api/capture` records chosen wires over 9 to 729 clock cycles for the logic analyser (shapes in `protocol.ts`). At most 32 signals, each a port of a part or a net inside it; wrong names are all listed in the error.

The machine thread only hands over its state, which takes a few milliseconds. The cycles are computed in the gates of a **copy** on another thread, so keys, ports, files and the cycle count of the real machine are never touched. If the machine runs on the fast engine, the copy starts with that engine's caches and branch history; if a circuit is live, every flip-flop is copied. The answer says so in `note`, and `ahead` is true when the machine stood still and the capture shows what it will do next. While the circuits compute every cycle, `now` begins at the very cycle on show, and `note` says when the machine itself has yet to come to the last one.

- `trigger`: `now`, `value`, `change`, `address`, `interrupt`, `wrongGuess`, `cacheMiss`. `before` keeps up to 81 cycles before the event; there are fewer when it comes sooner than that, or when a key led to it. While the machine runs, an interrupt that comes too soon is passed over and the next one is shown.
- `address` and `interrupt` watch the running program itself on the fast engine, which saves its state now and then, and the way to the event is run again in the copy, with the caches and the disk as they were. At an unlimited clock, waiting for an address slows the program as much as a breakpoint does. The other events are looked for ahead in the copy, which does not see keys pressed in the meantime.
- After 2 seconds without the event the answer is `{ missed }` with a sentence that says what did not happen.
- A copy never touches the shared folder. When the program asks for a file, or resets the machine, the capture ends there and is shorter than asked.
- A signal is a list of changes in quarters of a cycle. A cycle begins where the clock rises to +, so its quarters are + 0 - 0. Only clock wires change within a cycle; all others settle right after the registers have changed.

## Running a program from the browser

`POST /api/compile` with `save: true` writes the source, the `.EXE` and the `.SYM` to the shared folder. The browser then sends the command as `text`, for example `H:\HELLO` and Enter, so the user sees what happens and can do the same by hand.

## The bare machine

`POST /api/bare` runs one program without ROM code, kernel and drive. The host keeps TernDOS as a snapshot in memory together with its disk, its programs and whether it ran, and puts all of it back on `POST /api/bare/leave`; nothing is written to `data`. `status.bare` describes the program meanwhile and is null otherwise. With `from: "disk"` the ROM is the BIOS and the drive holds a boot disk made for the program (`BootMedia.MakeDisk`); with `from: "rom"` the ROM holds a loader and the program (`MakeRom`), and the BIOS comes back with the next load or on leaving. `reset` and switching off and on load the same program again. Saving and loading moments answer 409, and a new disk ends the bare machine. The machine stops by itself at `HLT` with interrupts held off and at a trap whose vector is empty. If the server ends while the bare machine is on, TernDOS is lost in the same way as when it runs: drive C is a file and stays, the memory does not.

`GET /api/strings` looks for texts in memory. Nearly every tryte is a character in most packings, so each candidate is weighed: the likelihood of its trytes as written text against the likelihood as numbers, and it must win by more the more memory is searched. A symbol at its first tryte lowers what is needed. The user's map of memory is a setting per program, `memory-map.<PROGRAM>`: `{ entries: [{ id, name, at, type, length }] }`; the server does not read it.

## The serial cable

The serial port of the machine (02-machine.md, k=10) can be connected to a second TernarySim on the same computer. The user enters its port number and nothing else; the address is always 127.0.0.1.

- `GET /api/link` answers `{ kind, port, state, partner, ownPort, sent, received, errors, note }`. `PUT /api/link` with `{ kind: "none" | "loopback" | "cable", port? }` changes the plug and answers the same. `state` is `none`, `loopback`, `connecting` or `connected`; a cable plugged in on the other side shows as `connected` with `kind: "none"`. The choice is kept in the settings.
- The side where the port was entered opens a WebSocket to `/ws/link` of the other one, with the header `X-TernarySim-Link: <own port>` and the subprotocol `ternarysim-link-1`. **A request with an `Origin` is refused**, whatever it names: browsers always send one and cannot set the header, so no page can plug itself in. If both sides call each other, the call of the lower port stays. The caller follows no redirect and hangs up when the answer does not name the subprotocol, so another program at that port gets nothing.
- A message is binary: 0 to 729 trytes as little-endian int16. The sender never makes an empty one, but the receiver accepts it as a message with nothing in it; an odd number of bytes or a value that is no tryte is an error. At most 6,561 trytes wait for the machine; more are dropped and counted as errors. If the other side goes away, the first one tries again after 1, 2, 4 and from then on every 5 seconds. Close code 4000 means that the user pulled the cable: then nobody tries again.
- While a cable is plugged in, a machine without a speed limit does not run ahead in large portions, because the other side lives in real time.

## The network

The network controller (02-machine.md, k=12) can join a network of copies of TernarySim on the same computer. One is the switch, up to twelve plug into it by its port number. The address is always 127.0.0.1.

- `GET /api/network` answers `{ kind, port, state, station, ownPort, others, sent, received, errors, note }`. `PUT /api/network` with `{ kind: "none" | "switch" | "plug", port? }` changes the plug and answers the same. `state` is `none`, `switch`, `connecting` or `connected`; `others` lists `{ station, port }` of those who have plugged in and is filled only at the switch. The choice is kept in the settings; the default is `none`.
- A plug opens a WebSocket to `/ws/network` of the switch, with the header `X-TernarySim-Network: <own port>`, if it had one before `X-TernarySim-Station: <last number>`, and the subprotocol `ternarysim-network-1`. The rules for the caller are those of the serial cable: no `Origin` (403), no proxy, no redirect. 409 when the other one is not the switch, 503 when all places are taken.
- The first message from the switch is one tryte, the station number, 2 to 13; the switch itself is 1. Every other message in both directions is one frame with its check tryte, little-endian int16, at most 364 trytes.
- The switch passes a frame on by its first tryte and drops it when the second is not the number of the sender. It does not look at the check. At most 81 frames wait for a machine; more are dropped and counted.
- When the connection breaks, the plug calls again after 1, 2, 4 and from then on every 5 seconds until the user chooses something else.
- While a machine is on the network it does not run ahead in large portions.

## The internet gateway

What it does and allows is in [13-internet.md](13-internet.md#part-b-the-gateway). For the page:

- `GET /api/gateway` answers `{ on, anyPublic, entries, works, locked, connections, flows, limits }`. `entries` lists `{ host, ports }`; `ports: null` means all except 25, 465 and 587. `works` is false while it is off and at a plug, where the gateway of the switch counts. `locked` is true after a start with `--no-internet`. `limits` has the numbers the page shows.
- `PUT /api/gateway` with `{ on, anyPublic, entries }` replaces all of it and answers the same as `GET`. An entry that cannot be used gives 400 with the reason, and nothing changes. While it is locked, `on: true` gives 409; the list can still be changed. What the new settings do not allow is cut at once.
- `GET /api/gateway/log` answers the last 500 connections and refusals, the newest first: `{ id, at, station, protocol, name, address, port, allowed, reason, sent, received, times, open }`. `protocol` is `tcp`, `udp`, `ping` or `dns`.
- The rules for orders apply (own origin, loopback). Viewers get 403 for all three.
- The settings are kept under the key `network/gateway`, which `/api/settings` cannot reach. Without them, or when they are damaged, the gateway is off.
- While it is on, `GET /api/network` says station 1 for a machine without a cable.

## Diagnostics and consent

The browser may collect its own frame rate and error reports and post them to `/api/diagnostics`. That is the only non-essential thing this app does, and it happens only after the user accepted it:

- The consent record is `ternarysim.consent` in localStorage: `{ version, decidedAt, categories: { diagnostics, advertising } }`. It expires after 12 months. Reject sets everything to false and deletes anything non-essential.
- `navigator.globalPrivacyControl` counts as Reject without a click. The server also drops diagnostics that arrive with `Sec-GPC: 1`.
- Settings, window layout, lesson progress, saved circuits and the layout cache are functional: the user asked for them.
- There is no other analytics, no third-party script and no request to any other host. Fonts and icons are bundled.
