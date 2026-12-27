# Programs for the system (chapter 8)

**Level:** School. `PS` and `MEM` can be used at Start level.
**You need:** [chapter 4](../04-the-prompt.md). The layout of each section is described in the [index](README.md).

These programs look at the computer itself: the programs that run, the memory, the disk, the chips, the cable. All transcripts were captured on a freshly built system; times and sizes are the real ones of that run and will differ a little on yours.

## PS and KILL

**What it is for.** `PS` lists the running programs. `KILL` ends one.

**Syntax.** `PS`. `KILL [pid | name ...]`: by number, or by name (every program of that name). Alone, `KILL` lists the programs.

**Example.**

```
C:\>LOCKS &
C:\>PS
  Pid Parent Screen State      Address     Size   CPU time  Name
    0      0      1 ready            0        0       0.01  IDLE
    1      0      1 sleeping         0        0       0.28  SYSTEM
    2      1      1 waiting     741766    54756       0.19  COMMAND
    3      1      2 sleeping    686362    54751       0.00  COMMAND
    4      1      3 sleeping    630958    54751       0.01  COMMAND
    5      2      1 waiting     618565    12054       0.04  LOCKS
    6      2      1 running     606172    12355       0.04  PS
    7      5      1 ready       593779    12070       0.00  LOCKS
    8      5      1 ready       581386    12070       0.00  LOCKS
```

Read it like a class list. **Pid** is the number of the process. **Parent** is who started it: the three shells (2, 3, 4) were started by the system (1). **Screen** is the console it writes on. **Address** and **Size** are where it sits in memory and how much, in trytes. **CPU time** is seconds of processor time. **State**:

| State | Meaning |
|---|---|
| ready | could run, waits for its turn |
| running | has the processor right now (here: `PS` itself, of course) |
| sleeping | waits for a key, the disk, a pipe or the clock |
| waiting | waits for a program it has started |

Process 5 (`LOCKS`) is `waiting`: it has started two helpers, 7 and 8, which are ready. A program that has several **threads** shows them below it. `PS` says *Deadlock* when threads wait for each other in a circle: then only ending the program helps ([Part 5, the kernel](../../5-inside/README.md)).

```
C:\>KILL
KILL needs the number or the name of a program. These are running:
    2  COMMAND           screen 1, 54,756 trytes
    3  COMMAND           screen 2, 54,751 trytes
    4  COMMAND           screen 3, 54,751 trytes
C:\>KILL 99
99: there is no such program, KILL alone lists them
C:\>KILL XYZ
XYZ: no such program is running, KILL alone lists them
```

A program that was killed reports the code of an interrupted program, `-11`: `[7] CRASH has ended with code -11` (this line is from the reference, [shell.md](../../../os/shell.md); we did not make it here). `KILL` is a command of the shell and needs no memory of its own, so it works when a program has taken all of the memory.

**What can go wrong.** `KILL` of a shell makes the system start a new shell on that screen within a fraction of a second. You cannot leave the system this way.

## MEM

**What it is for.** Shows how the memory for programs is used.

**Example.**

```
C:\>MEM
Memory for programs, in trytes
  all of it                5579766  ███████████████████████████
  in use                    195372  █░░░░░░░░░░░░░░░░░░░░░░░░░░
  free                     5384394  ███████████████████████████
  free in the RAM           601425  ███░░░░░░░░░░░░░░░░░░░░░░░░
  free in the upper RAM    4782969  ████████████████████████░░░
  largest free block       4782961  ████████████████████████░░░
  the kernel uses           274728

  Pid  Name              Address      Size
    2  COMMAND            741766     54756
    3  COMMAND            686362     54751
    4  COMMAND            630958     54751
    5  MEM                618565     11807

Map of the memory: digits are the last digit of the pid, dots are free or data
······························································55444443333322222
The upper RAM, where programs are slower
···············································································
```

