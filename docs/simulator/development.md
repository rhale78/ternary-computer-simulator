# Development guide

How to build, run and test TernarySim, the conventions the code follows, and four worked recipes: a new instruction, a new system call, a new gate and a new lesson. The recipes were each tried in a throwaway copy outside the repository; the output shown is what those runs printed.

## Requirements

| Needed | Version | Where it is pinned |
|---|---|---|
| .NET SDK | 11.0, every feature band and patch (`rollForward: latestFeature`) | `global.json` |
| Node.js | 24; 22.12 or newer works | `start.ps1` and `start.sh` check for it; `web/package.json` has no `engines` entry |
| Chrome | any current | Playwright uses the installed Chrome (`channel: 'chrome'`) |
| Git Bash or any POSIX shell | | `tools/test.sh`, `src/TernarySim.Server/run.sh` |

Nothing else has to be installed. The solution uses these NuGet packages, all through central package management (`Directory.Packages.props`): `Microsoft.Data.Sqlite` 11.0.1, `Serilog.AspNetCore` 11.0.1, `Serilog.Sinks.File` 8.0.0, xunit 2.9.3 and `Microsoft.NET.Test.Sdk` 18.13.0. The web app's packages are pinned to exact versions in `web/package.json` (no `^` or `~`): React 19.3.1, Vite 8.4.5, Vitest 5.1.2, TypeScript 7.1.2, Playwright 1.66.1, zustand 5.1.1, elkjs 0.12.2.

`Directory.Build.props` sets `net11.0`, nullable reference types, implicit usings, invariant globalization (no culture surprises in number formats) and tiered PGO for every project.

## The repository

