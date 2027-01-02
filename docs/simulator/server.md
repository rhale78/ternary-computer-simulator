# The server

`src/TernarySim.Server` is an ASP.NET Core program (Kestrel, minimal APIs, Serilog) that owns **one** simulated computer and lets web pages look at it and control it. It does five things:

- serves the built web app from `web/dist`, and the readable book in it at `/book/`,
- answers a REST API under `/api/` for things that happen once (compile, read a file, save a snapshot),
- keeps one WebSocket per browser tab at `/ws` for things that happen all the time (frames of the screen and the machine state, key presses, run control),
- connects the serial socket of the machine to a second TernarySim on the same computer (`/api/link`, `/ws/link`),
- joins the machine to a network of copies of TernarySim on the same computer (`/api/network`, `/ws/network`).

```mermaid
flowchart LR
    subgraph S [TernaryServer]
        CS[ClientSession<br/>one per tab] --> H[MachineHost<br/>one machine thread]
        R[REST handlers] --> H
        R --> F[files, database,<br/>snapshots]
    end
    B1[Browser tab] <-->|/ws: JSON and binary frames| CS
    B2[Browser tab] <-->|/ws| CS
    B1 -.->|/api/...| R
    H --> M[Computer, FastEngine,<br/>GateEngine]
    H -.->|serial cable| O[Another TernarySim]
```

The machine runs on **one thread**, owned by `MachineHost`. Everything that touches the machine is posted to that thread (`Post`, `Ask`, `Inspect`); a tab's messages and the REST handlers never touch it directly. This is why the machine needs no locks. How the thread picks an engine and paces the clock is in [engines.md](engines.md#how-the-server-picks-an-engine).

## Start-up and configuration

```text
dotnet run --project src/TernarySim.Server -c Release -- [options]
```