`largest free block` is the one to look at when a program cannot be started: memory may be free in total and still be cut into pieces too small for it. Memory comes in two blocks. The **RAM** is used first. What does not fit there goes to the **upper RAM**, which is larger, but the caches do not keep it: a program that lands there is 1.5 to 3 times slower. (Unless you switch on **Large caches** in **Hardware**: then it is as fast as in the RAM.) The map at the bottom draws the memory from low addresses to high ones: dots are free, the digits show who sits where. In this run the programs sit in the high part of the memory and the low part is free. (The kernel's own part is *not* in the list; it has its own number: `the kernel uses`.) The same numbers, as a picture, are in the **Operating system** view of the web page.

## MUTEX

**What it is for.** Programs that work together can share a **mutex** (a lock) by *name*. `MUTEX` lists such named locks: who has them, how many programs have them open and how many wait. Without any:

```
C:\>MUTEX
No program has a mutex with a name
```

`MUTEX /U name` unlocks a lock that stayed locked after its owner ended, by hand. It is refused while the owner still runs. Programs get such a lock from `mutex_open()` in `<thread.h>`; the chapter on [threads in Tern C](../../3-programming/c-3-files-and-the-system.md) uses ordinary locks inside one program, and Part 5 covers the shared ones. None of the sample programs uses a named mutex today, so there is nothing to show you in a real run yet.

## AT

`AT` waits until the clock of the computer shows a time. Then it runs a command, once. Here the clock is set to five seconds before New Year first:

```
C:\>DATE 12-31-2026
Today is Thu 2026-12-31
C:\>TIME 23:59:55
The time is 23:59:55
C:\>AT 0:00 ECHO Happy new year
Waiting until 2027-01-01 00:00:00. Ctrl+C ends it.
Happy new year
C:\>DATE
Today is Fri 2027-01-01
```

- Without a date a time that has passed today means tomorrow. With one: `AT 12-31-2026 23:59:59 MUSIC NEWYEAR.MUS`.
- An `&` at the end lets you go on working: `AT 18:00 COPY *.TXT H: &`. `KILL` ends the waiting.
- It does not outlive switching off. The clock goes on without power, but no program does.
- `DATE /HOST` brings the real time back.

A program of your own does the same with `dos_wait_until` ([system calls](../../../os/system-calls.md#time-sound-and-the-rest)). The clock chip behind it is explained in [clock.md](../../../hardware/clock.md).

## CHKDSK

**What it is for.** Checks that the file system is in order. Does each file have as many sectors as its size needs? Do two files share a sector? Are there sectors that belong to nobody? It reads the disk directly and changes nothing. (It is a *trusted* program: the page guard does not stop it from using the disk's ports.)

**Example.**

```
C:\>CHKDSK
Checking drive C: TERNDOS

     19683 sectors of 729 trytes, 14348907 trytes in all
       298 for the system: boot sector, allocation table, kernel
      7934 in 460 files and 4 directories
     11451 free, 8347779 trytes

No problems found.
```

The disk has 19,683 sectors (3 to the power of 9) of 729 trytes (3 to the power of 6). Part 5 says what is in the first 298.

**Exit code.** 0 when nothing is wrong, 1 when problems were found, 2 when the disk cannot be checked.

## DIAG

**What it is for.** Tests the whole computer from the inside: every instruction, all of the memory, each chip. When a program goes wrong, DIAG tells you whether the machine itself is in order. When somebody builds a new version of a chip, DIAG tells whether it still does what the programs expect. [The page about DIAG](../../../os/diag.md) says what each test looks at and what it cannot see.

**Syntax.** `DIAG [rounds] [/Q] [word]`, `DIAG /L`.

| Form | Effect |
|---|---|
| `DIAG` | every test once |
| `DIAG /Q` | a quick run of a few seconds, without pictures and sound |
| `DIAG 10` | ten rounds, and a table at the end |
| `DIAG 0` | round after round until a key is pressed |
| `DIAG RAM` | only the tests with `RAM` in their names |
| `DIAG 5 /Q VIDEO` | five quick rounds of those |
| `DIAG /L` | what each test does; a star marks the tests of the quick run |

**Example.** A whole run of one round, on a freshly built system (the sizes of free memory change from run to run):

```text
C:\>DIAG 1
Arithmetic                 ok  390 cases
Logic and shifts           ok  260 cases
Multiply, divide, decimal  ok  217 cases
Jumps and conditions       ok  81 conditions, BR3, DJNZ
Loads and stores           ok  567 accesses, all three banks
Special registers          ok  6 registers, FLAGS, CYC, EI, IN, OUT
Traps and modes            ok  40 INT, refusals, page guard
Page map                   ok  pages elsewhere, missing, protected
Exchange by threads        ok  600000 exchanges, nothing lost
Pipeline and caches        ok  32 combinations, up to 3.6 times as fast
RAM, every trit            ok  1594323 trytes
RAM, addresses             ok  506226 free trytes, three patterns
RAM, march                 ok  506226 free trytes, 13 address lines
Upper RAM                  ok  4782969 trytes, 14 address lines
ROM                        ok  19683 trytes, 951 used, sum -189760750
Video memory               ok  177147 trytes
Video chip                 ok  6 registers, 27 colours, frames
Pictures on the screen     ok  all 19683 colours, fine graphics
Page flip                  ok  12 page flips, 11 on time
Interrupts and timer       ok  timer, 50000 cycles a tick, HLT
Second interrupt chip      ok  lines 9 and 10, U9 first, 12 to 17 free
Counters                   ok  3 counters, chain, interrupts
Pins                       ok  18 pins, three levels, interrupt
Wires on the header        left out: no wire from one pin to another
Block mover                ok  copy, fill, search, rectangles
Disk, drive C              ok  19683 sectors, a file written
Disk, orders and limits    ok  14 refused, registers, a sector written
Disk, copies by itself     ok  two sectors copied, two overlaps refused
Disk and bus together      ok  60 copies, 60 interrupts in 30 transfers
Host bridge, drive H       ok  a file written, read, deleted
Clock and random numbers   ok  clock runs, 1800 random words
Clock, setting and alarm   ok  set, held, alarm, line 9, two midnights
Secret numbers             ok  1800 words, all levels in each trit
Keyboard and mouse         ok  both controllers answer
Keys and a click           left out: needs a person: DIAG keys, DIAG tone
Sound                      ok  3 voices, and three notes to listen to
A tone to listen to        left out: needs a person: DIAG keys, DIAG tone
Serial port                ok  9 trytes through its loopback
Network                    ok  no cable; the sender works
Math chip                  ok  43008 results as the library has them, line 11
40 tests, no errors, 3 left out
```

The last line counts. **Left out** is a test that cannot be done here: no wire from one pin to another, nobody to press keys. That is no error, but no success either. A single run asks for some keys, a click and whether you hear a tone, and after 8 seconds without an answer it goes on. Two of the three left-out tests above are those questions.

The quick run tests less of each (20,000 trytes of RAM, not all):

```text
C:\>DIAG 1 /Q RAM
RAM, addresses             ok  20000 free trytes, three patterns
RAM, march                 ok  20000 free trytes, 13 address lines
Upper RAM                  ok  14 address lines
3 tests, no errors, 0 left out
```

An error says what came and what should have come, and the exit code is 1.

**What it does to the machine.** Nothing stays changed. Memory is tested word by word and put back. The disk gets two small files that are deleted again, two pictures fill the screen for a moment, and three notes sound. The clock is set to other times for a few milliseconds and goes on with the right one afterwards.

**Exit code.** 1 when there were errors, else 0.

**In WIN.** The same tests run in a window, *Diagnostics*: [chapter 10](../10-win.md#diagnostics).

## NET and PING

**What it is for.** Up to thirteen copies of TernarySim on one real computer can form a network. `NET` is how you work with it; `PING` asks another station whether it answers. The page [Settings](../02-the-web-page.md) says how to plug in: one page is the **switch**, the others **plug in** to its port. Without a plug the programs tell you:

```
C:\>NET
In the network socket: nothing. Choose the network in the settings of the web page.
Frames: 0 sent, 0 received, 0 damaged, 0 lost
C:\>PING 2
Nothing is plugged into the network socket. Choose the network in the settings of the web page.
```

(That is all we could capture: a network needs a second machine, and our test environment has one.) With a network the commands are:

| Command | Effect |
|---|---|
| `NET` | state of the network, and who else is there |
| `NET NAME ANNA` | gives this computer a name until it is switched off. Put the line into `C:\AUTOEXEC.BAT` to keep it |
| `NET SHARE C:\T` | lets the others list and get the files in `C:\T` and below. `/W` lets them also put files there. Ctrl+C ends it. There is no password |
| `NET DIR 2:` , `NET DIR ANNA:TEXTS\*.TXT` | lists what another station shares |
| `NET COPY 2:A.TXT C:\T` | gets a file. `NET COPY 2:*.* C:\T` all of them |
| `NET CHAT` | everybody who typed it reads what the others say |
| `PING 2 [times]` | asks station 2, and measures the time. The kernel there answers, whatever is running |

Until a file is complete, it is called `NETPART`; then it replaces the old one. Nothing leaves the real computer. Part 5 has the way from the wire to the chat.

## LINK

**What it is for.** The serial port, a line of two wires, connects this machine to a second TernarySim on the same computer. `LINK` tests it, chats over it, and sends files.

**Syntax.** `LINK [TEST [CHIP] | ECHO | CHAT | SEND file | RECEIVE [folder]]`. Esc or Ctrl+C ends each of them.

**Example.**

```
C:\>LINK
In the serial socket: nothing
Speed: 81 cycles per trit, up to 5144 trytes per second
Since the start: 0 trytes received, 0 sent; errors: 0 damaged, 0 lost

LINK TEST              sends 729 trytes round and compares them
LINK ECHO              sends everything back, for LINK TEST on the other side
LINK CHAT              both sides type
LINK SEND file         sends a file to LINK RECEIVE
LINK RECEIVE [folder]  takes a file from LINK SEND
C:\>LINK TEST CHIP
Sending 729 trytes round inside the chip
729 came back, 0 wrong, 0 lost
The chip counted 0 damaged and 0 lost trytes
4912 trytes per second; the wire can carry 5144
```

`LINK TEST CHIP` needs no socket: the test stays inside the chip. `LINK TEST` needs the **loopback plug** in the settings (it joins the outgoing wire to the incoming one) or `LINK ECHO` on the other side. A file that arrives is called `LINKPART` until it is complete.

## Exercises

1. Start `LOCKS &` and look at `PS`. Which processes are children of `LOCKS`? How does `PS` tell?
2. Which number in `MEM` tells you whether a program of 100,000 trytes can be started?
3. Run `DIAG 3 Pins`. What does it print at the end?
4. Run `CHKDSK`. Then create a file, delete it, and run `CHKDSK` again. Is anything different? Why?
5. What is the exit code of `DIAG NOSUCH`? How would a batch file test it?

## Answers

1. The ones whose `Parent` is the pid of `LOCKS` (here 5): 7 and 8, as in the list above.
2. `largest free block`. The total free memory can be big, and the program still does not fit when the free memory is in small pieces.
3. `Round 1`, `Pins ok ...`, `Round 2`, `Pins ok ...`, `Round 3`, `Pins ok ...`, and at the end a table line `Pins 3 ok` and `3 tests, no errors, 0 left out`.
4. `No problems found.` both times. The deleted file's sectors are free again, so the count of free sectors goes back to what it was. CHKDSK changes nothing.
5. It prints `There is no test with "NOSUCH" in its name. DIAG /L shows the names`, and `ECHO %ERRORLEVEL%` then shows `1` (we ran it). A batch file tests it with `IF ERRORLEVEL 1`.