| Folder | Contents |
|---|---|
| `src/` | The projects described in [README.md](README.md#the-solution) |
| `tests/` | One xunit project per source project: `TernarySim.<Name>.Tests` for Circuits, Core, Hardware, Isa, Machine, Server, Storage, SystemImage, Toolchain |
| `os/` | The sources of TernDOS: BIOS and boot (assembly), kernel (C and assembly), library, shell, commands and tools, samples, the files of drive C: (`disk/`) |
| `web/` | The web app: Vite, React, TypeScript (`web/src`, tests next to the sources, `web/e2e`, `web/tools`) |
| `docs/spec/` | The specification, in eight parts. Where code and spec disagree, the code wins and the spec is wrong until fixed. |
| `docs/simulator/` | This documentation |
| `tools/test.sh` | Builds and tests one project in a private output folder |
| `tools/test-long.sh` | The long tests of the hardware, among them the start of TernDOS on gates |
| `artifacts/` | All build output (ignored by git) |

## Building

Build the whole solution:

```bash
dotnet build TernarySim.slnx -m:4 --artifacts-path artifacts/main
```

(For this document the individual projects were built and tested; the whole-solution command was not run.)

With `--artifacts-path`, output goes to `artifacts/<tag>/bin/<Project>/<configuration>/`. The command-line tool is then `artifacts/main/bin/TernarySim.Cli/release/tern.exe` (or `debug`); the server is `artifacts/main/bin/TernarySim.Server/…/TernarySim.Server.dll`. **Use a private tag when more than one session works in the same checkout**, as the scripts do, so that no build overwrites a file another process has open. Add `-nodeReuse:false` (or set `MSBUILDDISABLENODEREUSE=1`) so that no build server keeps files locked after the build.

Build the web app, which the server serves from `web/dist`:

```bash
cd web
npm ci
npm run build        # tsc is not run; use npm run typecheck for types
```

The same build makes the readable book in `web/dist/book` ([book-format.md](book-format.md)). A text that is refused stops the build; complaints are only printed.

## Running

| Goal | Command |
|---|---|
| Everything, one command | Windows: `.\start.cmd` or `.\start.ps1 [-Port 5117] [-NoBrowser] [-Rebuild] [-Network] [-NoInternet]`. Linux and macOS: `./start.sh` with the same options. Builds the web app when it is out of date, then runs the server in Release mode and opens the browser. |
| The server alone | `dotnet run --project src/TernarySim.Server -c Release -- --port 5117` (options in [server.md](server.md#start-up-and-configuration)) |
| A private copy beside a running one | `src/TernarySim.Server/run.sh <tag> <port> [options]`: builds into `artifacts/<tag>`, uses `artifacts/<tag>/data` as the data folder, starts with `--no-browser`. If the build fails because someone is editing, it falls back to the last good build in `artifacts/server-good`. |
| The web app with hot reload | `npm run dev` in `web/` (port 5173, proxies `/api`, `/book` and `/ws` to `TERN_SERVER`, default `http://localhost:5117`) |
| A second dev server for a private server | `TERN_TAG=me TERN_SERVER=http://localhost:5201 npx vite -c tools/vite.private.config.ts --port 5202 --strictPort` (its own dependency cache in `artifacts/vite-me`) |
| The tools | `tern help` ([command-line.md](command-line.md)) |

The Vite dev server on port 5173 is the one origin besides the server's own that the server accepts mutating requests from. For another port, start the server with `--origin http://localhost:<port>`.

## Testing

### .NET tests

```bash
tools/test.sh <tag> <Project> ["xunit filter"]
tools/test.sh me Core "FullyQualifiedName~T3"
```

The script runs `dotnet test tests/TernarySim.<Project>.Tests -v q -m:4 --artifacts-path artifacts/<tag>` with node reuse off and a timeout of 280 seconds. `<Project>` is one of `Circuits`, `Core`, `Hardware`, `Isa`, `Machine`, `Server`, `Storage`, `SystemImage`, `Toolchain`. The filter is an xunit `--filter` expression.

Tests in the repository fall into groups worth knowing about:

| Group | Where | Notes |
|---|---|---|
| Unit tests of the arithmetic and tools | Core, Isa, Toolchain | fast |
| Engine agreement | Machine (`LockstepTests`, `TimingTests`), Hardware (`BoardLockstepTests`, `BoardTimingTests`) | see [engines.md](engines.md#how-the-engines-are-kept-in-agreement); `TERNARY_FUZZ` is an environment variable that multiplies the number of random programs |
| Performance | Machine `SpeedTests` | trait `Kind=Performance` |
| Long runs | trait `Kind=Long` (for example all 32 switch settings against the gates) | `tools/test.sh` does not exclude them; to leave them out, add `Kind!=Long` to the filter. `tools/test-long.sh <tag>` runs the long ones of the hardware, each in a process of its own, in about 15 minutes: after every change of the kernel, the board or an engine |
| The operating system | SystemImage (kernel, shell, tools, desktop; each test boots TernDOS in a `HeadlessSession`) | the slowest project |
| The server | Server (`MachineHostTests`, REST, `SafetyTests`) | starts a `TernaryServer` on a free port |

Runs made for this document (build tag `simdocs/t`):

| Project | Result |
|---|---|
| Machine | `Passed! - Failed: 0, Passed: 114, Skipped: 0, Total: 114, Duration: 8 s` |
| Machine, filter `FullyQualifiedName~TimingTests` | `Passed: 22` |
| Hardware, filter `BoardLockstepTests`, `BoardTimingTests`, `CpuHandOverTests` | `Passed: 29, Duration: 2 m 36 s` |
| Storage | `Passed: 107, Duration: 2 s` |

The other projects were not run.

### Other systems

The suites run on Windows and Linux (checked on Ubuntu in WSL). macOS was never tried. What differs:

- Linux tells `a.txt` from `A.TXT`. A test that looks on the real disk for a file that a TernDOS program wrote uses `Spelled.Below`.
- A path of the simulated machine (`C:\T\ONE.C`) is not a path of the host: do not give it to `Path.GetFileName`.
- Every text file has LF ends, also on Windows (`.gitattributes`), except `*.cmd`.
- In WSL the shell also finds the npm of Windows. `start.sh` refuses it, because it fetches the packages of Windows.
- A test that needs Windows is marked `WindowsFact` and is skipped elsewhere, with the reason.

`.github/workflows/tests.yml` runs the quick suites on all three systems, by hand (**Actions**, **Run workflow**) or once a day when the repository variable `DAILY_TESTS` is `on`. It has not run yet.

### Web tests

```bash
cd web
npm run typecheck    # tsc --noEmit
npm test             # the tests of tools/book (node --test), then vitest run
npm run e2e          # playwright test
```

The tests of the drawings use recordings of the circuit, so that they need no server. Make them anew after a change of the hardware:

| Recording, in `web/src/explorer/layout` | Needed after a change of | Command, in `web` |
|---|---|---|
| `board.fixture.json`: the board and one of each kind of part | the board, or the pins of a chip | `node tools/board-fixture.mjs http://localhost:<port>` |
| `core.fixture.json` and `core.drawing.json`: the processor core | the core | `node tools/core-drawing.mjs http://localhost:<port>` |

`<port>` is that of a running server of the new version. Use one of your own with an empty `--data` folder. The board is recorded with the standard adder, small caches and no gates for ROM and disk; the script asks the server for that board, and afterwards for the settings that a new server has.

`npm test` runs every `src/**/*.test.ts(x)` file with Vitest in a Node environment (the view code is tested through its models, not through a DOM). The full run for this document took about 2 min 36 s and ended:

```text
 Test Files  1 failed | 61 passed (62)
      Tests  1 failed | 536 passed (537)
```

The failure is `src/explorer/layout/geometry.test.ts`, "enlarges the small stages, so that their names can be read when the whole processor is on screen". Run alone it fails the same way, so it is not a timing accident:

```text
AssertionError: expected -0.19999999999998863 to be close to +0, received difference is 0.19999999999998863, but expected 5e-7
 ❯ src/explorer/layout/geometry.test.ts:86:72
```

The assertion at line 86 says that no pin of an enlarged node may lie closer than 0 to an edge, and one pin lies 0.2 units outside. It is a bug in the layout code or the test and was left alone.

**Playwright** (`web/playwright.config.ts`) builds the web app privately into `artifacts/e2e-<port>`, serves it with `vite preview` on `TERN_E2E_PORT` (default 5230) and runs the specs in `web/e2e/` (`consent.spec.ts`, `frame.spec.ts`) against a stand-in server, `web/e2e/mock.mjs`, so that the tests need neither the simulator nor its data. It uses two workers and the installed Chrome. It was not run for this document.

**The printed book.** `cd web && node tools/print-check.mjs ../artifacts/<tag>/web` lays every page of the built book out as on A4 paper and names what is too wide or too high.

**The lesson walker** `web/tools/lessons.mjs` is a script, not a test: against a *running server* it opens every step of every lesson the way a learner does, uses "Do it for me" or solves the small machine, and reports every task that does not get done and every circuit part that does not exist.

```bash
cd web
node tools/lessons.mjs http://localhost:5117                  # all lessons
node tools/lessons.mjs http://localhost:5117 trit,voltage     # chosen lessons (comma-separated ids)
node tools/lessons.mjs http://localhost:5117 "" pictures      # also save pictures into a folder
```

It needs `playwright` and `vite` from `web/node_modules`. (The file is in `web/tools/`, not in the top-level `tools/`.)

## Conventions seen in the code

| Topic | Convention | Enforced by |
|---|---|---|
| Local variables | never `var`; always the explicit type | `.editorconfig`: `csharp_style_var_* = false:error` |
| Braces | always, also for one-line bodies | `csharp_prefer_braces = true:error` |
| Line ends | CRLF by default; LF for `*.c *.h *.asm *.sh` | `.editorconfig`, `.gitattributes` |
| Indent | 4 spaces; 2 for TypeScript, JavaScript, JSON, CSS, HTML, YAML, csproj and props | `.editorconfig` |
| Nullable | enabled everywhere; warnings are not errors | `Directory.Build.props` |
| Documentation comments | every public type has `/// <summary>`; comments say why, not what | review |
| Data access | no ORM: SQLite through `Microsoft.Data.Sqlite` with SQL in the code (`AppDatabase`) | by design |
| Database changes | add an entry to the `Migrations` array; **never edit a released one** | comment in `AppDatabase.cs` |
| Large classes | split into partial files named `Class.Topic.cs` (`MachineHost.Run.cs`, `FastEngine.Loop.cs`, `TimingModel.Table.cs`) | habit |
| Visibility | `internal` by default; `InternalsVisibleTo` for the test project and for `Hardware` (which uses engine internals) | csproj |
| Packages | one version per package in `Directory.Packages.props`; exact versions in `package.json` | review |
| Single source of truth | the opcode table is `InstructionSet.All`; the gate library is `Gates.All`; port numbers are constants in the device classes | by design |
| Tests | xunit, `[Fact]` and `[Theory]`, test class named after the subject, method names are sentences (`Paths_cannot_leave_the_folder`, `EveryLegalInput_GivesTheTableLevel_FullyDriven_WithoutSteadyCurrent`) | habit; both styles occur |
| Test hooks | `internal` properties with a name that says so (`TimingModel.AlwaysFully`) | habit |
| Web | TypeScript strict, function components, state in zustand stores (`web/src/net/stores.ts`), tests next to the code as `name.test.ts` | review |

## Recipe: add an instruction

The instruction set has one table, `src/TernarySim.Isa/InstructionSet.cs`. The assembler, the disassembler and the Handler mapping start from it. A new instruction still touches every layer that executes it. The list below was built by following the existing instruction **CNS** (tritwise consensus) through the repository (`grep` for `Op.Cns`, `Handler.CnsReg`):

| # | File | Change |
|---|---|---|
| 1 | `src/TernarySim.Isa/InstructionSet.cs` | Add a value to `enum Op` (the number is the op field of the first tryte, -40 to 40, free ones exist) and a row to `InstructionSet.All`: name, allowed forms (`R` register, `I` 9-trit immediate, `L` 18-trit immediate), `Shape` (how the operands are written), whether it sets flags, and a one-line summary. |
| 2 | `src/TernarySim.Isa/Semantics.cs` | For an ALU instruction, add a `case` to `Semantics.Alu`: the reference behaviour that both engines must agree with. |
| 3 | `src/TernarySim.Machine/Engine/Handler.cs` | Add `Handler` values (usually `XxxReg` and `XxxImm`), map them in `HandlerTable.For`, and list their traits in the two traits switches (reads Rd, loads, and so on). |
| 4 | `src/TernarySim.Machine/Engine/FastEngine.Loop.cs` | Implement the handlers in `RunLoop`. If the instruction can fault or touches devices, route it through `ExecuteSpecial` in `FastEngine.cs` instead. |
| 5 | `src/TernarySim.Hardware/Cpu/ControlTable.cs`, `src/TernarySim.Hardware/Datapath/Alu.cs` | The control signals for the decode stage, and the datapath: for a logic function this is a row in the function-select table in `Alu.cs`; a new arithmetic unit is new circuit design. |
| 6 | `src/TernarySim.Server/Debug/WhereBuilder.cs` | The sentence the debugger shows for the instruction (`Op.Cns => (CpuPart.Logic, "trits where {a} and {b} agree = {y}", null)`). |
| 7 | `src/TernarySim.Toolchain/C/MachineCode.cs`, `Peephole.cs` | Only if the C compiler should emit it. The assembler picks it up from the table automatically (`Asm/Mnemonics.cs` loops over `InstructionSet.All`). |
| 8 | Tests | Add the op to the random program generators `tests/TernarySim.Hardware.Tests/Cpu/RandomProgram.cs`, `ChaosProgram.cs`, `Board/BorderProgram.cs`, and to `Datapath/SpecTests.cs`, `AluTests.cs` and `WordOracle.cs`; add cases to `tests/TernarySim.Machine.Tests/InstructionTests.cs` and `TernarySim.Isa.Tests/IsaTests.cs`. |
| 9 | `docs/spec/01-isa.md` | The contract. |

The cycle cost comes from the handler's traits, not from a table you edit: the timing model reads `Traits` flags such as `MulDiv`, `Loads`, `Stores` and `Control`. A new instruction with an unusual cost needs a new trait and a change in `TimingModel` and in the gate pipeline (`PipelineControl.cs`), and the agreement tests then have to pass.

**Test first.** Write the failing tests (steps 8, then 2) before the engine code; `BoardLockstepTests` and `LockstepTests` tell you quickly if the two engines disagree.

## Recipe: add a system call

System calls are made with `INT 33`. The number is in register A and the arguments are in B, C, D and E; the result comes back in A. In C a program writes `__syscall(SYS_X, b, c, d, e)`. The table, the numbers and the wrappers are in `os/`:

| # | File | Change |
|---|---|---|
| 1 | `os/lib/sys.h` | `#define SYS_TWICE 54` (the numbers are consecutive) |
| 2 | `os/kernel/syscall.c` | Write the function, **add it at the end of the table `calls[]` and raise its declared size** (`static call calls[54]` is a fixed number), and raise the limit in `syscall()` (`number > SYS_TWICE`) |
| 3 | `os/lib/dos.c`, `dos.h` | A C wrapper such as `dos_millis()`, if programs should not call `__syscall` themselves |
| 4 | `docs/spec/04-os.md` | The table of calls |
| 5 | `os/disk/HELP/*.TXT` | Help text, if the call has a command |
| 6 | `tests/TernarySim.SystemImage.Tests/Kernel/` | A test that boots TernDOS and calls it |

The recipe was tried in a copy of the `os` folder in `artifacts/simdocs/os2` (the repository was not touched). The diff against the sources of that day:

```diff
--- os/lib/sys.h
+++ os2/lib/sys.h
@@ -57,6 +57,7 @@
 #define SYS_WINKEYS   50
 #define SYS_WININFO   51
 #define SYS_WINWAIT   52
+#define SYS_TWICE     53
--- os/kernel/syscall.c
+++ os2/kernel/syscall.c
@@ -436,6 +436,9 @@
+/* Throwaway example: twice(x) returns 2 * x. */
+static int sys_twice(int x) { return x * 2; }
+
-static call calls[53] = {
+static call calls[54] = {
@@ -450,11 +453,12 @@
-    (call)win_wait
+    (call)win_wait,
+    (call)sys_twice
 };
@@ -462,3 +465,3 @@
-    if (number < 1 || number > SYS_WINWAIT) return E_INVALID;
+    if (number < 1 || number > SYS_TWICE) return E_INVALID;
```

If the array size is forgotten, the build stops:

```text
kernel/syscall.c(457): error: too many values: the array has 53 elements
```

A test program, `twice.c`:

```c
#include <stdio.h>
#include <sys.h>

int main(void)
{
    printf("twice(21) = %d\n", __syscall(SYS_TWICE, 21, 0, 0, 0));
    printf("syscall 54 = %d\n", __syscall(54, 0, 0, 0, 0));
    return 0;
}
```

Built and run with the tools of [command-line.md](command-line.md):

```text
$ tern build os2 -o os2-build
os2-build: ROM 10780 trytes, 17308 sectors free on the disk
$ tern cc twice.c -o twice.exe --lib os2/lib
twice.exe: 2333 trytes, text 1988, data 210, bss 88
$ tern disk put os2-build/disk.tfs twice.exe '\BIN'
\BIN\twice.exe: 2333 trytes
$ tern run os2-build/disk.tfs --type "twice" --until "syscall 54" --seconds 5
...
C:\>twice
twice(21) = 42
syscall 54 = -13
```

Number 54 is past the end of the table and returns -13, the error code `E_INVALID`.

A new call has a security side: everything that comes in through a pointer has to be checked in the kernel (see `bad_buffer()` in `syscall.c`), because a user program may pass any number.

## Recipe: add a device

See [devices.md](devices.md#adding-a-device-a-worked-example), which has a complete worked example with code and output.

## Recipe: add a gate

The gate library is `Gates` in `src/TernarySim.Circuits/Gates.cs`. A gate is a `GateDef`: a name (the cell name in the design), a drawing symbol, the input names (one to four), a function from the input trits to the output trit, and optionally `binary: true` for two-level control gates. It joins the library when it is added to `Gates.All`. The transistor network for a gate that has no hand-drawn case in `TransistorLibrary.BuildGate` is **synthesised from its truth table** by `NetworkSynthesizer`; the gate-level simulator and the transistor-level simulator then both have it.

A median-of-three gate, tried in a copy of the Circuits project (`artifacts/simdocs/gate`; the repository was not touched):

```diff
--- Gates.cs
+++ Gates.cs
@@ -90,6 +90,12 @@
+    public static readonly GateDef Med = new("MED", "med", Three, (int[] t) => Math.Max(Math.Min(t[0], t[1]), Math.Min(Math.Max(t[0], t[1]), t[2])))
+    {
+        Title = "Median",
+        Summary = "The middle one of the three inputs.",
+    };
+
@@ -184,7 +190,7 @@
-        Sti, Nti, Pti, Buf, Min, Max, Nmin, Nmax, Sum, Cons, Any, Mul, Lead, Mux3, Mux2, Gate0, IsZero, IsPlus, Same,
+        Sti, Nti, Pti, Buf, Min, Max, Nmin, Nmax, Sum, Cons, Any, Mul, Lead, Mux3, Mux2, Gate0, IsZero, IsPlus, Same, Med,
```

A small program then asked for the transistor network and checked all 27 input combinations with `SwitchSolver`, the way `CellCircuitTests` does:

```text
MED: 27 input combinations, 37 transistors, combinations where the transistors disagree with the table or leave a problem: 0
gate list now holds 29 cells, last is XNOR2
```

So the synthesis works and agrees with the table. One existing test would reject this gate, though: `CellCircuitTests.SynthesisedCells_StaySmall` requires every library cell to have between 2 and 36 devices (`Assert.InRange(TransistorLibrary.For(gate).Devices.Count, 2, 36)`), and `MED` has 37. That is the intended signal: a gate that large should have a hand-made network (add a `case "MED":` to `BuildGate` with `StandardStages` and `b.Pass(...)`, as `MUX3` does) or be built from smaller gates in a module instead. (The test was not run against the copy; the limit is read from the source.)

Other things a new gate touches:

- The tests that loop over `Gates.All` run for it automatically (`CellCircuitTests`, `HdlTests` and others in `tests/TernarySim.Circuits.Tests`).
- The drawing symbol string (`"med"`) is a hint for the schematic code in the web app (`web/src/design`); a symbol it does not know should be checked in the Circuits and Lab views.
- The spec: `docs/spec/05-circuits.md`.

Using it in a design is a matter of the HDL in `ModuleBuilder.cs`, which instantiates cells by definition, and a change to a design changes what `Board.Elaborate` returns, and with it the *design hash* that the server sends to the browser in `hello` and in every status block (`designHash`).

## Recipe: add a lesson

Lessons are data: TypeScript objects in `web/src/lessons/content/` (`first.ts`, `computer.ts`, `threads.ts`, `bare.ts`, `deeper.ts`), collected in `content/index.ts` into `TRACKS` and `LESSONS`. The types are in `web/src/lessons/model.ts`:

| Type | Fields |
|---|---|
| `Lesson` | `id` (unique), `track` (one of the track ids: `first`, `computer`, `deeper`), `title`, `minutes`, `summary`, `steps` (at least 3) |
| `Step` | `title`, `text` (paragraphs in the small markup of `markup.ts`: `**bold**`, `{+}` `{0}` `{-}` trit symbols), optional `widget`, `actions`, `task` |
| `Widget` | `weights` (set trits to a goal), `gates`, `adder`, `threads` (two threads that the learner lets go on one instruction at a time, until an addition is lost or both are stuck), `quiz` (exactly one right answer, a reason for each) |
| `task` | `text`, `done` (a `Check`), `help` (a list of `Action` the learner may ask the program to do) |
| `Check` | `screen` shows a text, `circuit` opens a part, `clock`, `paused`, `stepped`, `feature`, `program`, `view`, `bare` (a program of `os/bare` has the machine to itself), `solved` |
| `Action` | `type` a line at the TernDOS prompt, `await` a program, `circuit`, `views`, `clock`, `features`, `engine`, `run`, `pause`, `step`, `break` (Ctrl+C), `stopAt` (stops a program in front of an instruction when a condition holds, with a breakpoint that is gone afterwards), `bare` (load a program of `os/bare`, or go back to TernDOS) |

`content.test.ts` enforces the rules: unique ids, a known track, at least 3 steps, between 12 and 130 words per step, a `help` for every task that is not `solved`, a widget for every `solved` task, one right answer per quiz and a reason for each answer, and closed markup. A lesson that breaks a rule fails the test with a message that names the step.

The example below was tried in a copy of `web/src/lessons` (`artifacts/simdocs/lessonweb`, with `node_modules` linked in; the repository was not touched). It is a lesson of three steps: text, a task with the weights widget, a quiz.

```ts
import type { Lesson } from '../model';

export const EXAMPLE: Lesson[] = [
  {
    id: 'halving',
    track: 'first',
    title: 'Halving a number',
    minutes: 5,
    summary: 'Why dividing by three is a shift and halving is not.',
    steps: [
      {
        title: 'Shifting right',
        text: `Moving every trit one place to the right divides by 3 and rounds to the nearest whole number. Look at {+0-}: that is 9 - 1 = 8.`,
      },
      {
        title: 'Write 8',
        text: `Set the trits so that they make 8. Think of the weights 1, 3 and 9 on a balance scale.`,
        widget: { kind: 'weights', trits: 3, goal: 8 },
        task: { text: 'Set the trits so that they make 8.', done: { when: 'solved' } },
      },
      {
        title: 'Check yourself',
        text: `Eight shifted one place to the right gives a number. Which one is it, and why does the digit that falls off not matter much?`,
        widget: {
          kind: 'quiz',
          question: 'What is 8 shifted right by one trit?',
          answers: [
            { text: '3', right: true, why: '{+0-} becomes {+0}, which is 3. 8 / 3 = 2.67 rounds to 3.' },
            { text: '2', why: 'Balanced ternary rounds to the nearest number, so 2.67 becomes 3.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
    ],
  },
];
```

To publish it, add `import { EXAMPLE } from './example';` to `content/index.ts` and `...EXAMPLE` to `LESSONS`. Result of `vitest run src/lessons/content.test.ts` on the copy:

```text
 Test Files  1 passed (1)
      Tests  5 passed (5)
```

With the text of step 1 cut down to `Too short.`:

```text
 FAIL  src/lessons/content.test.ts > the lessons > keep every step short enough to read beside the machine
AssertionError: halving: Shifting right: expected 2 to be greater than or equal to 12
```

Then run `node tools/lessons.mjs <server url> halving` against a running server: it tells you whether each task can really be completed in the live program.

## Measuring engines from a throwaway project

The numbers in [engines.md](engines.md) and [fast-engine.md](fast-engine.md) about hand-over, the table of situations and breakpoints came from a small console project that is **not** in the solution. It sits in `artifacts/simdocs/probe` (git-ignored), references `Core`, `Isa`, `Machine`, `Hardware`, `Toolchain`, `Storage` and `SystemImage` by `ProjectReference`, and is built like this:

```bash
dotnet build artifacts/simdocs/probe -c Release -m:4 -nodeReuse:false --artifacts-path artifacts/simdocs/out-probe
dotnet artifacts/simdocs/out-probe/bin/Probe/release/Probe.dll os
```

The pattern is: build a `Computer` with `ComputerOptions` (switches, wait states), assemble a program with `Assembler.Assemble`, write the image with `Memory.WriteTryte`, set `Cpu.Pc`, then run a `FastEngine` or a `GateEngine` on it and compare `Cpu.Registers` and the RAM. `TimingModel` is internal to the Machine assembly, so the probe read its private list of situations by reflection (`typeof(FastEngine).GetField("_timing", NonPublic | Instance)`). A project in the repository that needs the internals uses `InternalsVisibleTo` instead.
