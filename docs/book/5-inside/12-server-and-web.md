# 12. The server and the web client

**Level:** Research.
**You need:** [Chapter 11](11-the-simulator.md), and a little of how the web works (HTTP, JSON, a WebSocket). Reading C# and TypeScript is helpful, not required.

You use the TERN-1 in a browser. The browser does not contain a simulator. It contains **a picture of one** and a way to talk to it. The simulator lives in a separate program, the **server**, and the two talk over a socket. This chapter explains that conversation: what is said, how fast, and what is done to make it safe for a program that controls a computer and can read a folder.

**What this chapter rests on.** The text is from `docs/simulator/server.md` and from reading `src/TernarySim.Server` and `web/src`. The frame bytes shown are the reference page's own trace. The two refusals in section 5 were tried again against a running server and answered as quoted. Where I read a source file myself, the text says which one.

## 1. The simple story

A puppet theatre has a **stage** where the puppet moves, a **puppeteer** behind the curtain, and an **audience**. The puppeteer is the server: one person, one puppet. The audience is the browser tabs, and any number of them may watch. Each person in the audience says which part of the puppet they care about ("only the face", "the strings too"), and how often they want to look. Whatever they ask, the puppeteer makes one picture per moment for **all** of them, and does not repeat what has not changed.

## 2. What the server is

`src/TernarySim.Server` is an ASP.NET Core program (Kestrel, minimal APIs, Serilog) that owns **one** simulated computer and lets web pages look at it and control it. It does five things:

| Job | How |
|---|---|
| serves the built web app | files from `web/dist` |
| answers questions that happen once | a **REST API** under `/api/`: compile, read a file, save a snapshot |
| keeps things that happen all the time | **one WebSocket per browser tab** at `/ws`: frames of the screen and the machine state, key presses, run control |
| connects the serial port to another TernarySim | `/api/link`, `/ws/link` |
| joins the machine to a network of copies of TernarySim | `/api/network`, `/ws/network` |

