# The programs of `C:\BIN`

**Level:** Start to School, depending on the program.
**You need:** [chapter 4](../04-the-prompt.md).

Every `.EXE` in `C:\BIN` is a program like the ones you will write yourself. This is the index. Each program has a section on one of the pages (files-and-text, languages-and-tools, system-tools, text-tools, screens-and-puzzles, qb, win-extras), always with the same parts, so that you can find what you need quickly.

## Index

| Program | One line | Page |
|---|---|---|
| `ASM` | assembler: assembly text into a program | [languages-and-tools](languages-and-tools.md#asm) |
| `AT` | waits for a time and then runs a command | [system-tools](system-tools.md#at) |
| `ATTRIB` | read-only, hidden and system files | [text-tools](text-tools.md#attrib) |
| `BASIC` | the BASIC language, as a program and as a prompt | [languages-and-tools](languages-and-tools.md#basic) |
| `BENCH` | measures the machine | [screens-and-puzzles](screens-and-puzzles.md#bench) |
| `PERF` | shows where the time of a program goes | [watch-chip](../../../hardware/watch-chip.md#the-counters) |
| `BROWSE` | shows web pages, from the network or the disk | [browse](browse.md) |
| `CAL` | a calendar of a month or a year | [text-tools](text-tools.md#cal) |
| `CALC` | calculator for decimal, trits and base 27 | [languages-and-tools](languages-and-tools.md#calc) |
| `CALENDAR`, `CARDS`, `CHARMAP`, `CHART`, `LOGIC`, `MUSIC`, `TASKS`, `VIEW` | the programs of the group Extras of WIN | [win-extras](win-extras.md) |
| `CC` | C compiler | [languages-and-tools](languages-and-tools.md#cc) |
| `CHKDSK` | checks the disk | [system-tools](system-tools.md#chkdsk) |
| `CONVERT` | a file in another form: texts of other computers, bytes, hexadecimal | [the binary world](../../3-programming/binary.md) |
| `DEBUG` | a monitor for memory and machine code | [languages-and-tools](languages-and-tools.md#debug) |
| `DESK` | windows made of text | [windows](../10-win.md#desk-windows-made-of-text) |
| `DIAG` | tests the whole computer | [system-tools](system-tools.md#diag) |
| `DRIFT` | a puzzle with a river | [screens-and-puzzles](screens-and-puzzles.md#drift) |
| `DU` | how much is in each folder | [text-tools](text-tools.md#du) |
| `DUMP` | shows a file as numbers | [files-and-text](files-and-text.md#dump) |
| `EDIT` | editor and programming environment | [chapter 6](../06-edit.md) |
| `FC` | compares two files | [files-and-text](files-and-text.md#fc) |
| `FILES` | file manager on the text screen | [files-and-text](files-and-text.md#files) |
| `FIND` | finds lines with a text | [files-and-text](files-and-text.md#find) |
| `FTP`, `FTPD`, `HTTPD`, `IPCONFIG`, `NETSTAT`, `NSLOOKUP`, `TELNET`, `TELNETD`, `TRACERT` | the internet programs | [The Internet](../../3-programming/internet.md) |
| `GREP` | finds lines by a pattern | [text-tools](text-tools.md#grep) |
| `IMAGE` | changes a picture: size, colours, turns, filters | [win-extras](win-extras.md#image) |
| `HASH` | check sums of files | [the binary world](../../3-programming/binary.md) |
| `HEAD`, `TAIL` | the first or last lines | [text-tools](text-tools.md#head-and-tail) |
| `LINK` | serial cable between two machines | [system-tools](system-tools.md#link) |
| `MEM` | memory for programs | [system-tools](system-tools.md#mem) |
| `MORE` | text, one screen at a time | [files-and-text](files-and-text.md#more) |
| `MOVE`, `XCOPY` | move and copy many files | [text-tools](text-tools.md#xcopy-and-move) |
| `MUTEX` | locks that programs share by name | [system-tools](system-tools.md#mutex) |
| `NET` | network: names, shared folders, chat | [system-tools](system-tools.md#net-and-ping) |
| `PACK` | files into one archive | [text-tools](text-tools.md#pack) |
| `PING` | does another computer answer? | [system-tools](system-tools.md#net-and-ping) |
| `PS` | the running programs | [system-tools](system-tools.md#ps-and-kill) |
| `TB` | BASIC with windows and a debugger | [tb](tb.md) |
| `SHEET` | a table that calculates | [screens-and-puzzles](screens-and-puzzles.md#sheet) |
| `SORT` | sorts lines | [files-and-text](files-and-text.md#sort) |
| `TCT`, `TERCET` | the translator of Tercet | [Tercet 1](../../3-programming/tercet/1-first-steps.md) |
| `TEE` | copies a pipe into a file | [text-tools](text-tools.md#tee) |
| `TERNARY` | numbers and trits on the screen | [screens-and-puzzles](screens-and-puzzles.md#ternary) |
| `TIDE` | the editor for Tercet, with help and a debugger | [tide](tide.md) |
| `TOP` | the running programs, live | [screens-and-puzzles](screens-and-puzzles.md#top) |
| `TOUCH` | new date, or a new empty file | [text-tools](text-tools.md#touch) |
| `TREE` | draws the folders | [files-and-text](files-and-text.md#tree) |
| `UNDELETE` | brings deleted files back | [files-and-text](files-and-text.md#undelete) |
| `WC` | counts lines, words, characters | [text-tools](text-tools.md#wc) |
| `WEB` | `BROWSE` with a window, one of the Extras of WIN | [browse](browse.md#web) |
| `WEAVE` | a loom of three colours | [screens-and-puzzles](screens-and-puzzles.md#weave) |
| `WHICH` | what runs when you type a name | [text-tools](text-tools.md#which) |
| `WIN` | the graphical desktop | [chapter 10](../10-win.md) |

The built-in commands (`DIR`, `COPY`, ...) are in [chapter 4](../04-the-prompt.md). The programs in `C:\SAMPLES` are not tools but examples, and they have their own tour: [../../3-programming/samples.md](../../3-programming/samples.md).

## How to find out about a program

Every program answers `NAME /?` with its help page, a text file in `C:\HELP`. That page is the shortest truth. This book adds what the page cannot: real output, mistakes and why. For the reference with all details see [../../../os/shell.md](../../../os/shell.md).

## The layout of a program section (for people who add programs)

New programs are added to the system all the time. A section of a new program should follow this skeleton, so that the pages stay alike. Copy it, fill it in with output you really got, and add a row to the index above.

```markdown
### NAME

**What it is for.** One or two sentences, the reason it exists.

**Syntax.**  `NAME [option] argument`

| Option | Meaning |
|---|---|
| `/X` | ... |

**Example.** A short real session (copy the output from the screen or from
`tern run disk.tfs --type "..."`), then one line that says what you see.

**What can go wrong.** A table: what you see, why, what to do.

**Exit code.** 0, 1 ...

**Try it.** One or two small tasks, with the answer in the exercises of the page.
```

Rules for such a section:

1. Every sentence of output comes from a real run. If you cannot run it, say so.
2. Say what the program does **not** do, if somebody could expect it.
3. Put the exit code in: batch files depend on it.
4. If a program is trusted (it can reach the kernel and ports, as `DEBUG`, `DIAG`, `CHKDSK` do) say so, and say what that allows. [Part 5](../../5-inside/README.md) explains the word.
5. Add it to the index here and, if it is for beginners, to the quick reference card ([chapter 12](../12-quick-reference.md)).