| Option | Default | Meaning |
|---|---|---|
| `--port <n>` | 5117 | Port on localhost (1 to 65535) |
| `--data <folder>` | `data/` in the repository | Disk image, shared folder, database, logs |
| `--os <folder>` | `os/` in the repository | Sources of TernDOS |
| `--web <folder>` | `web/dist` in the repository | The built web app |
| `--origin <url>` | none; may be repeated | Another page address that may give orders, for example a Vite server on another port |
| `--network` | off | Other computers on the local network may watch ([rules](#watching-from-the-local-network)) |
| `--no-internet` | off | The internet gateway is locked off until the server ends: `PUT /api/gateway` with `on: true` answers 409, and a saved choice does not count ([what it does not do](../guide/internet.md#lock-it-off-for-a-school)) |
| `--no-browser` | off | Do not open the browser |
| `--help`, `-h` | | Print the options and exit |

The repository is found by walking up from the program's folder and from the current folder until a `TernarySim.slnx` is seen. A trailing `/` in `--origin` is removed.

| Exit code | When |
|---|---|
| 0 | Normal end, or `--help` |
| 2 | An unknown option, an option without a value, or a bad port. The message and the options are printed. |
| 1 | The port cannot be used (probably another TernarySim is running). `Port 5261 cannot be used: …` and a hint to use `--port`. |

When the server is up it prints one line, and opens the browser unless `--no-browser` was given:

```text
TernarySim is running at http://localhost:5261  (Ctrl+C stops it)
```

**What happens at start**, in this order:

1. `TernaryServer.Create` builds everything by hand (no dependency injection container for the parts): the data folder, the logger, Kestrel (listening on `localhost` only, or on every address with `--network`; request bodies at most 4 MiB), the shared folder, the `Computer`, the fast engine, the circuits for the gate and transistor engines, the `MachineHost`, the database, the folder watcher, the REST handlers, the serial link.
2. `Start()` starts Kestrel and the machine thread. From now on pages are served.
3. In the background, `Boot()` builds or updates the system with `SystemSetup` (compiles the sources in `os/` into the ROM and the disk if the stored stamp does not match; see [storage.md](storage.md#where-things-are-on-the-computer)), opens `data/disk.tfs`, installs it into the machine and switches the machine on. The first time this takes a few seconds; the status block says `The system is being prepared.` until it is done. A problem is announced as a `notice` event to every browser, **and to browsers that connect later**.

## What is in the data folder, and the logs

On Linux and macOS a data folder that the server creates is open to its owner only (mode 700).

| Path | Content |
|---|---|
| `disk.tfs` | Drive C: ([storage.md](storage.md)) |
| `system/` | `rom.bin`, `rom.sym`, `kernel.sym`, `symbols/` (names and lines of the programs of the system), `files.txt` (which files of drive C the system has put there), `stamp.txt` |
| `share/` | Drive H:, the shared folder. A `README.TXT` is written there the first time, when the folder is empty. |
| `ternarysim.db` (+ `-wal`, `-shm`) | Settings, lesson progress, snapshots, diagnostics |
| `logs/ternarysim-<date>.log` | Daily file, 7 files kept. Serilog, minimum level Information; `Microsoft.*` only from Warning on. |

In the runs made for this document (many REST calls, WebSocket sessions, a snapshot, a bench) **no `logs` folder was created**: nothing was logged. The file is created when something is. Console output is the same logger plus the one line above. Refusals (`ApiException`, bad requests) are ordinary answers and are deliberately not logged. Any other exception ends in `ReportError`, which answers 500 with `{"error":"<the exception's message>"}`; ASP.NET's exception handler logs it.

## Watching from the local network

With `--network` the server also answers other computers, and `Web/Watching.cs` decides what they get. Who asks is decided by the address of the connection: loopback is this computer and has control, everything else is a viewer.

- Only private and link-local addresses are let in (10/8, 172.16/12, 192.168/16, 169.254/16, fe80::/10, fc00::/7), and only under the address the request came to or a complete name of this computer (alone, with `.local`, or with the suffix of a network adapter). Another host name could be a website that was pointed here.
- A viewer may load the page, open `/ws`, and read the circuits, code, stack, watch expressions, breakpoints and those sources that came with TernarySim. The source of a user's own program is not served (its machine code is, and the one C line that runs is part of the live view). Every other address and every method that changes something answers 403, also what is added later: the list says what is allowed, not what is forbidden. Files, drives, saved moments, settings, the serial link, the network between copies, and the internet gateway with its log are not on it.
- On `/ws` a viewer's `subscribe`, `watch` and `memory` count, every other message is ignored. `hello` says `viewer: true` and leaves out the path of the shared folder. Messages and the names of changed files go only to this computer: an event reaches viewers only where `SendAll` says `toViewers: true`.
- Diagnostics are accepted from a viewer whose user agreed to them ([COMPLIANCE.md](../COMPLIANCE.md)).
- At most 100 viewers are connected at a time (`ViewerSeats`); the next one gets 503. The browser on this computer always gets in.
- When the machine stops with a fault of the server, only this computer sees the text of it, because it may contain paths.
- There is no password and no encryption. Whoever is on the network can see the screen of the simulated machine.

## Safety rules

The server controls a computer on your machine and can read and write a folder, so it assumes that any web page you open could try to talk to it.

| Rule | Where | What it does |
|---|---|---|
| Local only | `ListenLocalhost` | Kestrel listens on the loopback addresses only. Nothing outside the computer can connect. |
| Host check | `RequestGuard` | The `Host` header must be `localhost` or `127.0.0.1`. Anything else is answered 403 `This server answers only to localhost, not to 'evil.example'.` This defeats DNS rebinding, where a hostile name points at 127.0.0.1. |
| No proxy | `RequestGuard` | A request from this computer with one of the headers `X-Forwarded-For`, `X-Forwarded-Host`, `X-Real-IP` or `Forwarded` is refused: it came through a proxy or a tunnel, so the person behind it may be anywhere. A tunnel that adds no such header cannot be told from you. |
| Origin check | `RequestGuard` | A request that can change something (any method except GET, and every WebSocket upgrade) with an `Origin` header that is not allowed is answered 403 `Orders from http://evil.example are not accepted.` Allowed: `http://localhost:5173`, `http://127.0.0.1:5173` (the Vite dev server), the server's own address (`http://localhost:<port>`, `http://127.0.0.1:<port>`) and every `--origin`. **No `Origin` header is allowed**, because browsers always send one on these requests; a request without one comes from a program on this computer (`curl`, a test, `tern`). A GET request changes nothing, but it can make the server work: when the browser says that another website sent it (`Sec-Fetch-Site: cross-site`), everything under `/api/` is refused with `Another website cannot read anything here.` |
| Cable handshake | `LinkHandshake` | `/ws/link` is the one address where the rule is reversed: a request **with** an `Origin` is refused (`Only another TernarySim can plug in a cable, not a web page.`), and one without the header `X-TernarySim-Link: <port>` too. A page can neither leave out Origin nor add a header to a WebSocket, so no page can pose as the other computer. |
| Content policy | `RequestGuard` | Every answer carries a `Content-Security-Policy`. The one of the app lets the page load scripts, fonts, pictures and data from this server only, and keeps other pages from putting it into a frame. Since 2026-12-26 only the app's own files get it (`PageFiles`): a page of the book may load its own files and connect to nothing, and every other answer, `/api` too, may do nothing at all. Odd names (a colon, a backslash, a dot or blank at the end) are answered 404. Every answer also has `X-Content-Type-Options: nosniff`, `Cross-Origin-Resource-Policy: same-origin` and `Referrer-Policy: no-referrer`. The browser enforces it, so even a mistake in the web app cannot load a foreign script. |
| Shared folder | `HostFolder`, `SharedFolder` | Programs and the Files view see one folder, `data/share`, as drive H:. Paths that leave it (`..`, absolute paths, reserved names, links out) are refused. The table is in [storage.md](storage.md#safety-rules). |
| Drive C: | `FileStore` | Written only while the machine is **off**; otherwise 409. Reading is always allowed. |
| Sources | `CompileQueue`, `LibraryIncludes` | A source sent to `/api/compile` includes the files of `os/lib` by their plain names and nothing else on the computer (`tern cc` still reads files beside the source). It has at most 1,000,000 characters and 30 seconds; two are compiled at a time; the work ends when the browser goes away. What macros, nesting and functions may ask for is in [tern-c.md](../toolchain/tern-c.md#limits). |
| Limits | everywhere | Request body 4 MiB; WebSocket message from a browser 1 MiB (the server closes the socket with `MessageTooBig`); at most 4,000 queued events or 16 MiB per tab (then the connection is aborted); names, expressions, lists and counts have limits listed below. A file is shown up to 4 MiB (413 beyond that; a download has no limit). A source or symbol file of a program has at most 1 MiB, the sources of 100 are kept, and symbols that cannot be read are logged once a minute at most. A snapshot is refused when its disk unpacks to more than the largest disk there can be, or its notes to more than 4 MiB. The debugger watches 60 programs and tells a browser about 400 of them in a second. |
| Strict input | `WireInput` | Input from the network is read with `NumberHandling.Strict` and `RespectNullableAnnotations`: a string where a number is expected, or a `null` in a field that must not be null, is refused with a reason instead of being turned into a zero. |

Checked against a running server (own copy, port 5261):

```text
$ curl -X POST http://localhost:5261/api/compile -H 'Origin: http://evil.example' -d '{}'
{"error":"Orders from http://evil.example are not accepted."} [403]
$ curl http://localhost:5261/api/files -H 'Host: evil.example'
{"error":"This server answers only to localhost, not to 'evil.example'."} [403]
$ curl http://localhost:5261/ws/link -H 'Upgrade: websocket' …        (no X-TernarySim-Link header)
HTTP/1.1 403 Forbidden
{"error":"The caller did not identify itself with X-TernarySim-Link."}
```

The server has **no authentication**. Anyone who can run a program on the same computer can control the machine and read and write drive H:. That is by design for a teaching tool, and it is why the origin and host checks matter: they are the only thing between a web page and your shared folder. Do not forward the port out of the computer.

## REST API

All bodies are JSON (property names in camel case) unless said otherwise. Errors have one shape, `{"error":"<sentence for the user>"}`, with status 400 (bad request), 403 (guard), 404, 409 (the request is fine but the machine is in the wrong state), 413, 422 (the content is damaged or does not fit the form) or 500. An address under `/api/` that does not exist answers 404 `There is nothing at this address.` Every other address is a page: the file from `web/dist` if there is one (`/assets/*` with `Cache-Control: public, max-age=31536000, immutable`, since Vite puts a hash in those names, everything else `no-cache`), otherwise `index.html`, so that the browser's own router works. If `web/dist` has not been built, a page that says so.

| Method and address | Body | Answer |
|---|---|---|
| **Files** | | |
| `GET /api/files?path=` | | List of entries `{name, path, directory, size, modified, readOnly}`. An empty path lists the drives. |
| `GET /api/file?path=` | | `{path, size, text, base64, form}`: text files as `text`, others as `base64` (the other field is `null`). `form` says what the content is: `text`, `bytes`, `trytes` (two bytes each) or `trits` (a [`.TRB` file](../spec/12-binary.md)). `&form=text`, `bytes` or `trits` asks for one of them; 422 when the file does not fit into it. Without it the name decides, and a file of drive C that does not fit its name comes as `trits`. `&download=1` sends the bytes with `Content-Disposition: attachment`, and the form in the header `X-File-Form` when it was not simply copied. Without it a file of more than 4 MiB is refused with 413, and so is a conversion of such a file of drive H. |
| `PUT /api/file?path=` | raw bytes, or JSON `{"text":…}` / `{"base64":…}` when the content type is JSON | 204. Neither field: 400. Drive C: while the machine is on: 409. `&form=text`, `bytes` or `trits` says what the bytes stand for; without it the name decides, and a content that is no text is stored as bytes. 422 when the content is damaged or has characters above 9,841. Drive H keeps the bytes as they are, but with a form only when they are what it says. |
| `POST /api/folder?path=` | | 204 |
| `DELETE /api/file?path=` | | 204 (a file, and also a folder: a folder was deleted in the test) |
| `GET /api/drive` | | Drive C as an image file, in the format of `tern disk` |
| `PUT /api/drive` | such an image | `{kept}`: the name of the file in `data/backups` that has the drive from before. A machine that is on starts again. 400 when it is no sound image of the right size, 409 when it is from an older system and has no room for the present one; nothing is changed then |
| **Programs** | | |
| `POST /api/compile` | `{language: "c"\|"asm", name, source, optimize (default true), save (default false)}` | `{success, diagnostics[{file,line,message,isError}], assembly, listing[…], size, savedAs}`. Errors in the source are a normal answer with `success:false`. `save:true` writes `NAME.C`, `NAME.SYM`, `NAME.EXE` to the shared folder. At most 20,000 listing lines. |
| `POST /api/bench` | `{program, features[1..12]}` | One result per `features` entry: `{program, features, counters}`. `program` is a command line as typed at the prompt (up to 200 characters). Runs headless copies of the ROM and disk, in parallel (a third of the processors, at most 4), one request at a time. A command that starts no program: 409. |
| **Bare machine** | | |
| `GET /api/bare/samples` | | `{name, title, text}` of the programs in `os/bare` |
| `POST /api/bare` | `{name, text \| base64 \| path, address, start, from: "memory" (default)\|"disk"\|"rom"}` | `{success, diagnostics[], program}`. Puts a program into an empty machine and stops before its first instruction, or with `disk` and `rom` before the first instruction of the ROM, which then starts the program; TernDOS is kept in the memory of the server. With `success:false` nothing has changed. 409 while the system is still being built. |
| `POST /api/bare/leave` | | 204. TernDOS is back as it was. |
| **Debugging** | | |
| `GET /api/images` | | Programs the debugger knows: ROM and every loaded program: `{id, name, path, pid, base, size, files, functions[], data[]}`. `data[]` is what the program says about its data: `{name, address, repeat, groups: [{kind, count}]}` |
| `GET /api/source?image=&file=` | | `{name, text, lines[…]}`. Only file names from the program's symbol file are accepted. |
| `GET /api/disassembly?address=&before=&count=` | | List of `{address, trytes[], text, label, file, line, target}`, at most 2,000 lines |
| `GET /api/stack` | | Frames `{function, address, file, line, framePointer, arguments[], variables[]}`, found from the registers and the memory of the machine. `variables` holds, for the newest 30 frames, `{image, name, type, code, role, state, value, address, register, parts, text, isCut, target, contents}`; it is null where the program says nothing about the function. `state` is `known`, `unset`, `nowhere` or `lost`, and only `known` has a value. `contents` is a number that changes with anything inside a struct or array |
| `GET /api/variable?image=&type=&address=&from=&count=` | | `{items[], total}`: the parts of a struct or array, or what a pointer points to, in the form of `variables`. `type` is the `code` of the variable, `address` its address, for a pointer its value. At most 200 at once |
| `GET /api/evaluate?expression=` | | `{value, error, variable}`. Registers, symbols, `[memory]`, arithmetic, at most 500 characters. A bad expression is a normal answer with `error`. With `watch=true` names are variables and `p->x`, `v[i]`, `*p` work; `variable` is set when the expression names one. With `image`, `file` and `line` too, names mean what they mean in that line of C |
| `GET /api/strings?from=&count=&packing=&min=` | | `{strings: [{address, length, packing, text, symbol}], total, searched}`: texts with an end, lowest address first, at most 500 of them and 300 characters of each. `packing` is a name of [09-packed-text.md](../spec/09-packed-text.md); without it all are tried except `lower`, which has the same trytes as `upper`, and texts that name their own packing are found too (`self`). `min` is 4 if missing. The machine waits only while the memory is copied. An unknown packing answers 400. |
| `GET /api/breakpoints`, `PUT /api/breakpoints` | list of breakpoints | The list (the PUT answers with what is now set). The same list is pushed to every tab as a `breakpoints` event. |
| **Design** | | |
| `GET /api/design` | | Summary: `{hash, top, cpu, gates, flops, nets, transistors, depth, maxHz, criticalPath[]}` |
| `GET /api/cells?names=A,B` | | Definitions of the named cells (at most 2,000 names); unknown names are left out |
| `GET /api/cells/{name}/transistors` | | The transistor schematic of a cell: nodes, devices, size |
| `GET /api/find?q=` | | Instances and cells matching a text: `{path, cell, title, kind}` |
| `POST /api/capture` | see below | The logic analyser |
| **Snapshots** | | |
| `GET /api/snapshots` | | List `{id, name, created, size, preview, automatic}`. `automatic` is true for a moment the server saved by itself before a load |
| `POST /api/snapshots` | `{name}` (at most 200 characters; an empty name becomes `Snapshot`) | The new entry. `preview` is the text of the screen. |
| `PUT /api/snapshots/{id}` | `{name}` | Renames. The entry is then the user's, so `automatic` is false and later automatic ones do not push it out. Answers the entry, or 404 `This snapshot does not exist any more.` |
| `POST /api/snapshots/{id}/load` | none, or `{keep?, run?}` | Without `keep`: 204. With `keep` (a name), the present machine is saved under that name first, as an automatic entry, and the answer is that entry. The newest three automatic entries are kept. `run` true lets the machine run after the load; otherwise it stands still. Open files on drive H are closed. If the system on drive C in the snapshot is another one than the installed one, the next start of the server builds the system files again. A damaged snapshot gives 409, and the entry made for `keep` is removed again. Only one load runs at a time. |
| `DELETE /api/snapshots/{id}` | | 204, or 404 `This snapshot does not exist any more.` |
| **Browser state** | | |
| `GET`/`PUT /api/settings/{key}` | any JSON value | The value, or `null` when never set. Keys: up to 100 of letters, digits, `.`, `-`, `_` (else 400). |
| `GET`/`PUT /api/lab` | any JSON value | The circuits of the Circuit lab, stored like a setting |
| `GET`/`PUT /api/progress` | `{"<lesson id>": {step, done, updated}, …}` | PUT **replaces** all progress. |
| `POST /api/diagnostics` | JSON object with a `kind` | 204. Ignored when the request has `Sec-GPC: 1`. At most 16,384 bytes (else 413). Stored in the database. |
| **Serial cable** | | |
| `GET`/`PUT /api/link` | `{kind: "none"\|"loopback"\|"cable", port}` | The status, see [the serial link](#the-serial-link) |
| **Network** | | |
| `GET`/`PUT /api/network` | `{kind: "none"\|"switch"\|"plug", port}` | The status, see [the network](#the-network) |
| `GET`/`PUT /api/gateway` | `{on, anyPublic, entries: [{host, ports}]}` | The status, see [the internet gateway](#the-internet-gateway) |
| `GET /api/gateway/log` | | The last 500 connections and refusals, the newest first |

Examples, from the running server. Long answers are shortened with `…`; paths are of the shared folder, not of the computer.

```text
$ curl http://localhost:5261/api/files
[{"name":"C:","path":"C:\\","directory":true,"size":0,"modified":"","readOnly":true},
 {"name":"H:","path":"H:\\","directory":true,"size":0,"modified":"","readOnly":false}]

$ curl -X PUT 'http://localhost:5261/api/file?path=H:%5CHELLO.C' --data-binary 'int main(void) { return 0; }'
 [204]
$ curl 'http://localhost:5261/api/file?path=H:%5CHELLO.C'
{"path":"H:\\HELLO.C","size":28,"text":"int main(void) { return 0; }","base64":null}
$ curl -X PUT 'http://localhost:5261/api/file?path=H:%5CJ2.TXT' -H 'Content-Type: application/json' -d '{}'
{"error":"The content is missing: neither text nor base64 is there."} [400]
$ curl -X PUT 'http://localhost:5261/api/file?path=C:%5CX.TXT' --data-binary x
{"error":"Drive C can only be changed while the machine is switched off. Drive H works at any time."} [409]

$ curl -X POST http://localhost:5261/api/compile -H 'Content-Type: application/json' \
       -d '{"source":"int main(void){ return x; }","name":"bad.c"}'
{"success":false,"diagnostics":[{"file":"BAD.C","line":1,"message":"'x' is not declared","isError":true}],"assembly":"","listing":[],"size":0,"savedAs":null}

$ curl 'http://localhost:5261/api/evaluate?expression=1%2B2'
{"value":3,"error":null}
$ curl 'http://localhost:5261/api/disassembly?address=-728514&count=2'
[{"address":-728514,"trytes":[-6643],"text":"DI","label":null,"file":"kernel/trap.asm","line":162,"target":null},
 {"address":-728513,"trytes":[-7128],"text":"RET","label":null,"file":"kernel/trap.asm","line":163,"target":null}]

$ curl http://localhost:5261/api/cells?names=NTI
[{"name":"NTI","title":"Negative ternary inverter","summary":"+ when the input is -, otherwise -. Detects a negative trit.","doc":"","kind":"gate","ports":[{"name":"A","direction":"in","width":1,"role":"data","binary":false},{"name":"Y","direction":"out","width":1,"role":"data","binary":false}],"totals":{"gates":1,"flops":0,"transistors":2},"symbol":"nti","inputs":["A"],"table":[2,0,0]}]

$ curl -X POST http://localhost:5261/api/snapshots -H 'Content-Type: application/json' -d '{"name":"demo"}'
{"id":1,"name":"demo","created":"2026-12-24T08:09:25.8870000+00:00","size":834539,"preview":"TernDOS 1.0  for the TERN-1\n796433 trytes of memory free, …"}

$ curl -X POST http://localhost:5261/api/bench -H 'Content-Type: application/json' \
       -d '{"program":"calc 6 * 7","features":[{},{"pipeline":false,"forwarding":false,"prediction":false,"icache":false,"dcache":false}]}'
[{"program":"calc 6 * 7","features":{"pipeline":true,…},"counters":{"cycles":56516,"instructions":18719,"branches":2791,…,"interrupts":1}},
 {"program":"calc 6 * 7","features":{"pipeline":false,…},"counters":{"cycles":155564,"instructions":19335,…,"interrupts":3}}]

$ curl -X PUT http://localhost:5261/api/settings/theme -H 'Content-Type: application/json' -d '{"mode":"dark"}'
 [204]
$ curl http://localhost:5261/api/settings/theme
{"mode":"dark"}
```

(The tables of a cell, such as `"table":[2,0,0]`, list the output level for each input combination in the order -, 0, + as 0, 1, 2: NTI gives + (2) for a - input and - (0) for the others.) The two bench results are the same program on two sets of features; the instruction counts differ a little because a different number of timer interrupts fell in the run.

`Features` has the fields `pipeline`, `forwarding`, `prediction`, `icache`, `dcache` (all default true), `waitStates` (default 2), `largeCache` (default true since 2027-01-01), `fastAdder`, `largeGuard` and `everyGate` (default false), `mathChip` (default true) and `guard`. `largeGuard` is the [page guard with 81 entries](../hardware/processor.md#usual-and-large-page-guard). `everyGate` builds the video controller and the memory chips of gates ([video.md](../hardware/video.md)); no program and no cycle count changes with it, and a saved moment keeps it. `mathChip` is the switch of [U25](../hardware/math-chip.md) on the board: false makes its socket empty, at once and while the machine runs. A saved moment keeps it, too. `guard` is the page guard of the processor (trit 5 of CFG). It is not a switch of the board: TernDOS turns it on when it starts. In a request, `guard` may be left out, and then it stays as it is; in the status the server reports what CFG says, so it follows the kernel.

### Logic analyser: `POST /api/capture`

Records how chosen wires of the processor change over some clock cycles of the **running program**, like a logic analyser. The real machine is only asked for its state; the cycles are computed in a **copy** (`Snapshot.Copy`) on a thread-pool thread, so the program is not disturbed. One capture at a time.

```json
{ "signals": [{ "path": "", "port": "CLK" }], "cycles": 9, "before": 0, "trigger": { "kind": "now" } }
```

| Field | Meaning |
|---|---|
| `signals[]` | `path` is the instance path in the design (`""` is the board), `port` a port of that part or the name of a net inside it |
| `cycles` | 9 to 729 (default 243); else 400 `A capture is 9 to 729 cycles long, not 3.` |
| `before` | Cycles to keep from before the event, 0 to 81 |
| `trigger.kind` | `now`, `value`, `change`, `address`, `interrupt`, `wrongGuess` or `cacheMiss`. `value` and `change` use `path`, `port` and (for `value`) `value`; `address` uses `address`, a number, a symbol, or an expression such as `main + 4`. |

The answer is a capture: `{firstCycle, cycles, event, eventText, ahead, note, clockHz, designHash, signals[], instructions[], stages[][], retired[], events[]}`, or `{"missed":"…"}` when the event did not come in time. Each signal has `values[]` (every combination of levels that occurred, highest trit first, with `~` for floating and `!` for a conflict) and `changes[]` (pairs: quarter cycle, index into `values`). `stages` has one row for each of the five pipeline stages with, for every cycle, an index into `instructions` or -1.

```text
$ curl -X POST http://localhost:5261/api/capture -d '{"signals":[{"path":"","port":"CLK"}],"cycles":9,"trigger":{"kind":"now"}}'
{"firstCycle":278548116,"cycles":9,"event":0,"eventText":"Now","ahead":false,
 "note":"Computed on a copy of the running machine. The program went on meanwhile and was not disturbed.",
 "clockHz":5000000,"designHash":"6b83ae347d2243a7",
 "signals":[{"path":"","port":"CLK","title":"TERN-1 mainboard","width":1,"role":"clock","binary":false,
   "values":["+","0","-"],"changes":[0,0,1,1,2,2,3,1,4,0,…]}],
 "instructions":[],"stages":[[-1,-1,-1,-1,-1,-1,-1,-1,-1],…],"retired":[-1,-1,…],"events":[]}
```

Only the trigger `now` and the error cases were run for this document; the other trigger kinds are described from the source.

### The serial link

The serial port of the machine ([devices.md](devices.md#serial-port-base-90)) has a socket. `PUT /api/link` chooses what is plugged in:

| `kind` | Meaning |
|---|---|
| `none` | Nothing. |
| `loopback` | A loopback plug: what the machine sends, it receives. |
| `cable` (with `port`) | A cable to another TernarySim on this computer, listening on `port`. Either side may plug it in; then both have it. Pulling it on one side pulls it on the other. If the other side only disappears, the side that plugged it in calls again (after 1, 2, 4 and from then on every 5 seconds, with 3 seconds of patience per try). |

The answer, and `GET /api/link`, is a status: `{kind, port, state, partner, ownPort, sent, received, errors, note}`. `state` is `none`, `loopback`, `connecting` or `connected`; `ownPort` is the number to enter on the other side. The choice is stored in the database (key `link/cable`, which cannot be reached through `/api/settings`) and plugged in again at the next start. A cable to the own port is refused (`Port 5261 is this TernarySim itself. The loopback plug connects it to itself.`), as is a port outside 1 to 65535 (400).

```text
$ curl http://localhost:5261/api/link
{"kind":"none","port":null,"state":"none","partner":null,"ownPort":5261,"sent":0,"received":0,"errors":0,"note":null}
$ curl -X PUT http://localhost:5261/api/link -d '{"kind":"loopback"}'
{"kind":"loopback","port":null,"state":"loopback","partner":null,"ownPort":5261,"sent":0,"received":0,"errors":0,"note":null}
$ curl -X PUT http://localhost:5261/api/link -d '{"kind":"cable","port":99999}'
{"error":"99999 is not a port. Ports go from 1 to 65535."} [400]
```

Between two servers the cable is a WebSocket at `/ws/link`: subprotocol `ternarysim-link-1`, the caller's own port in the header `X-TernarySim-Link`, binary messages of at most 729 trytes, each tryte a signed 16-bit number, low byte first. The close code 4000 means that the user pulled the cable; any other end is an accident, after which the caller tries again. The answer is 409 when the socket is occupied (`There is already a cable to port …`, `There is a loopback plug in the socket.`). The loopback choice and the errors above were run; **two servers connected by a cable were not**, so the cable protocol is described from the source only.

### The network

`PUT /api/network` chooses what is in the network socket: `none`, `switch` (the others plug in here) or `plug` with the `port` of the switch. The choice is stored under the key `network/plug`. The answer, and `GET /api/network`, from two running servers:

```text
$ curl http://localhost:5250/api/network
{"kind":"switch","port":null,"state":"switch","station":1,"ownPort":5250,"others":[{"station":2,"port":5251}],"sent":544,"received":543,"errors":0,"note":null}
$ curl http://localhost:5251/api/network
{"kind":"plug","port":5250,"state":"connected","station":2,"ownPort":5251,"others":[],"sent":543,"received":544,"errors":0,"note":null}
```

`note` is a sentence about why there is no connection. Between two servers it is a WebSocket at `/ws/network` with one frame in each message; the rules are in `docs/spec/06-web.md` and in [network.md](../hardware/network.md#the-network-between-copies-of-ternarysim). The caller (`Link/LinkCaller.cs`) is the same as for the serial cable: no proxy, no cookies, no redirect.

### The internet gateway

Station 14 of the network, 10.18.0.254. It takes the IP datagrams of the machines and does with ordinary sockets of the host what they ask for. The contract is [13-internet.md](../spec/13-internet.md), the page for users [internet.md](../guide/internet.md). From a running server:

```text
$ curl -X PUT http://localhost:5268/api/gateway -d '{"on":true,"anyPublic":false,"entries":[{"host":"Example.org","ports":[443,80]},{"host":"192.168.1.9","ports":[8080]}]}'
{"on":true,"anyPublic":false,"entries":[{"host":"example.org","ports":[80,443]},{"host":"192.168.1.9","ports":[8080]}],"works":true,"locked":false,"connections":0,"flows":0,"limits":{"connections":32,"flows":32,"newPerSecond":8,"newBurst":16,"pingsPerSecond":10,"bytesPerSecond":524288,"silenceSeconds":300}}
$ curl -X PUT http://localhost:5268/api/gateway -d '{"on":true,"anyPublic":false,"entries":[{"host":"127.0.0.1","ports":[5268]}]}'
{"error":"Port 5268 of 127.0.0.1 belongs to TernarySim. It stays closed to programs in the machine."} [400]
```

| Part | What it does |
|---|---|
| `GatewayPolicy` | The only place that decides, and the only one that makes a `Permit` |
| `HostNetwork` | The only file that opens sockets, and only with a `Permit`, to the address in it. A test reads the sources and fails when another file of the gateway does |
| `NameLookup` | Name to addresses: asks the policy, then the resolver of the host, then the policy about the addresses |
| `InternetGateway` | Takes the frames apart, keeps the connections, answers with ICMP errors |
| `MachineTcp`, `TcpFlow` | The TCP toward the machine, and the two tasks that carry the bytes |
| `RunningCopies` | Which ports of this computer lead to a TernarySim. They stay closed |
| `GatewayLog`, `Budget` | The log and the limits |

ICMP goes through `System.Net.NetworkInformation.Ping`, because Windows opens raw sockets for administrators only. That call chooses the identifier and the number of an echo itself; the gateway puts back those of the machine. ICMP errors about UDP and TCP of the host do not arrive, except that a UDP port is closed.

The tests use servers they start on 127.0.0.1 and a stand-in for the resolver. Real names and real routers were not tried.

## The WebSocket `/ws`

One socket per browser tab. Text messages are JSON, in both directions. From the server there are also **binary messages**, the *frames*. A tab says which blocks of information it wants and at what rate; the server builds exactly those, once per moment for all tabs, and leaves out the ones that have not changed.

### From the server: events (text)

On connecting, a tab gets `hello` and `breakpoints`; later events arrive when they happen, to every tab.

| `t` | Fields | When |
|---|---|---|
| `hello` | `version` (1), `designHash`, `share` (the shared folder on the server's computer), `build` | Once, first |
| `breakpoints` | `items[]` | At connection and whenever the list changes |
| `notice` | `level` (`info`, `warning`, `error`), `text` | Something the user should know: a refused message, a failed disk write, a problem at start. Also the answer to a message that cannot be read. |
| `program` | `kind` (`current`, `loaded`, `ended`), `program {pid, name, path, console}` | TernDOS announces its programs through the system port (port 98) |
| `filesChanged` | `path` | The shared folder changed on disk (a watcher, quiet for 200 ms) |

```json
{"t":"hello","version":1,"designHash":"6b83ae347d2243a7","share":"<data folder>\\share","build":"1.0.0+d9841c39689a4fcec8eae758eb0e15cd9d062bce"}
{"t":"breakpoints","items":[]}
{"t":"program","kind":"loaded","program":{"pid":5,"name":"calc","path":"C:\\BIN\\calc.EXE","console":0}}
{"t":"notice","level":"warning","text":"This server does not know the message 'bogus'."}
```

`build` is the assembly's informational version, so it holds the commit; `designHash` identifies the circuit design, and changes whenever the design does (use it as the key of anything cached about the circuits).

### From the browser: messages

Each message is a JSON object with `t`. Fields that a message does not use are left out. A message that is not valid JSON, or has a field of the wrong type, is answered with a `notice` of level `error` and nothing else happens.

| `t` | Fields | Effect |
|---|---|---|
| `subscribe` | `blocks[]`, `fps` | Replaces this tab's subscription. `fps` is clamped to 1 to 60 (default 30). Block names: `status`, `screen`, `cpu`, `pipeline`, `stats`, `os`, `trace`, `caches`. The next frame is complete. |
| `watch` | `items[{id, path, kind}]` | Watches parts of the circuit; `kind` is `nets` (levels of the wires), `fets` (transistor states) or `activity` (what changed). At most 500. An unknown path gives a `notice` and the item is dropped. |
| `memory` | `windows[{id, address, count}]` | Windows of memory to send as blocks. At most 20, each at most 6,561 trytes. Replaces the list. |
| `run`, `pause` | | Run or stop the clock |
| `step` | `unit`, `count` | `unit` is `instruction`, `cycle` or `phase` (the last two on the circuits), `fetch` (goes back to before the fetch of the present instruction, so that clock steps show its whole way; needs the circuits, `count` is not used; see [engines.md](engines.md#what-a-paused-machine-shows)), `line`, `into`, `over`, `out` (source-level, always on the fast engine) or `back` (undo, see [fast-engine.md](fast-engine.md#stepping-back)). `count` is 1 to 100,000; a large count is done in slices of 5 ms so that other tabs are served in between. Unknown unit: `notice`. |
| `runTo` | `address` | Run until the address is reached |
| `reset` | | Reset and run (only when powered) |
| `power` | `on` | Switch the machine on or off |
| `clock` | `hz` | Clock frequency; 0 means as fast as possible. Highest is 1e9. |
| `engine` | `mode` | `auto`, `fast`, `gates` or `transistors` |
| `features` | `features {pipeline, forwarding, prediction, icache, dcache, waitStates, fastAdder, largeCache, largeGuard, everyGate, mathChip, guard}` | The processor's options. Needs a different circuit for `fastAdder`, `largeCache`, `largeGuard` and `everyGate`, so that these four take effect a moment later. `guard` may be left out (it stays as it is). |
| `clockSync` | `mode` | How often the clock chip U23 takes over the real time: `second`, `five` (minutes) or `never`. Stored under the key `clock`, with its battery. |
| `syncNow` | | U23 takes over the real time once |
| `key` | `code`, `char`, `down`, `shift`, `ctrl`, `alt` | A key press or release. `code` is the machine's key code (0 to 121). |
| `text` | `text` | Typed or pasted text: queued (up to 100,000 characters) and given to the keyboard one key at a time as the machine takes them |
| `mouse` | `col`, `row`, `px`, `py`, `buttons`, `wheel` | Mouse position in text cells (0..79, 0..24) and pixels (0..242, 0..161) and buttons. A change of the buttons waits until the machine has read the one before (at most 20 ms of machine time or so when nobody reads), so that quick clicks are not lost; mere movements in between are merged |
| `setRegister` | `name`, `value` | Change a register of the stopped machine; an unknown name gives a `notice`. Besides the nine registers and `PC` the names include `S`, `CARRY`, `I`, `MODE` (the sign of the value is used for the flags), `EPC`, `EFL`, `IVEC`, `CFG`, `CAUSE`, `SCR0` and `SCR1` |
| `setMemory` | `address`, `values[]` | Write trytes |
| `record` | `on` | Turn the undo log on or off (moves the machine off the circuits) |

Unknown `t`: a `notice`, level `warning`.

### Frames (binary)

A frame is one WebSocket binary message with a **16-byte header** and a list of blocks. The byte order is little-endian, except where the table says otherwise.

| Offset | Size | Content |
|---|---|---|
| 0 | 4 | Magic: the ASCII bytes `TRN1` (`0x54524e31` when read big-endian) |
| 4 | int32 | Number of blocks |
| 8 | float64 | The machine's cycle counter at the time |
| 16 | | The blocks, one after the other |

Each block has an **8-byte header**: byte 0 the type, byte 1 zero, bytes 2–3 an unsigned 16-bit **id**, bytes 4–7 the payload length (int32). The payload follows and is padded with zeros to a multiple of 8 bytes, so that the next block starts aligned and 16-bit and 32-bit arrays can be viewed without copying. The id is 0 except for memory windows (the window's `id`), watches (the watch's `id`) and caches (0 instruction cache, 1 data cache).

| Type | Name | Payload | Wanted by |
|---|---|---|---|
| 1 | status | JSON: `powered`, `running`, `stop {kind, text}` (kinds `pause`, `step`, `breakpoint`, `watchpoint`, `halt`, `poweroff`, `trap`), `clockHz`, `actualHz`, `instructionsPerSecond`, `engine` (the setting), `engineNow` (what runs), `circuitShare`, `phase`, `halted`, `recording`, `features`, `clock {sync, ahead}` (the setting of U23, and by how many seconds a program has set it ahead of the real time), `designHash`, `cycles`, `instructions`, `program`, `where {…}` (address, text, symbol, offset, file, line, source, `unit`, `unitText`, `busText`, and when the circuits run `busNote`, the reason why nothing is on the bus, and `stage`: `fetch`, `decode`, `execute`, `memory` or `writeback`, how far the instruction has come; empty when they do not run), `voices[3]` | `status` |
| 2 | screen | int16 array: 36 header values — mode (0 text, 1 graphics), cursor, shape, border (-13..13), then palette from index 8 — followed by 2,000 × (character, attribute) in text mode, or 243 × 162 pixels in graphics mode | `screen` |
| 3, 4, 5 | nets, fets, activity | One byte per wire (level 0, 1, 2 for -, 0, +), the transistor states, or the changes of the part with this watch id | `watch` |
| 6 | memory | int16 trytes of the window with this id | `memory` |
| 7 | cpu | JSON: `registers {SP, FP, Y, X, A, B, C, D, E}`, `pc`, `s`, `c`, `i`, `mode` (- kernel, 0 trusted program, + ordinary program), `special {EPC, EFL, IVEC, CFG, CYC, CAUSE, SCR0, SCR1}` | `cpu` |
| 8 | pipeline | JSON: `live`, five `stages`, `stall`, `forwards`, `prediction`, `history`, `cacheUses` (only while the circuits run) | `pipeline` |
| 9 | stats | JSON: counters (total and recent) and the instruction mix | `stats` |
| 10 | os | JSON: processes, locks, mutexes with a name, memory blocks and consoles of TernDOS, read straight from kernel memory | `os` |
| 11 | trace | JSON: the last instructions and the heat map of addresses (turns on address counting in the engine) | `trace` |
| 12 | cache | 3 × 729 × 2 trytes of one cache (id 0 or 1), 3 × 243 × 2 with the small caches | `caches` |

A real frame, decoded (from the test client; `status` is 824 bytes of JSON, `screen` 8,072 bytes = 36 + 2 × 2,000 int16 values, `cpu` 248 bytes, `memory` 16 bytes = 8 trytes):

```text
  93 FRAME magic=54524e31 blocks=4 cycle=378863214 bytes=9208  status#0:824 screen#0:8072 cpu#0:248 memory#1:16
 162 FRAME magic=54524e31 blocks=2 cycle=379423603 bytes=1104  status#0:824 cpu#0:248
 262 FRAME magic=54524e31 blocks=1 cycle=379923579 bytes=272   cpu#0:248
```

Later frames hold fewer blocks, because **a block whose payload is byte-for-byte the same as the last one sent to this tab is left out**; a frame with no blocks is not sent at all. (The status block is the exception: it is sent again at least every 0.5 s, as a heartbeat, so that the page can tell a still machine from a dead server.) The first frame after `subscribe`, `memory` or `watch` is complete.

### Rates

| What | Rate |
|---|---|
| Frames | At most `fps` per tab (default 30, at most 60). A new frame is built only when the previous one has been sent: a slow tab loses frames, it does not queue them. |
| Early frame after input | After a key, text or the mouse, the next frame is brought forward to about 8 ms (`ReactionSeconds`) later, so that typing feels immediate at a low frame rate. |
| `status` | Looked at every 0.1 s; sent when changed, and at least every 0.5 s |
| `stats`, `os`, `trace` | At most every 0.2 s (5 per second), and only when the machine has moved since the last time |
| Speed measurement (`actualHz`, `instructionsPerSecond`) | Over windows of at least 0.5 s |
| Machine thread | Runs the machine in slices of 5 ms; `auto` mode gives the circuits bursts of 3 ms (see [engines.md](engines.md#how-the-server-picks-an-engine)) |

### A typical session

```mermaid
sequenceDiagram
    participant B as Browser
    participant C as ClientSession
    participant H as MachineHost (machine thread)
    B->>C: connect /ws (Origin checked)
    C-->>B: hello, breakpoints
    B->>C: subscribe {blocks:[status,screen,cpu], fps:10}
    C->>H: Post(Obey)
    H-->>B: frame (status, screen, cpu)
    B->>C: text {"calc 6 * 7\n"}
    H-->>B: program current / loaded / ended
    H-->>B: frame (screen, cpu changed)
    B->>C: close
    C->>H: Disconnect
```

Measured with a small Node client (`calc 6 * 7` sent as `text` at 1,545 ms after connecting): `program current COMMAND` after 23 ms, `loaded calc` after 36 ms, `ended` after 47 ms; the screen then showed `C:\>calc 6 * 7` and `  decimal  42`. In another run of 6.4 s with `fps` 10, 42 frames arrived.

### When a tab cannot keep up

`ClientSession` keeps two queues for a tab: events (text) and the one frame in flight. If more than 4,000 events or 16 MiB wait, the server aborts that socket (its send loop is probably stuck in the middle of a message) and the tab reconnects and starts again with a complete frame. A message longer than 1 MiB from the browser closes the socket with `MessageTooBig`. Keep-alive pings go every 20 seconds.

## Where to look in the source

| Topic | File |
|---|---|
| Start-up, wiring, error handling, pages | `src/TernarySim.Server/TernaryServer.cs`, `Program.cs`, `ServerOptions.cs` |
| Host, origin, handshake rules | `Web/RequestGuard.cs`, `Link/LinkHandshake.cs` |
| REST handlers | `Web/*Api.cs`, `Web/FileStore.cs`, `Link/LinkApi.cs` |
| One tab | `Machine/ClientSession.cs` |
| Messages and run control | `Machine/MachineHost.Commands.cs`, `MachineHost.Run.cs`, `MachineHost.Debugging.cs` |
| Frames | `Machine/MachineHost.Frames.cs`, `Protocol/FrameBuffer.cs`, `Protocol/Blocks.cs`, `Protocol/BlockDtos.cs`, `Protocol/Dtos.cs` |
| Browser side of the protocol | `web/src/net/protocol.ts`, `frames.ts`, `client.ts` |
| System, disk and folder | `Machine/SystemSetup.cs`, `BufferedDisk.cs`, `ShareWatcher.cs` |
| Logic analyser | `Circuits/Capture*.cs` |
| Serial cable | `Link/SerialLink.cs`, `LinkLine.cs`, `LinkCaller.cs` |
| Network | `Network/VirtualNetwork.cs`, `NetworkHandshake.cs`, `NetworkApi.cs` |
| Internet gateway | `Network/Gateway/InternetGateway.cs`, `GatewayPolicy.cs`, `HostNetwork.cs`, `MachineTcp.cs`, `GatewayApi.cs` |
