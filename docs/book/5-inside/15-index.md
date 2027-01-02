# 15. Index of ports, system calls and vectors

**Level:** all. A reference: look things up here; do not read it from the top.
**Where the numbers come from.** The system calls from `os/lib/sys.h` (the numbers) joined to `docs/os/system-calls.md` (the C functions and groups) by a small script that read both files. The device ports from `docs/simulator/devices.md`, `docs/hardware/pins-and-counters.md`, and the constants of `os/kernel/kernel.h`, `pins.c` and `net.c`. The vectors, `CFG`, the memory map and the limits from [chapters 3, 4 and 11](03-traps-and-system-calls.md) and the reference pages they cite. The list was **not** checked against a running machine, except where a chapter shows a run.

Contents: [Vectors](#vectors) · [Error codes](#error-codes) · [System calls](#system-calls) · [Ports](#ports) · [Special registers and CFG](#special-registers-and-cfg) · [Addresses](#addresses) · [POST codes](#post-codes) · [Limits](#limits)

## Vectors

The vector table starts at `IVEC` = -729,000 (set by `_start`); slot *n* is at `IVEC + 9n`; all slots jump to `trap_entry` except -4 (`page_missing`), 34 (`math_order`) and 35 (`binary_order`) ([chapter 3](03-traps-and-system-calls.md#2-the-door-81-slots)).

| Vector | Cause | Message when an ordinary program causes it |
|---|---|---|
| -1 | illegal instruction | `illegal instruction` |
| -2 | division by zero | `division by zero` |
| -3 | forbidden instruction (`HLT RETI EI DI MTS IN OUT` in mode +) | `forbidden instruction`, unless `use_port` does it |
| -4 | page not in the guard | `memory that is not its own`, `null pointer` (page 0), or `stack overflow` (guard page below a thread stack) |
| -5 | store to a read-only page | `store into memory of the system` |
| -6 | a mapped program (MAP only) runs into a page the guard does not know | TernDOS maps no program |
| -10 | line 0, timer | |
| -11 | line 1, keyboard | |
| -12 | line 2, disk | |
| -13 | line 3, mouse | |
| -14 | line 4, host bridge (no handler) | |
| -15 | line 5, serial (switched on while a program has the port open) | |
| -16 | line 6, network | |
| -17 | line 7, counters | |
| -18 | line 8, pins | |
| -19 | line 9, clock alarm (U24) | |
| -20 | line 10, block mover has finished (U24) | |
| -21 | line 11, math chip has finished (U24) | |
| -22 to -27 | lines 12 to 17 (U24, nobody) | |
| 1 to 40 | `INT n` | 33 is the system call, 34 is one calculation on the math chip (`math_order`), 35 one on the binary coprocessor (`binary_order`); any other ends in `unknown trap` (read from `irq.c`) |

## Error codes

Every system call returns a negative number on failure ([chapter 3](03-traps-and-system-calls.md#4-a-system-call-step-by-step)). From `os/lib/sys.h`:

| Code | Name | Typical cause |
|---|---|---|
| -1 | `E_FAILED` | the operation failed; also the exit code of a program that crashed |
| -2 | `E_NOTFOUND` | no such file, directory or process |
| -3 | `E_EXISTS` | it exists already |
| -4 | `E_BADHANDLE` | not an open handle |
| -5 | `E_DENIED` | not allowed: read-only, in use, not the owner |
| -6 | `E_DISKFULL` | no room on the disk |
| -7 | `E_NOTDIR` | a name in the path is not a directory |
| -8 | `E_ISDIR` | it is a directory, a file was expected |
| -9 | `E_NOMEM` | out of memory, or no process slot |
| -10 | `E_FORMAT` | a program file is damaged |
| -11 | `E_INTR` | interrupted: killed while waiting; also the exit code of a killed program |
| -12 | `E_MANYOPEN` | too many open files |
| -13 | `E_INVALID` | a bad argument, a bad buffer, a name that does not fit, a call number out of range |
| -14 | `E_NOTEMPTY` | the directory is not empty |
| -15 | `E_UNFIT` | drive H: a file of this kind cannot hold these trytes |
| -16 | `E_DAMAGED` | drive H: a `.TRB` file whose head, length or check sum is wrong |

## System calls

The service number goes in `A` and the arguments in `B` to `E`; the result comes back in `A`. 113 calls, numbers 1 to 113, no gaps (`calls[]` in `os/kernel/syscall.c` is the table). The reference page with arguments and results is [docs/os/system-calls.md](../../os/system-calls.md); programs should call the C functions of `<dos.h>`, `<thread.h>`, `<pins.h>` and `<net.h>`, not `INT 33`. The threads group has no C function of its own in `dos.h`: use `<thread.h>`.

| # | Constant | C function | Group |
|---|---|---|---|
| 1 | `SYS_EXIT` | `dos_exit` | Processes |
| 2 | `SYS_SPAWN` | `dos_spawn` | Processes |
| 3 | `SYS_WAIT` | `dos_wait` | Processes |
| 4 | `SYS_GETPID` | `dos_getpid` | Processes |
| 5 | `SYS_KILL` | `dos_kill` | Processes |
| 6 | `SYS_SLEEP` | `dos_sleep` | Processes |
| 7 | `SYS_YIELD` | `dos_yield` | Processes |
| 8 | `SYS_ALLOC` | `dos_alloc` | Memory |
| 9 | `SYS_FREE` | `dos_free` | Memory |
| 10 | `SYS_PROCINFO` | `dos_procinfo` | Processes |
| 11 | `SYS_MEMINFO` | `dos_meminfo` | Memory |
| 12 | `SYS_OPEN` | `dos_open` | Files and directories |
| 13 | `SYS_CLOSE` | `dos_close` | Files and directories |
| 14 | `SYS_READ` | `dos_read` | Files and directories |
| 15 | `SYS_WRITE` | `dos_write` | Files and directories |
| 16 | `SYS_SEEK` | `dos_seek` | Files and directories |
| 17 | `SYS_DELETE` | `dos_delete` | Files and directories |
| 18 | `SYS_RENAME` | `dos_rename` | Files and directories |
| 19 | `SYS_MKDIR` | `dos_mkdir` | Files and directories |
| 20 | `SYS_RMDIR` | `dos_rmdir` | Files and directories |
| 21 | `SYS_CHDIR` | `dos_chdir` | Files and directories |
| 22 | `SYS_GETCWD` | `dos_getcwd` | Files and directories |
| 23 | `SYS_STAT` | `dos_stat` | Files and directories |
| 24 | `SYS_READDIR` | `dos_readdir` | Files and directories |
| 25 | `SYS_SETATTR` | `dos_setattr` | Files and directories |
| 26 | `SYS_DUP` | `dos_dup` | Files and directories |
| 27 | `SYS_PIPE` | `dos_pipe` | Files and directories |
| 28 | `SYS_DISKINFO` | `dos_diskinfo` | Files and directories |
| 29 | `SYS_SYNC` | `dos_sync` | Files and directories |
| 30 | `SYS_CONINFO` | `dos_coninfo` | Console |
| 31 | `SYS_GOTOXY` | `dos_gotoxy` | Console |
| 32 | `SYS_SETCOLOR` | `dos_setcolor` | Console |
| 33 | `SYS_CLEAR` | `dos_clear` | Console |
| 34 | `SYS_CURSOR` | `dos_cursor` | Console |
| 35 | `SYS_READKEY` | `dos_readkey` | Console |
| 36 | `SYS_MOUSE` | `dos_mouse` | Console |
| 37 | `SYS_SETMODE` | `dos_setmode` | Console |
| 38 | `SYS_SCROLL` | `dos_scroll` | Console |
| 39 | `SYS_BREAKMODE` | `dos_breakmode` | Processes |
| 40 | `SYS_GETTIME` | `dos_gettime` | Time, sound, and the rest |
| 41 | `SYS_MILLIS` | `dos_millis` | Time, sound, and the rest |
| 42 | `SYS_BEEP` | `dos_voice` | Time, sound, and the rest |
| 43 | `SYS_VERSION` | `dos_version` | Time, sound, and the rest |
| 44 | `SYS_RANDOM` | `dos_random` | Time, sound, and the rest |
| 45 | `SYS_REBOOT` | `dos_reboot` | Time, sound, and the rest |
| 46 | `SYS_WINOPEN` | `dos_winopen` | Windows |
| 47 | `SYS_WINCLOSE` | `dos_winclose` | Windows |
| 48 | `SYS_WINSIZE` | `dos_winsize` | Windows |
| 49 | `SYS_WINFOCUS` | `dos_winfocus` | Windows |
| 50 | `SYS_WINKEYS` | `dos_winkeys` | Windows |
| 51 | `SYS_WININFO` | `dos_wininfo` | Windows |
| 52 | `SYS_WINWAIT` | `dos_winwait` | Windows |
| 53 | `SYS_DISCARD` | `dos_discard` | Files and directories |
| 54 | `SYS_NETINFO` | `dos_netinfo` | Network |
| 55 | `SYS_NETNAME` | `dos_netname` | Network |
| 56 | `SYS_NETOPEN` | `dos_netopen` | Network |
| 57 | `SYS_NETSEND` | `dos_netsend` | Network |
| 58 | `SYS_NETRECV` | `dos_netrecv` | Network |
| 59 | `SYS_REPLACE` | `dos_replace` | Files and directories |
| 60 | `SYS_TEMPORARY` | `dos_temporary` | Files and directories |
| 61 | `SYS_DELETED` | `dos_deleted` | Files and directories |
| 62 | `SYS_UNDELETE` | `dos_undelete` | Files and directories |
| 63 | `SYS_WINMOUSE` | `dos_winmouse` | Console |
| 64 | `SYS_PICTURE` | `dos_picture` | Console |
| 65 | `SYS_WINTYPE` | `dos_wintype` | Console |
| 66 | `SYS_PINMODE` | `pins_mode` | Pins and counters |
| 67 | `SYS_PINWRITE` | `pins_write` | Pins and counters |
| 68 | `SYS_PINREAD` | `pins_read` | Pins and counters |
| 69 | `SYS_PINWAIT` | `pins_wait` | Pins and counters |
| 70 | `SYS_COUNTSTART` | `counter_start` | Pins and counters |
| 71 | `SYS_COUNTSTOP` | `counter_stop` | Pins and counters |
| 72 | `SYS_COUNTREAD` | `counter_read` | Pins and counters |
| 73 | `SYS_COUNTWAIT` | `counter_wait` | Pins and counters |
| 74 | `SYS_BLOCKMOVE` | `dos_blockmove` | Memory |
| 75 | `SYS_BLOCKFIND` | `dos_blockfind` | Memory |
| 76 | `SYS_THREAD` |  | Threads |
| 77 | `SYS_THREADEXIT` |  | Threads |
| 78 | `SYS_THREADJOIN` |  | Threads |
| 79 | `SYS_THREADSELF` |  | Threads |
| 80 | `SYS_THREADINFO` |  | Threads |
| 81 | `SYS_MUTEXLOCK` |  | Threads |
| 82 | `SYS_MUTEXFREE` |  | Threads |
| 83 | `SYS_SEMWAIT` |  | Threads |
| 84 | `SYS_SEMPOST` |  | Threads |
| 85 | `SYS_CONDWAIT` |  | Threads |
| 86 | `SYS_CONDWAKE` |  | Threads |
| 87 | `SYS_MUTEXOPEN` |  | Threads |
| 88 | `SYS_MUTEXTAKE` |  | Threads |
| 89 | `SYS_MUTEXGIVE` |  | Threads |
| 90 | `SYS_MUTEXINFO` |  | Threads |
| 91 | `SYS_MOUSETIME` | `dos_mousetime` | Console |
| 92 | `SYS_FILEFORM` | `dos_form` | Files and directories |
| 93 | `SYS_INETOPEN` | `dos_inetopen` | TCP/IP |
| 94 | `SYS_INETSEND` | `dos_inetsend` | TCP/IP |
| 95 | `SYS_INETRECV` | `dos_inetrecv` | TCP/IP |
| 96 | `SYS_INETSTATE` | `dos_inetstate` | TCP/IP |
| 97 | `SYS_INETINFO` | `dos_inetinfo` | TCP/IP |
| 98 | `SYS_SERIALRECV` | `dos_serialrecv` | The serial port |
| 99 | `SYS_SERIALSET` | `dos_serialset` | The serial port |
| 100 | `SYS_SERIALINFO` | `dos_serialinfo` | The serial port |
| 101 | `SYS_SERIALIP` | `dos_serialip` | The serial port |
| 102 | `SYS_FLIP` | `dos_flip` | Console |
| 103 | `SYS_INETROUTE` | `dos_inetroute` | TCP/IP |
| 104 | `SYS_SETTIME` | `dos_settime` | Time, sound, and the rest |
| 105 | `SYS_STIR` | `dos_stir` | Console |
| 106 | `SYS_WAITUNTIL` | `dos_wait_until` | Time, sound, and the rest |
| 107 | `SYS_FENCE` | (none: `__syscall` in `heap.h`) | Memory |
| 108 | `SYS_FILECOPY` | `dos_filecopy` | Files and directories |
| 109 | `SYS_HELD` | `dos_held` | Console |
| 110 | `SYS_VOICE` | `dos_side`, `dos_envelope` | Time, sound, and the rest |

## Ports

A port is a number in the range -13 to 156. `IN A, port` and `OUT port, A`; ordinary programs may do only the reads and the palette writes that `use_port` allows ([chapter 3](03-traps-and-system-calls.md#the-harmless-forbidden-instruction)). Devices have a **base** and sit in slots of 9: 0 pins, 9 interrupt controller, 18 timer, 27 keyboard, 36 mouse, 45 video, 54 disk, 63 host bridge, 72 clock, 81 sound, 90 serial, 99 system port, 108 network, 117 counters, 126 the second interrupt controller, 144 the math chip; the block mover is at -9. Where a device has registers *below* its base (the mouse at 34 and 35, the video at 42 to 44, the disk at 53, the system port at 98), they are listed under it.

### Interrupt lines

| Line | Device | Style |
|---|---|---|
| 0 | timer | pulse |
| 1 | keyboard | level |
| 2 | disk | pulse |
| 3 | mouse | level |
| 4 | host bridge | pulse |
| 5 | serial port | level while a character waits |
| 6 | network | level while a frame waits, or while the sender rests |
| 7 | counters | level |
| 8 | pins | level |
| 9 | clock alarm (U24) | level, while the alarm rings |
| 10 | block mover has finished (U24) | pulse, only when asked for |
| 11 | math chip has finished (U24) | pulse, only when the order asks for it |
| 12 to 17 | nobody (U24) | they read 0 |

A *pulse* line stays pending until the program acknowledges it; a *level* line follows a condition and drops when the cause is gone. The CPU takes the lowest-numbered line that is enabled and pending.

### The registers

| Port | Register | Device | Meaning |
|---|---|---|---|
| -13 | FOUND | Block mover | where a search found its tryte |
| -12 | TO_STEP | Block mover | step of the destination between rows |
| -11 | FROM_STEP | Block mover | step of the source between rows |
| -10 | VALUE | Block mover | the tryte to fill with or to look for |
| -9 | MOVER | Block mover | start, and status |
| -8 | FROM | Block mover | source address |
| -7 | TO | Block mover | destination address |
| -6 | COUNT | Block mover | trytes in a row |
| -5 | ROWS | Block mover | number of rows |
| 0, 1, 2, 3 | PINS, DIRECTION, CHANGED, ENABLE | Pins, bank A | levels, direction, which way each moved, interrupt enable |
| -1, -2, -3, -4 | the same four | Pins, bank B | the same, for pins 9 to 17 |
| 9 | PENDING | Interrupt controller | lines waiting, one trit each (line n = trit n); a + trit acknowledges |
| 10 | ENABLE | Interrupt controller | which lines are enabled |
| 11 | CURRENT | Interrupt controller | the line that would be taken now, -1 when none |
| 18 | COUNT | Timer | cycles left (read) |
| 19 | RELOAD | Timer | cycles in the period |
| 20 | CONTROL | Timer | write a positive number to start, 0 or less to stop |
| 27 | DATA | Keyboard | reading takes the oldest event; 0 if none |
| 28 | STATUS | Keyboard | number of events waiting |
| 29 | MODS | Keyboard | live modifiers: shift 1, ctrl 3, alt 9 |
| 34 | PY | Mouse | pixel row, 0 to 161 |
| 35 | PX | Mouse | pixel column, 0 to 242 |
| 36 | COL | Mouse | text column, 0 to 79 |
| 37 | ROW | Mouse | text row, 0 to 24 |
| 38 | BUTTONS | Mouse | left 1, right 3, middle 9 (sums) |
| 39 | WHEEL | Mouse | movement since the last read |
| 40 | EVENTS | Mouse | changes since the last read |
| 42 | BORDER | Video | border colour |
| 43 | PALDATA | Video | colour of the palette entry selected by PALINDEX |
| 44 | PALINDEX | Video | selects a palette entry (-13 to 13) |
| 45 | MODE | Video | 0 text, 1 graphics |
| 46 | START | Video | address of the first cell shown, counted from the start of VRAM |
| 47 | CURSOR | Video | cell number of the cursor |
| 48 | SHAPE | Video | cursor shape |
| 49 | FRAME | Video | frame counter at 60 Hz, from real time |
| 53 | SIZE | Disk | sectors on the disk, 0 without one |
| 54 | COMMAND | Disk | 1 reads sectors into RAM, 2 writes them from RAM |
| 55 | SECTOR | Disk | first sector |
| 56 | ADDRESS | Disk | RAM address |
| 57 | COUNT | Disk | number of sectors |
| 58 | STATUS | Disk | 0 ready, 1 busy, -1 bad request, -2 no disk |
| 63 | RUN | Host bridge | write 1 to run the request |
| 64 | REQUEST | Host bridge | RAM address of the request block |
| 68 | CONTROL | Clock | five switches: hold, alarm bank, armed, rang, follow the host |
| 69 | WEEKDAY | Clock | 0 Sunday to 6 Saturday |
| 70 | YEAR | Clock | year |
| 71 | MONTH | Clock | month |
| 72 | MILLIS | Clock | milliseconds |
| 73 | SECOND | Clock | second |
| 74 | MINUTE | Clock | minute |
| 75 | HOUR | Clock | hour |
| 76 | DAY | Clock | day of the month |
| 80 | ENVELOPE | Sound | course of the volume, 16 trits |
| 81 | VOICE | Sound | selected voice |
| 82 | FREQ | Sound | frequency in hertz |
| 83 | VOL | Sound | volume, 0 to 13 |
| 84 | WAVE | Sound | waveform |
| 85 | SIDE | Sound | - left, 0 both, + right |
| 90 | DATA | Serial port | oldest received tryte |
| 91 | STATUS | Serial port | trytes waiting, transmit and sense state |
| 92 | RATE | Serial port | clock cycles per trit (default 81) |
| 93 | CONTROL | Serial port | trit 0 interrupt on, trit 1 loopback |
| 94 | ERRORS | Serial port | check errors and lost trytes; reading clears |
| 97 | SECRET | System port | a secret random word for keys, from the host |
| 98 | EVENT | System port | the OS announces a program (loaded, ended, now running) |
| 99 | DEBUG | System port | a character for the debug log |
| 100 | POST | System port | power-on self-test code ([chapter 1](01-power-on.md#6-the-post-codes-in-one-table)) |
| 101 | RANDOM | System port | next number of a random generator |
| 102 | POWER | System port | 1 power off, 2 reset |
| 103 | CLOCK | System port | clock in kHz (5000 by default) |
| 106 | CONTROL | Network (U16) | as named in `os/kernel/net.c` |
| 107 | STATION | Network (U16) | this station's number |
| 108 | COMMAND | Network (U16) | 1 send, -1 fetch |
| 109 | ADDRESS | Network (U16) | RAM address of the frame |
| 110 | LENGTH | Network (U16) | frame length |
| 111 | STATUS | Network (U16) | status |
| 112 | ERRORS | Network (U16) | errors |
| 116 | ENDED | Counters (U17) | one trit for each counter; write + to acknowledge |
| 117 | CHANNEL | Counters (U17) | -1, 0 or 1: the counter the next four ports belong to |
| 118 | COUNT | Counters (U17) | what is left (read only) |
| 119 | RELOAD | Counters (U17) | the period |
| 120 | COMPARE | Counters (U17) | OUT is + while COUNT is greater |
| 121 | MODE | Counters (U17) | trit 0 run, 1 once, 2 what to count, 3 interrupt |
| 126 | PENDING | Second interrupt controller (U24) | trit i is line 9 + i, as port 9 for the lines 0 to 8 |
| 127 | ENABLE | Second interrupt controller (U24) | as port 10 |
| 128 | CURRENT | Second interrupt controller (U24) | as port 11 |
| 131 | | Binary coprocessor (U27) | always 32 |
| 132, 133 | UPPER, LOW | Binary coprocessor (U27) | the bits of A, 16 in a word |
| 134 | BYTES | Binary coprocessor (U27) | two bytes for the checksum in A |
| 135 | ORDER, STATUS | Binary coprocessor (U27) | write an order, read how far it is |
| 136, 137 | NUMBER, SECOND | Binary coprocessor (U27) | a whole number becomes the 32 bits of A or B; 136 gives the result back |
| 138, 139 | HALF, SECOND HALF | Binary coprocessor (U27) | 16 bits of A or B, as a number from 0 to 65535 |
| 144 | COMMAND, STATUS | Math chip (U25) | write an order, read how far it is |
| 145 | A | Math chip (U25) | the first number |
| 146 | B | Math chip (U25) | the second number |
| 147 | RESULT | Math chip (U25) | read only |
| 148 | | Math chip (U25) | always 14; an empty socket gives 0, so a program can ask whether the chip is there |
| 149 | CONTROL | Bus watcher (U26) | run, ask for an interrupt, clear the counters |
| 150 | SELECT | Bus watcher (U26) | which place, which counter |
| 151 | FROM | Bus watcher (U26) | first address of the place |
| 152 | TO | Bus watcher (U26) | last address of the place |
| 153 | KIND | Bus watcher (U26) | reads, writes or both; is it watched |
| 154 | HIT | Bus watcher (U26) | what touched a place; any write acknowledges |
| 155 | ADDRESS | Bus watcher (U26) | read only: where |
| 156 | COUNT | Bus watcher (U26) | read only: the chosen counter |

(The six network registers were taken from the `#define` lines of `os/kernel/net.c`; the meanings of 106, 111 and 112 are in [network.md](../../hardware/network.md#registers), which this index does not repeat. Ports 95 to 97, 104, 105 and 113 to 115 are not listed anywhere that I read.)

## Special registers and CFG

| Register | Meaning |
|---|---|
| `FLAGS` | four trits: S (sign, trit 0), C (carry, trit 1), I (interrupts enabled when +, trit 2), M (mode, trit 3) |
| `EPC` | return address after a trap |
| `EFL` | flags saved by a trap; for a new program 9 (trusted) or 36 (ordinary) |
| `IVEC` | address of the vector table; the low six trits are always 0 |
| `CFG` | the switches below |
| `CYC` | the cycle counter; written, it sets the frame for the next entry of the guard (virtual memory) |
| `CAUSE` | the vector number, and after a page fault the page; written, it enters a page into the guard |
| `SCR0`, `SCR1` | scratch registers for the first instructions of a trap |

| `CFG` trit | Value | Switch |
|---|---|---|
| 0 | 1 | PIPE: pipeline |
| 1 | 3 | FWD: forwarding |
| 2 | 9 | BP: branch prediction |
| 3 | 27 | ICACHE: instruction cache |
| 4 | 81 | DCACHE: data cache |
| 5 | 243 | GUARD: page guard (set by the kernel) |
| 6 | 729 | MAP: virtual memory for programs (TernDOS does not use it; the sample `PAGES.ASM` does) |
| 8 | 6,561 | write + to empty both caches (not stored) |

All five board switches on is 121. With the guard as the kernel sets it, 364.

## Addresses

| Area | Addresses |
|---|---|
| RAM | -797,161 to 797,161 (1,594,323 trytes) |
| Upper RAM | 2,391,485 to 7,174,453 (4,782,969 trytes), pages 3281 to 9841; the small caches do not keep it |
| ROM (BIOS) | centre -1,594,323, range ±9,841; reset starts at the centre |
| VRAM | centre 1,594,323, range ±88,573 |
| BIOS stack | -780,000; boot sector at -790,000 |
| Kernel | loaded at -729,360; vector table -729,360 to -728,631 (slot 0 at -729,000); entry -728,631 |
| User arena | 365 to 797,161, in pages of 729; page = (address + 364) div 729 |
| Page 0 | -364 to 364, belongs to nobody |
| Text pages of the 3 screens | VRAM + 75,452 + 4,374·n |
| Graphics picture | VRAM + 19,683; the second one of a program with two, and fine graphics: VRAM - 88,573 |

A word is 18 trits, -193,710,244 to 193,710,244; a tryte is 9 trits, -9,841 to 9,841; 3^18 = 387,420,489.

## POST codes

| Code | Who | Meaning |
|---|---|---|
| 1 to 7 | BIOS | processor, first memory, screen, all memory, disk, boot sector, jump |
| -1 to -7 | BIOS | the same step failed |
| 20, 21 | boot sector | started, kernel loaded |
| 30 | kernel `_start` | kernel entered |
| 31, 32 | `kmain` | kernel started, interrupts on |
| 33, 34 | `SYSTEM` | mounting C:, starting shells |
| 0 | `SYSTEM` | written at every round of its loop |

## Limits

| Limit | Value | Name |
|---|---|---|
| processes and threads together | 27 | `NPROC` |
| handles per process | 27 | `NHANDLE` |
| open files in the system | 81 | `NFILE` |
| different disk files open at once | 54 | `NNODE` |
| pipes, and the size of each | 9, 2,187 trytes | `NPIPE`, `PIPESIZE` |
| disk cache | 81 sectors | `NBUF` |
| kernel stack of a process | 2,187 trytes | `KSTACK` |
| time slice, ticks per second | 9 ticks, 100 | `SLICE`, `HZ` |
| path length | 162 | `PATHMAX` |
| name length | 16 | `NAMELEN` |
| directory entries in a sector | 27 | `DIRENTS` |
| consoles: screens, windows | 3, 9 | `NCON`, `NWIN` |
| key queue per console | 81 | `KEYQ` |
| line editor, history | 243, 16 | `LINEMAX`, `HISTORY` |
| memory blocks tracked | 2,916, the last 1,458 only for the kernel | `mem.c` |
| mutexes with a name | 27 | `shared.c` |
| network: ports, queue, packets | 9, 9, 54 | `NPORT`, `QUEUE`, `NPACKET` |
| program memory | addresses above 364 | `USER_LOW` |