The machine runs on **one thread**, owned by `MachineHost`. Everything that touches the machine is posted to that thread (`Post`, `Ask`, `Inspect`). A tab's messages and the REST handlers never touch it directly. This is why the machine needs **no locks**. It is the same idea as WIN's one-event-at-a-time loop ([chapter 8](08-win-inside.md#2-idea-one-one-thing-at-a-time)) and as the non-preemptive kernel ([chapter 2](02-processes-and-scheduling.md#6-the-kernel-is-not-preemptive)): when everything that touches the data goes through one place, no lock is needed. The thread runs the machine in slices of 5 ms and picks the engine ([chapter 11](11-the-simulator.md#7-how-the-server-chooses)).

```mermaid
flowchart TD
    B[Browser tabs] <-->|/ws| CS["ClientSession<br/>one per tab"]
    B -.->|/api| R[REST handlers]
    CS --> H["MachineHost<br/>one machine thread"]
    R --> H
    R --> F["files, database,<br/>snapshots"]
    H --> M["Computer, FastEngine,<br/>GateEngine"]
    H -.->|serial cable| O[Another TernarySim]
```

**Start.** `dotnet run --project src/TernarySim.Server -c Release -- [options]`, with `--port` (default 5117), `--data` (disk image, shared folder, database, logs), `--os`, `--web`, `--origin`, `--network`, `--no-internet` (the gateway to the real internet cannot be switched on until the server ends) and `--no-browser`. At start it builds everything by hand, starts the machine thread, and in the background `Boot()` compiles the sources in `os/` into the ROM and the disk **if the stored stamp does not match**, opens `data/disk.tfs`, installs it and switches the machine on. The first time takes a few seconds, and until then the status says `The system is being prepared.`

## 3. The conversation

### Text messages (JSON)

On connecting, a tab gets `hello` and `breakpoints`. After that the server sends events when they happen, and the tab sends messages. A message is a JSON object with a field `t` naming the kind.

| From the browser | Effect |
|---|---|
| `subscribe {blocks, fps}` | **replaces** this tab's subscription. `blocks` names what it wants: `status`, `screen`, `cpu`, `pipeline`, `stats`, `os`, `trace`, `caches`, `devices`. `fps` is clamped to 1 to 60 |
| `watch`, `memory` | wires of the circuit; windows of memory (at most 20, each at most 6,561 trytes) |
| `run`, `pause`, `step`, `runTo`, `reset`, `power`, `clock`, `engine`, `features` | control of the machine |
| `key {code, char, down, shift, ctrl, alt}` | a key press or release. `code` is the machine's own key code (0 to 121) |
| `text {text}` | typed or pasted text: queued (up to 100,000 characters) and given to the keyboard one key at a time as the machine takes them |
| `mouse {col, row, px, py, buttons, wheel}` | position in text cells (0..79, 0..24) and pixels (0..242, 0..161; in fine graphics 0..647, 0..485) |
| `setRegister`, `setMemory`, `record` | change a stopped machine; turn the undo log on |

A message that is not valid JSON, or has a field of the wrong type, is answered with a `notice` of level `error`, and nothing else happens. The input is read with `NumberHandling.Strict`: a string where a number is expected, or a `null` where it must not be, is **refused with a reason** instead of being turned into a zero.

### Frames (binary)

The screen, the registers and the memory are sent as **binary** messages, called frames. A frame has a 16-byte header and a list of blocks. The decoder in the web client, `web/src/net/frames.ts`, is 43 lines long. This is nearly all of it (the type names left out):

```ts
export function decodeFrame(buffer: ArrayBuffer): Frame {
  const view = new DataView(buffer);
  if (buffer.byteLength < FRAME_HEADER || view.getUint32(0, false) !== 0x54524e31) {
    throw new Error('Not a machine frame.');
  }
  const count = view.getUint32(4, true);
  const blocks: Block[] = [];
  let position = FRAME_HEADER;
  for (let i = 0; i < count; i++) {
    const length = view.getUint32(position + 4, true);
    const offset = position + BLOCK_HEADER;
    if (offset + length > buffer.byteLength) {
      throw new Error(`Block ${i} runs past the end of the frame.`);
    }
    blocks.push({ type: view.getUint8(position), id: view.getUint16(position + 2, true), buffer, offset, length });
    position = offset + ((length + 7) & ~7);
  }
  return { cycle: view.getFloat64(8, true), blocks };
}
```

Compare with the layout on the reference page:

| Offset | Size | Content |
|---|---|---|
| 0 | 4 | the magic `TRN1`, the bytes `0x54 0x52 0x4e 0x31` (the code reads it big-endian: `getUint32(0, false)`) |
| 4 | int32 | number of blocks |
| 8 | float64 | the machine's cycle counter |
| 16 | | the blocks |

Each block has an **8-byte header**: byte 0 the type, byte 1 zero, bytes 2–3 an unsigned **id**, bytes 4–7 the payload length. The payload is **padded with zeros to a multiple of 8 bytes**, which is the `(length + 7) & ~7` in the code. Why pad? So that **the next block begins aligned**, and the client can look at 16-bit and 32-bit arrays *in place*, without copying: `asInt16(block)` is just `new Int16Array(block.buffer, block.offset, block.length >> 1)`, a window onto the bytes that arrived. For a screen of 2,000 cells that saves copying 8,000 bytes 30 times a second.

The block types: 1 **status** (JSON), 2 **screen** (int16 array), 3–5 wires, transistors and activity, 6 **memory** (int16 trytes of a window), 7 **cpu** (JSON: registers, `pc`, flags, mode, special registers), 8 pipeline, 9 stats, 10 **os** (JSON: processes, locks, mutexes, memory blocks and consoles, **read straight from kernel memory**), 11 trace, 12 cache, 13 **devices** (JSON: the registers of the chips for interrupts, timer, counters, pins, keyboard, mouse and video).

The **screen** block: 36 header values (mode: 0 text or 1 graphics, cursor, shape, border, then the palette), followed by 2,000 × (character, attribute) in text mode, or 243 × 162 pixels in graphics mode. In fine graphics (648 × 486, [chapter 8](08-win-inside.md)) the server sends **only the rows that changed**: word 4 of the header is 1 and the block lists runs of rows. The client function `withChanges` in `web/src/screen/feed.ts` puts them into the picture that is already there:

```ts
export function withChanges(before: Int16Array | null, block: Int16Array): Int16Array | null {
  if (block[0] !== 2 || block[4] !== 1) {
    return block;
  }
  ...
    before.set(block.subarray(at + 2, at + 2 + trytes), SCREEN_HEADER + block[at] * FINE_ROW);
```

(`FINE_ROW` is 216 trytes, a row of the picture, three pixels per tryte: [chapter 8](08-win-inside.md#4-idea-three-six-pixels-in-one-instruction).)

**The os block is a window into the kernel.** The server does not ask the operating system for its process list. It reads the kernel's tables **directly out of the simulated memory** (the reference page says: processes, locks, mutexes, memory blocks and consoles, "read straight from kernel memory") and builds JSON. That is how the "Operating system" view in the web page, which shows threads, mutexes and deadlocks ([chapter 5](05-threads-and-locks.md#7-deadlock)), works without a single system call. It is possible only because the simulator can look at all of memory, and it makes the point of a simulated computer: a debugger that costs the program nothing.

### What the server does not repeat

A block **whose payload is byte for byte the same** as the last one sent to this tab is **left out**, and a frame with no blocks is not sent at all. The first frame after `subscribe`, `memory` or `watch` is complete. The `status` block is the exception: it is sent again at least every 0.5 s, as a heartbeat, so that the page can tell a still machine from a dead server. This is the reference page's own trace of a real session:

```text
  93 FRAME magic=54524e31 blocks=4 cycle=378863214 bytes=9208  status#0:824 screen#0:8072 cpu#0:248 memory#1:16
 162 FRAME magic=54524e31 blocks=2 cycle=379423603 bytes=1104  status#0:824 cpu#0:248
 262 FRAME magic=54524e31 blocks=1 cycle=379923579 bytes=272   cpu#0:248
```

The first frame is 9,208 bytes (the screen is 8,072: 36 + 2 × 2,000 = 4,036 int16 values = 8,072 bytes). The next has no screen, because nothing was written. The third has only the registers.

### The rates

| What | Rate |
|---|---|
| frames | at most `fps` per tab (default 30, at most 60). A new frame is built only when the previous one has been **sent**: a slow tab loses frames, it does not queue them |
| after a key or the mouse | the next frame is brought forward to about 8 ms later, so that typing feels immediate at a low frame rate |
| `status` | looked at every 0.1 s; sent when changed, and at least every 0.5 s |
| `stats`, `os`, `trace` | at most every 0.2 s, and only when the machine has moved |
| machine thread | slices of 5 ms; `auto` mode gives the circuits bursts of 3 ms |

If more than 4,000 events or 16 MiB wait for a tab, the server **aborts that socket** and the tab reconnects and starts again with a complete frame. In `client.ts` the field that sets the pause before a reconnect starts at 250 ms (`retry`); I did not read the rest of the reconnect logic. A message longer than 1 MiB from the browser closes the socket with `MessageTooBig`.

## 4. The web client, in one page

`web/src` has one folder for each part of the page: `screen` (the machine's display), `debugger`, `explorer` (the processor as a drawing), `datapath`, `performance`, `files`, `lessons`, `pins`, `network`, `scope` and `signals` (a logic analyser), `snapshots`, and `net` (the connection). It is Vite, React and TypeScript; "the view code is tested through its models, not through a DOM".

The **connection** is `MachineConnection` in `web/src/net/client.ts`, one object for the whole page. A view says what it needs **while it is visible** and calls the function that it gets back when it is done:

> *Views ask for what they need while they are visible and call the returned function when they are done; the requests of all views are combined and sent once per tick.*

So three views that each want the registers cause **one** `subscribe`, and a view that is scrolled out of sight stops costing the server anything. This is the rule behind "the server builds exactly what is asked, once per moment for all tabs".

The **screen** (`web/src/screen`, about 2,400 lines with its tests) turns a screen block into pixels: `feed.ts` keeps the latest block and applies the changed rows, `painter.ts` puts it on a canvas, `glyphs.ts` and `font.ts` draw the characters, and `keyboard.ts` turns **browser key events into the machine's key codes**: `Backspace` 8, `Tab` 9, `Enter` 13, `Escape` 27, the arrows 37 to 40 and so on, with a table `CODES`. It also decides what the page keeps and what the machine gets. Its result type has four values: **taken** (sent to the machine, the browser must not see it), **pass** (the browser handles it: dead keys, paste), **copy** (the user asked for a copy of the screen), **leave** (`Ctrl+Alt` gives the keyboard back to the page).

**Mouse and the click.** In [chapter 8](08-win-inside.md#7-following-one-click), step 1 is the mouse handler in `ScreenView.tsx`: it works out the machine pixel under the mouse and sends the place and the buttons. The pixel grid depends on the mode: **243 × 162** in graphics, **648 × 486** in fine graphics (`pixelsOf(mode)` in `feed.ts`).

## 5. Safety

The server controls a computer on your machine and can read and write a folder. So it **assumes that any web page you open could try to talk to it**. These are the rules, from `docs/simulator/server.md`:

| Rule | What it stops |
|---|---|
| **Local only.** Kestrel listens on the loopback addresses only | anyone outside the computer |
| **Host check.** The `Host` header must be `localhost` or `127.0.0.1`; anything else is answered 403 | **DNS rebinding**: a hostile name that points at 127.0.0.1 |
| **Origin check.** A request that can change something (any method but GET, and every WebSocket upgrade) with an `Origin` that is not allowed is answered 403. No `Origin` is allowed, because browsers always send one on these requests; a request without one comes from a program on this computer (`curl`, a test, `tern`) | a web page on another site that tells your browser to talk to your localhost |
| **Cable handshake.** `/ws/link` reverses the rule: a request **with** an `Origin` is refused | a page posing as another computer: it can neither leave out `Origin` nor add a header to a WebSocket |
| **Content policy.** Every answer carries a `Content-Security-Policy` that lets the page load scripts, fonts, pictures and data from this server only | a mistake in the web app loading a foreign script |
| **Shared folder.** Programs and the Files view see one folder, `data/share`; paths that leave it (`..`, absolute, reserved names, links out) are refused | reading your home folder |
| **Drive C: is written only while the machine is off** (409 otherwise) | two writers on one disk |
| **Limits.** Request body 4 MiB (only a backup of drive C is larger, and is read to exactly its size); WebSocket message 1 MiB; 4,000 queued events or 16 MiB per tab; a source of 1,000,000 characters and 30 seconds | exhausting the server |
| **Strict input** | a wrong type turning silently into a zero |

The page tested some of these against a running server, and quotes the result:

```text
$ curl -X POST http://localhost:5261/api/compile -H 'Origin: http://evil.example' -d '{}'
{"error":"Orders from http://evil.example are not accepted."} [403]
$ curl http://localhost:5261/api/files -H 'Host: evil.example'
{"error":"This server answers only to localhost, not to \u0027evil.example\u0027."} [403]
```

And the page says plainly what is **not** there: *the server has no authentication. Anyone who can run a program on the same computer can control the machine and read and write drive H:. That is by design for a teaching tool, and it is why the origin and host checks matter: they are the only thing between a web page and your shared folder. Do not forward the port out of the computer.* With `--network`, other computers on the **local network** may watch: loopback has control, everything else is a **viewer**, who may load the page and read, and every method that changes something answers 403. That list says what is allowed, not what is forbidden, so what is added later is closed by default. There is **no password and no encryption**: whoever is on the network can see the screen of the simulated machine.

## Exercises

1. A frame has `blocks=2`, `status` of 824 bytes and `cpu` of 248 bytes. How many bytes does it have in all?
2. Why are blocks padded to a multiple of 8 bytes?
3. A tab asks for `screen` at `fps` = 100. How many frames per second does it get at most?
4. Why does the server use an `Origin` check, when it only listens on localhost?
5. Why is drive C: writable only while the machine is off?

**Answers**

1. 16 (frame header) + 8 + 824 + 8 + 248 = **1,104**. (824 and 248 are already multiples of 8, so no padding. The reference page's second frame has exactly these sizes and is 1,104 bytes.)
2. So that each block starts at an address that is a multiple of 8 in the received message. A 16-bit or 32-bit view on it needs no copy: `new Int16Array(buffer, offset, ...)` requires the offset to be a multiple of the element size.
3. 60. `fps` is clamped to 1 to 60.
4. Listening on localhost keeps other **computers** out, but not other **web pages in your own browser**. A page on any site can make your browser send a request to `http://localhost:5117`. The `Origin` header tells the server where the page came from, and the server refuses the ones it does not know.
5. The machine and the server would both write the disk image, with no coordination, and could damage the file system ([chapter 7](07-file-system.md)). While the machine is off nobody else writes it. Reading is always allowed, since reading does no harm.

Next: [13. Testing](13-testing.md).
