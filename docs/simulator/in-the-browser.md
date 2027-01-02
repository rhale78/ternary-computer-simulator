# The simulator in a web page, without a server

Since 2026-12-31 TernarySim can be built as a folder of plain files. Any web server that hands out files will do, also GitHub Pages. Nobody has to install anything: the whole computer, with its circuits, runs in the browser of the person who opens the page.

```
node tools/page.mjs                 writes artifacts/page
node web/tools/page-check.mjs       opens it in Chrome and checks it (run it in web/)
```

It needs the .NET SDK with the workload `wasm-tools`, and `npm ci` in `web/`. The first build takes about five minutes, because the program is compiled for the browser. `--quick` leaves that out: a build of one minute, for a look, that runs many times slower. `--only web` builds only the page.

## What works and what does not

| Works as with the server | Works only with TernarySim on your own computer |
|---|---|
| TernDOS with all its programs, compilers and games | Networks, the way to the Internet, the cable to a second computer |
| All levels: screen, registers, board, chips, gates, transistors | Drive H, the folder of the real computer |
| Single steps, stops, watches, sources, stepping back | The logic analyser's recordings, and the comparison of settings on the page **Performance** |
| Lab, lessons, book, gamepad, sound | Watching from another computer |
| Saved moments | A copy of the whole drive C as one file |

What does not work answers with a sentence that says so.

## How fast it is

Measured on 2026-12-31 in Chrome on the computer of the author: TernDOS is ready about 6 seconds after the page is opened (from a server on the same computer). A trial with the fast engine alone reached about 120 MHz while it calculated; the machine needs 5. With the circuits in view 5 MHz are nearly reached.

## How it is made

```
page (React) ── messages ──► worker.ts ──► Program.cs ──► PageHost ──► MachineHost, debugger, circuits
     │                          │
     └─ settings, circuits,     └─ drive C (IndexedDB)
        lessons, moments
```

- **`src/TernarySim.Web`** is a program for the browser. It compiles the same files as the server: `MachineHost`, the debugger, the circuits, the protocol. Only what needs a network, other programs or a database stays out. `PageHost` puts the machine together, and `PageRequests` answers what the page asks below `/api`. Both have no JavaScript in them, so the ordinary tests drive them (`PageHostTests`).
- **`web/src/local`** is the side of the page. `worker.ts` holds the machine, so that the page never stands still. `machine.ts` looks like a WebSocket to `net/client.ts`, and `net/ask.ts` is the one door for all other requests. `drive.ts` decides what is saved and when. The build switch is `VITE_IN_PAGE`; `withoutMachine` in `vite.config.ts` keeps all of this out of the ordinary page.
- **There is one thread.** The server has a thread that calls `MachineHost.Tick` again and again. Here the worker does, and between two rounds the messages of the page come in.
- **`tools/page.mjs`** builds the system, the program and the page at the same time, and packs the large files. `worker.ts` unpacks them itself, because not every server does that on the way.

## What it keeps

Everything stays in the browser of the visitor. The page asks no other address for anything, and `page-check.mjs` proves that.

| What | Where | Why |
|---|---|---|
| Sectors of drive C that the visitor has changed, and the drive they belong to | IndexedDB `ternarysim` | their own files, there on the next visit |
| Circuits of the Lab, progress of lessons, memory maps, saved moments | the same | as the server keeps them in its database |
| Reports about frame rate and errors | the same | only after **Accept**; they are not sent, and **Reject** deletes them |

When the page is a newer version than on the last visit, the files of the visitor move onto the new drive, by the same rules as an update of the server (`SystemUpdate`): files of the system are the new ones, except those that the visitor has changed.

- **One tab saves.** It holds a lock of the browser (`navigator.locks`). A second tab runs, too, but writes nothing, and says so at the top as long as it is open. Browsers have such locks only on pages that came over https or from this computer; on others nothing is saved, and the page says that.
- **All or nothing.** What has changed goes into the browser four times in a second, in one transaction. A sector counts as saved when the browser has confirmed it; until then it is tried again, and a line at the top stays.
- **When the files do not fit onto the drive of a new version,** the old drive is set aside whole. A line at the top offers it as a file (`.tfs`), which TernarySim on a computer of one's own can use.

Clearing the data of the site in the browser deletes all of it. There is no other copy.

## Before a page is published

2. Look at [COMPLIANCE.md](../COMPLIANCE.md) again: a hosted copy, and a build instead of source, are both named there as reasons.
3. Run `page-check.mjs`, and for an update `node tools/page-update-check.mjs`, which moves a used drive from the last release to the new one. It did so on 2026-12-31 with the release of 2026-12-27.
