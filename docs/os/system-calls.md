# TernDOS system calls

A **system call** is how a program asks the kernel to do something it cannot do itself: read a file, start a program, draw on the screen. TernDOS has 113 of them; an unknown number is answered with `E_INVALID`. This page lists every call with its number, its C function from `os/lib/dos.h`, its arguments, its result, and the errors it can return. How a call travels through the kernel is described in [kernel.md](kernel.md).

## How to make a call

The number goes in register `A`, up to four arguments go in `B`, `C`, `D`, `E` (in that order), and the instruction `INT 33` enters the kernel. The result comes back in `A`; every other register is preserved. A number that is not in the tables below gives `E_INVALID` (-13).

From C you do not write this. Each call has a function in `dos.h` (`dos_open`, `dos_read`, ...) that returns the kernel's result unchanged. The compiler also has the built-in `__syscall(number, b, c, d, e)`, which the functions use and which you can use for a number of your own:

```c
int pid = __syscall(SYS_GETPID, 0, 0, 0, 0);       /* the same as dos_getpid() */
```

The C library's `stdio.h` (`fopen`, `printf`, ...), `stdlib.h` (`malloc`, `system`) and `conio.h` are built on these calls; programs that use them rarely call `dos_*` directly. See [c-library.md](c-library.md).

A calculation with `float` is not a system call. The library uses a trap of its own for it, `INT 34`: see [the math chip](../hardware/math-chip.md#who-uses-it). So has one calculation with 32 bits, `INT 35`: see [the binary coprocessor](../hardware/binary-chip.md#who-uses-it).

**Results.** A result of 0 or more means success (a handle, a count, a number); a negative result is an error. Compare against the names in `sys.h`; `strerror(code)` gives a text. The calls whose success value can be negative are `dos_wait` (an exit code) and `dos_random`; for every other call a negative result is an error.

**Buffers.** Every pointer argument is checked: a buffer that begins below address 365 or reaches past the end of video memory is refused with `E_INVALID`. So is a buffer that an ordinary program may not use itself: one that touches a page that is neither its own nor shared with everybody, because the page guard of the processor does not look at what the kernel does for a program. A trusted program may pass any buffer inside RAM. The name of a file and the computer's name are checked in the same way, page by page up to the 0 at their end, so a program cannot find out what another one has in memory by giving a file that name. Beyond that, paths are only held to the limit of 162 trytes.

## Error codes

| Value | Name | Meaning | Typical sources |
|---|---|---|---|
| -1 | `E_FAILED` | the operation failed; also a disk error, a write to a pipe with no reader, `dos_diskinfo` for drive H | many |
| -2 | `E_NOTFOUND` | no such file, directory, process or drive | open, stat, delete, wait, kill |
| -3 | `E_EXISTS` | the name is already used | mkdir, rename |
| -4 | `E_BADHANDLE` | not an open handle | close, read, write, seek, dup |
| -5 | `E_DENIED` | not allowed: read-only, in use, wrong kind of file; seek on the console | delete, rename, rmdir, kill |
| -6 | `E_DISKFULL` | no free cluster, or no room in the directory | write, create, mkdir |
| -7 | `E_NOTDIR` | a part of the path, or the target, is not a directory | chdir, readdir, rmdir |
| -8 | `E_ISDIR` | a directory where a file is needed | open, delete |
| -9 | `E_NOMEM` | no memory, or the program is too big | spawn |
| -10 | `E_FORMAT` | not an `.EXE`, or damaged; not a TFS disk | spawn |
| -11 | `E_INTR` | interrupted: the process was killed or Ctrl+C was pressed | read, sleep, wait, readkey |
| -12 | `E_MANYOPEN` | no free handle, open-file entry, node or pipe | open, pipe, dup |
| -13 | `E_INVALID` | a bad argument: mode, buffer address, empty path, name with forbidden characters | most |
| -14 | `E_NOTEMPTY` | the directory is not empty | rmdir |
| -15 | `E_UNFIT` | drive H: the file cannot hold these trytes: a file of bytes takes 0 to 255, a text nothing negative | write, close |
| -16 | `E_DAMAGED` | drive H: a `.TRB` file whose head, length or check sum is wrong | open |
| -17 | `E_MANYPROG` | the table of processes is full: 27 programs and threads, idle and the system among them | spawn |
| -18 | `E_LIBRARY` | a shared library that the program was built with is not in `C:\STORE`, or the file there is another one | spawn |

`strerror(code)` (and so `perror`, and the error messages of the shell) gives these texts: `E_FAILED` "The operation failed", `E_NOTFOUND` "File not found", `E_EXISTS` "Already exists", `E_BADHANDLE` "Bad file handle", `E_DENIED` "Access denied", `E_DISKFULL` "The disk is full", `E_NOTDIR` "Not a directory", `E_ISDIR` "That is a directory", `E_NOMEM` "Not enough memory", `E_FORMAT` "Not a program TernDOS can run", `E_INTR` "Interrupted", `E_MANYOPEN` "Too many open files", `E_INVALID` "Invalid name or value", `E_NOTEMPTY` "The directory is not empty", `E_UNFIT` "A file of this kind cannot hold this content on drive H:", `E_DAMAGED` "The file is damaged", `E_MANYPROG` "Too many programs are running", `E_LIBRARY` "A shared library is missing"; 0 gives "No error" and anything else "Unknown error".

## The calls

Notation: "→" gives the result on success.

### Processes

| # | C function | Arguments | Result and errors |
|---|---|---|---|
| 1 | `int dos_exit(int code)` | exit code | does not return. The code is what the parent receives from `dos_wait` and what the shell stores in `ERRORLEVEL` |
| 2 | `int dos_spawn(const char *path, char **argv, int flags, int *handles)` | program file (with extension, no search of `PATH`); `argv`: NULL-terminated list of argument strings, `argv[0]` is the program name (NULL or empty list: the file's own name); `flags`: `SPAWN_FOREGROUND` (0) or `SPAWN_BACKGROUND` (1); `handles`: NULL, or three handles for stdin, stdout, stderr (-1 = inherit) | → the new process number. Errors: `E_INVALID` (empty path, arguments over 19,683 trytes), `E_NOMEM`, `E_MANYPROG` (no free process slot), `E_FORMAT` (not a valid `.EXE`), `E_NOTFOUND`, `E_BADHANDLE` (a given handle is not open), `E_MANYOPEN`, `E_INTR` (the caller is being killed) |
| 3 | `int dos_wait(int pid)` | process number | waits until that process has ended, frees its slot, → its exit code. `E_NOTFOUND` if there is no such process or it is the caller itself; `E_INTR` if the caller is killed while waiting. Any process can be waited for, not only a child; after the first successful wait the slot is gone, a second wait gives `E_NOTFOUND`. **An exit code can be negative, so `E_NOTFOUND` and a program's own -2 cannot be told apart** |
| 4 | `int dos_getpid(void)` | | → the caller's process number |
| 5 | `int dos_kill(int pid)` | process number | → 0: the process is marked and ends at its next return to program code; it sleeps no longer if it was in an interruptible sleep. Its exit code will be -11. `E_NOTFOUND` (no such process, or it has ended), `E_DENIED` (the system processes `IDLE` and `SYSTEM`) |
| 6 | `int dos_sleep(int milliseconds)` | time | → 0 after at least that long, in ticks of 10 ms (a positive value below 10 waits one tick); 0 or negative returns at once; `E_INTR` if killed |
| 7 | `int dos_yield(void)` | | gives up the rest of the time slice; → 0 |
| 10 | `int dos_procinfo(int index, struct procinfo *info)` | `index` counts the processes that exist (state not 0), in slot order, from 0 | one line for each program, with the time of all its threads → 1 and fills `info`; → 0 when `index` is past the last process; `E_INVALID` for a negative index or bad buffer. `info->name` points into kernel memory (readable) |
| 39 | `int dos_breakmode(int on)` | 1: Ctrl+C ends the program (default); 0: Ctrl+C is delivered as an ordinary key (`KEY_CODE` 67 with the Ctrl modifier — see `HAS_CTRL`) | → the previous setting |

`struct procinfo` (`sys.h`): `pid`, `parent`, `state` (`PROC_READY` 1, `PROC_RUNNING` 2, `PROC_SLEEPING` 3, `PROC_WAITING` 4, `PROC_ENDED` 5), `console` (0 to 2), `base` (address of the program's memory block, 0 for the system processes), `size`, `ticks` (CPU time in 10 ms ticks), `name`.

`dos_spawn` is the plain system call: it passes the argument strings through and knows nothing about the environment. **Use `spawnv`, `spawnl` or `spawn_with` (below) from programs**, which add the environment variables and flush your buffered output first.

### Threads

A program may have several threads ([kernel.md](kernel.md#threads)). Use the functions of [`thread.h`](c-library.md#threadh) instead of these calls: they do without the kernel while nobody has to wait, and they tell the library that there are several threads.

| # | Name | Arguments | Result and errors |
|---|---|---|---|
| 76 | `SYS_THREAD` | `struct newthread *`, words: `start` (where the thread begins; gets the next two as arguments), `function`, `argument`, `stack` (trytes), `swap` and `swapped` (first and last address of the exchange in `swap.asm`), `own` (address of a word that each thread has for itself: `errno`) | → the number of the new thread. `E_NOMEM`, `E_MANYPROG` (no slot), `E_INVALID`, `E_INTR` (the program is ending) |
| 77 | `SYS_THREADEXIT` | exit code | ends the calling thread and does not return. In the main thread: waits until the others have ended, → 0 |
| 78 | `SYS_THREADJOIN` | thread number | waits until that thread has ended and frees its slot, → its exit code. `E_NOTFOUND`: no such thread in this program, or somebody else has had the code; `E_INVALID`: the caller itself; `E_INTR` |
| 79 | `SYS_THREADSELF` | | → the number of the calling thread; in the main thread it is the pid |
| 80 | `SYS_THREADINFO` | `index` from 0, `struct threadinfo *` | → 1 and fills `thread`, `program` (pid), `state`, `ticks`, `waits` (`WAITS_...`, 0 for anything else), `address` (of the mutex, semaphore or condition), `holder` (the thread that has the mutex, or whose end is waited for; 0 when nobody can say). → 0 behind the last one |
| 81 | `SYS_MUTEXLOCK` | address of a mutex | → 0 when the caller has it, after waiting if necessary. `E_INVALID`, `E_INTR` |
| 82 | `SYS_MUTEXFREE` | address of a mutex | gives it to the thread that has waited longest, or frees it, → 0 |
| 83 | `SYS_SEMWAIT` | address of a semaphore | takes one, or waits, → 0 |
| 84 | `SYS_SEMPOST` | address of a semaphore | gives one back, → 0 |
| 85 | `SYS_CONDWAIT` | addresses of a condition and of a mutex | frees the mutex, waits for the condition, takes the mutex again, → 0 |
| 86 | `SYS_CONDWAKE` | address of a condition; 1 or 0 | wakes all, or the one that has waited longest. Whoever is woken queues for its mutex, → 0 |

The next four are for mutexes that several programs share by name ([kernel.md](kernel.md#mutexes-with-a-name)). In C they are `mutex_open`, `mutex_take`, `mutex_give` and `mutex_info` of `thread.h`.

| # | Name | Arguments | Result and errors |
|---|---|---|---|
| 87 | `SYS_MUTEXOPEN` | name (1 to 15 characters, no spaces), 0 or `MUTEX_STAYS` | → a handle; `dos_close` closes it. `E_INVALID`: not a name; `E_MANYOPEN`: a table is full |
| 88 | `SYS_MUTEXTAKE` | handle, milliseconds (-1: for ever, 0: do not wait) | → 1 the caller has it, 2 the same but the one before ended without giving it back, 0 the time is over. `E_DENIED`: this thread has it already; `E_INTR` |
| 89 | `SYS_MUTEXGIVE` | handle | gives it to the thread that has waited longest, or frees it, → 0. `E_INVALID`: it is free; `E_DENIED`: a living thread has it, and that is not the caller |
| 90 | `SYS_MUTEXINFO` | `index` from 0, `struct mutexinfo *` | → 1 and fills `address`, `owner` (0 free, -1 its owner has ended and it stays locked), `opened`, `stays`, `waiting`, `name`. → 0 behind the last one |

Calls 1 (`dos_exit`) and 5 (`dos_kill`) end a program with all its threads. `dos_kill` and `dos_wait` take the number of a program, not of a thread.

### Memory

| # | C function | Arguments | Result and errors |
|---|---|---|---|
| 8 | `void *dos_alloc(int size)` | trytes | → address of a block of at least `size` trytes, **not cleared**, or 0 (NULL) when there is no room. Blocks come from the low end of the user heap. The block belongs to the process and is freed when the process ends |
| 9 | `int dos_free(void *block)` | address from `dos_alloc` | → 0; `E_INVALID` if the address is not the start of a block of this process; `E_DENIED` while another thread is in a call that reads or writes a part of the block, such as `dos_read` or `dos_write`, and for the memory that the program itself was loaded into |
| 11 | `int dos_meminfo(struct meminfo *info)` | | → 0 and fills `total` (trytes for programs, 5,579,766), `free`, `largest` (largest free block), `kernel` (trytes the kernel uses), `upper` (the part of `total` in the upper RAM, 0 without it) and `upper_free`. `dos_meminfo` passes the size of the struct as well; a program from before 2026-12-26 passes none and gets the first four; `E_INVALID` for a bad buffer |
| 107 | `__syscall(SYS_FENCE, address, 0, 0, 0)` | address from `dos_alloc`, at least 722 trytes | the last page of the block belongs to nobody until the block is freed: touching it ends the program → 0. `E_INVALID` if it is not a block of this process or it has only one page. The [strict heap](c-library.md#heaph) uses it; there is no function in `dos.h` |
| 74 | `int dos_blockmove(const struct blockmove *move)` | `to`, `from`, `count` (trytes in a row), `rows`, `to_step`, `from_step` (from the beginning of a row to the next one, may be negative), `fill` (1: fill with the tryte `value`) | copies or fills a rectangle with the block mover of the board → 0. Overlapping blocks are right in both directions, and so are overlapping rectangles when both steps are the same. `E_INVALID` when a row is not in memory of the program or video memory (`from` may also be in memory of the system), or `count` or `rows` (at most 9841) is not positive: then nothing has been written. `E_INTR` when the program was ended half way |
| 75 | `int dos_blockfind(const void *at, int count, int what, int how)` | `how` (`sys.h`): `FIND_VALUE` 1 looks for the tryte `what`, `FIND_OTHER` -1 for the first tryte that is anything else, `FIND_DIFFERENCE` 0 for the first place where the block at address `what` differs | → how many trytes lie before the place, so `count` when there is none. `E_INVALID` when `count` is not positive or a block is not in memory that the program may read; `E_INTR` |

`malloc` in the C library is usually the better choice: it keeps small blocks together in chunks and makes `free` cheap.

`dos_blockmove` costs about 2,200 cycles for the call and its checks, and then 2.4 cycles per tryte, 1.4 for a fill. `dos_blockfind` costs about 1,000 cycles, because the caches stay as they are, and then 1.4 cycles per tryte, or 2.4 for a comparison. You rarely need to call them yourself: `memcpy`, `memmove`, `memset`, `memcmp` and `memchr` do it where it is faster ([large blocks](c-library.md#large-blocks)), and so does `graph.h`.

### Files and directories

Paths may use `\` or `/`, are case-insensitive, may start with a drive letter (`C:` or `H:`), may be absolute (`\A\B`) or relative to the process's current directory, and may contain `.` and `..`. A process has **one** current directory, on one drive; a path with a different drive letter and no leading `\` is taken from that drive's root. Any other drive letter gives `E_NOTFOUND`. The names `CON` (the console), `NUL` (nothing) and `COM1` (the serial line) are devices in every directory. A path longer than 162 trytes gives `E_INVALID`. [file-system.md](file-system.md) lists the rules for names on drive C.

| # | C function | Arguments | Result and errors |
|---|---|---|---|
| 12 | `int dos_open(const char *path, int mode)` | `O_READ` (0): the file must exist; `O_CREATE` (1): create, or replace an existing file: it starts empty, and the old content is kept on the disk until the last close; `O_RDWR` (2): an existing file, read and write; `O_APPEND` (3): create if missing, every write goes to the end. For drive H one of `O_BYNAME` (9), `O_TEXT` (18), `O_BYTES` (27), `O_TRITS` (36) can be added, see [file-system.md](file-system.md#forms-of-files-on-drive-h); on C it changes nothing | → a handle (0..26, the lowest free one). `E_NOTFOUND`, `E_ISDIR`, `E_DENIED` (read-only file opened for writing; `O_CREATE` on a file that is open elsewhere), `E_MANYOPEN`, `E_INVALID` (bad mode, empty path, bad file name when creating), `E_DISKFULL`, `E_DAMAGED` |
| 13 | `int dos_close(int handle)` | | → 0; `E_BADHANDLE`. The last close of a file writes its directory entry. `E_DISKFULL` or `E_FAILED` when a file on C: was being replaced and not all of it could be written: it has its old content again |
| 53 | `int dos_discard(int handle)` | a file opened with `O_CREATE` | closes the file and forgets what was written: the old content is back, or the file is gone if it was new → 0, also when the disk was full. `E_INVALID` for everything else (other modes, a handle that was duplicated), which is just closed; `E_BADHANDLE` |
| 14 | `int dos_read(int handle, void *to, int count)` | | → number of trytes read; 0 at end of file; fewer than `count` at the end. On the console one call returns (part of) one line with its `\n`, and 0 for Ctrl+Z; on a pipe it returns what is there (at least 1) or 0 when every writer has closed. `E_BADHANDLE`, `E_INVALID` (bad buffer, negative count), `E_DENIED` (a write-end handle), `E_INTR`, `E_FAILED` (disk error) |
| 15 | `int dos_write(int handle, const void *from, int count)` | | → number of trytes written (all of them, except on a full disk). `E_BADHANDLE`, `E_DENIED` (handle opened `O_READ`), `E_INVALID`, `E_DISKFULL`, `E_FAILED` (pipe without a reader, disk error), `E_INTR`. Writing past the end of a file after a seek fills the gap with zeros |
| 16 | `int dos_seek(int handle, int offset, int from)` | `from`: `SEEK_SET` 0, `SEEK_CUR` 1, `SEEK_END` 2 | → the new position. `E_DENIED` on the console, `E_INVALID` on a pipe or `NUL`, for a negative target or a bad `from`, `E_BADHANDLE` |
| 26 | `int dos_dup(int handle)` | | → a new handle for the same open file (same position); `E_BADHANDLE`, `E_MANYOPEN` |
| 27 | `int dos_pipe(int *handles)` | array of two words | → 0 and `handles[0]` is the read end, `handles[1]` the write end; `E_MANYOPEN` (no pipe or no handle left), `E_INVALID` |
| 17 | `int dos_delete(const char *path)` | | → 0. `E_NOTFOUND`, `E_ISDIR` (use `dos_rmdir`), `E_DENIED` (read-only or open). Drive H: files are deleted on the host |
| 18 | `int dos_rename(const char *from, const char *to)` | | → 0. Works across directories on one drive. `E_INVALID` for two different drives or a bad new name, `E_EXISTS` (the new name is used), `E_DENIED` (open file, a directory that a process is in or below, moving a directory into itself) |
| 59 | `int dos_replace(const char *from, const char *to)` | two files | as `dos_rename`, but a file `to` may be there; then `from` takes its place in one step → 0. Whatever happens, there is a file `to` at every moment, the old one or the new one. `E_ISDIR` (one of them is a directory), `E_DENIED` (one of them is open, or `to` is read-only), and the errors of `dos_rename` except `E_EXISTS` |
| 60 | `int dos_temporary(const char *path)` | a file that may not exist yet | → 0. The file is deleted when the program ends, also by Ctrl+C, `KILL` or a trap. `E_INVALID` for a bad path, `E_NOMEM`. A power cut leaves it on the disk |
| 61 | `int dos_deleted(const char *folder, int from, struct dirent *entry)` | a directory on C; 0, then the last answer | → a number above 0 and the next deleted file in `entry`, with its name as it was; 0 at the end. `reserved[0]` is 1 when the file can come back and 0 when its place was used again. `E_INVALID` on H |
| 62 | `int dos_undelete(const char *path, int number)` | the name the file gets, in the same directory; the number from `dos_deleted` | → 0. `E_EXISTS` when the name is taken, `E_NOTFOUND` when the number is no deleted file, `E_FAILED` when its place was used again, `E_INVALID` on H or with a bad name |
| 19 | `int dos_mkdir(const char *path)` | | → 0; `E_EXISTS`, `E_NOTFOUND` (parent missing), `E_INVALID`, `E_DISKFULL` |
| 20 | `int dos_rmdir(const char *path)` | | → 0; `E_NOTDIR`, `E_NOTEMPTY`, `E_DENIED` (the root, a read-only directory, or the current directory of some process) |
| 21 | `int dos_chdir(const char *path)` | | → 0 and sets the caller's current directory (and with it, the current drive); `E_NOTFOUND`, `E_NOTDIR` |
| 22 | `int dos_getcwd(char *path)` | buffer of `PATH_MAX` (162) trytes | → the length of the path, which is also stored in the buffer, including the drive: `C:\WORK` |
| 23 | `int dos_stat(const char *path, struct dirent *entry)` | `entry` may be NULL to ask only whether the path exists | → 0 and fills the entry; `E_NOTFOUND`, `E_NOTDIR`, `E_INVALID` |
| 24 | `int dos_readdir(const char *path, int index, struct dirent *entry)` | `index` counts the entries of the directory from 0 in the order they are stored (not sorted); deleted entries do not count | → 1 with the entry; 0 when `index` is past the last; `E_NOTFOUND`, `E_NOTDIR`, `E_INVALID` (negative index) |
| 25 | `int dos_setattr(const char *path, int attributes)` | a sum of `ATTR_READONLY` (3), `ATTR_HIDDEN` (9), `ATTR_SYSTEM` (27); the directory attribute is kept as it was | → 0. `E_NOTFOUND`; `E_DENIED` for the root directory, and on drive H: when the host has no such attribute |
| 28 | `int dos_diskinfo(int drive, struct diskinfo *info)` | `'C'`, or 0 for the current drive | → 0 and fills `total` (sectors), `free` (sectors), `sector` (729), `label`; **`E_FAILED` for every drive but C**, drive H included (the comment in `dos.h` that says "'C' or 'H'" is wrong) |
| 29 | `int dos_sync(void)` | | writes the file allocation table and every changed sector to the disk; → 0, or `E_FAILED` on a disk error. See [file-system.md](file-system.md) |
| 108 | `int dos_filecopy(int from, int to, int count)` | two files on drive C, open and each at a multiple of 729 | the disk copies up to `count` trytes by itself; no tryte comes into memory, and other programs keep their speed → number of trytes copied, and both places move on by it. 0 at the end of `from` or when the disk cannot do it (drive H, a pipe, another place in a sector): then use `dos_read` and `dos_write`. `E_DISKFULL`, `E_FAILED`, `E_DENIED` when `to` is open for reading only |

`struct dirent` (`sys.h`) is the 27-tryte directory entry exactly as it is on the disk: `name[16]`, `attr`, `cluster`, `size`, `date` (`YYYYMMDD`), `time` (`HHMMSS`), `reserved[2]`. A name shorter than 16 trytes ends with 0, but a name of 16 trytes has no terminator; `entry_name` (see below) copes with both.

### Console

These calls address the console that the calling process belongs to, which need not be the one on the screen.

| # | C function | Arguments | Result and errors |
|---|---|---|---|
| 30 | `int dos_coninfo(struct coninfo *info)` | | → 0 and fills `cols` (80), `rows` (25), `page` (address of the text page: one word per cell), `attr` (current colour), `col`, `row`, `console` (0 to 2). `int dos_consize(struct coninfo *info)` is the same call with 4374 as its second argument: `page` stays 0. Use it when you do not write to the page by yourself, then a long output is four times as fast |
| 31 | `int dos_gotoxy(int col, int row)` | from 0 | → 0 |
| 32 | `int dos_setcolor(int attribute)` | `ATTR(fg, bg)` plus styles | → 0; takes effect for text written afterwards |
| 33 | `int dos_clear(void)` | | clears the screen with the current colour and homes the cursor; → 0 |
| 34 | `int dos_cursor(int shape)` | -1 hidden, 0 underline, 1 block | → 0 |
| 35 | `int dos_readkey(int wait)` | 1: wait for a key; 0: return at once. A program in the background hears no keys: 0 gives always 0, and 1 waits until the program is ended | → a key event: character + 19683 × (code + 243 × modifiers), decode with `KEY_CHAR`, `KEY_CODE`, `KEY_MODS`, `HAS_SHIFT`, `HAS_CTRL`, `HAS_ALT` (all in `sys.h`); 0 if `wait` is 0 and no key is waiting; `E_INTR` |
| 36 | `int dos_mouse(struct mouse *info)` | | → 0 and fills `col`, `row` (text cell), `buttons`, `wheel` (movement since the last call, which resets it), `px`, `py` (pixel position). `buttons` is 0 when the caller's console is not on the screen. Presses and releases of a button that happened since the last call come first, one per call; each has its own position |
| 109 | `int dos_held(int code)` | a `KEY_` code, 0 to 242 | → 1 while this key is down and what is typed goes to the caller, otherwise 0. For games: it needs no reading of keys, and it does not wait. Once a program has asked, a full queue of keys no longer stops the keyboard; what finds no room there is lost. `E_INVALID` for another code |
| 110 | `int dos_side(int voice, int side)`, `int dos_envelope(int voice, int steps, int speed)` | voice -1, 0 or 1; side -1 left, 0 both, 1 right; 16 trits, the lowest first: 1 louder, 0 stay, -1 softer; speed -4 (0.44 ms for a step) over 0 (35 ms) to 4 (2.9 s) | → 0, or `E_DENIED` while another program has the voice. `dos_voice` ends the old envelope, so call `dos_envelope` after it. `dos_note(hertz, ms, side, steps)` of the library plays one note on the middle voice, waits for its end and lets the 16 steps share its time. A ternary number is read from the right here: `0tT0TT` is softer, softer, stay, softer. The side stays for all notes of the program. When it ends, or when another program takes the voice, side and envelope are 0 again |
| 111 | `int watch_place(int place, void *address, int trytes, int kind)` | place -1, 0 or 1; 0 trytes give it up; kind 1 reads, -1 writes, 0 both. The memory has to belong to the program | → 0, `E_INVALID`, or `E_DENIED` while another program has the bus watcher U26. It belongs to the first program that uses it, until that program ends. Memory that the program gives back is no longer watched |
| 112 | `int watch_wait(struct touch *t, int ms)` | negative: no limit | → 1: something has touched a place, and `*t` says what; 0: the time is over. The first touch is kept, `more` says that there were others. `code` is a few instructions behind the one that did it, or 0 when the system did it for a program |
| 113 | `int bus_count(int which)`, `int bus_start(void)`, `int bus_stop(void)` | -4 instructions, -3 fetches, -2 loads, -1 stores, 0 touches, 1 ports, 2 cycles of waiting, 3 of sleep, 4 with a borrowed bus. 5 starts all at 0, 6 stops them and quiets the places until the next start or `watch_place` | → the counter; 5 and 6 give 0, or `E_DENIED` while another program has the chip. All of them count for the whole machine |
| 114 | `__syscall(SYS_OWNMEMORY, behind, (int)&length, 0, 0)` | an address, 0 at first | → where the next stretch of memory begins that belongs to the program, and its length in `length`; 0 when there is none behind it. The pages that guard the stacks of threads are left out. For the collector of Tercet |
| 115 | `__syscall(SYS_CHECKSUM, (int)sum, (int)bytes, count, 0)` | the CRC-32 so far as two halves, lower one first; bytes, one in each tryte | → 1, and the sum goes on; 0 when something is no byte, and then it stays as it was; `E_INVALID`. This is what `bin_crc32` of `binary.h` calls |
| 91 | `int dos_mousetime(void)` | | → the time in milliseconds, as `dos_millis()` counts, at which that has happened which `dos_mouse` told last. For a window manager, whose clicks may have waited |
| 105 | `int dos_stir(void)` | | → 0. `dos_readkey(KEY_OR_MOUSE)` on the same console returns 0 at once, or the next such call does. For a thread that has news for the one that waits for keys; `gui_wake()` uses it |
| 92 | `int dos_form(int handle)` | | → what drive H takes the open file for: `FORM_TEXT` 2, `FORM_BYTES` 3, `FORM_TRITS` 4, `FORM_RAW` 5 (`.EXE .PIC .PAK`), or 0 for everything that is not on H. `dos_opencopy(path, mode, from)` of the library uses it: a copy of bytes stays bytes, whatever its name |
| 37 | `int dos_setmode(int mode)` | 0 text, 1 graphics, 2 fine graphics (648 × 486) | → 0; `E_INVALID` for another number. Graphics mode **fills the picture black**. The kernel returns the console to text mode when the program ends. `E_DENIED`: a program on another console has two pictures, see `dos_flip` |
| 102 | `int dos_flip(int how)` | 1: shows the picture that was just drawn and gives the other one to draw in; 0: back to one | → the address of the picture to draw in. For mode 1 only. The first `dos_flip(1)` returns a second picture, black, and changes nothing on the screen; each one after it sleeps until the beam is below the picture and then changes what is shown. `E_DENIED`: another console shows graphics, or the program runs in the background; `E_INVALID`: not in mode 1. The rule is in the [contract](../spec/04-os.md#two-pictures); `gr_double` and `gr_show` use this call |
| 38 | `int dos_scroll(int top, int bottom, int lines)` | rows `top`..`bottom`; positive `lines` moves text up | → 0 |
| 63 | `int dos_winmouse(int window, const struct mouse *info)` | for a window manager that shows graphics; `col` and `row` count in the window | gives the mouse to the program in this window → 0; `E_NOTFOUND` when the window is not ours |
| 64 | `int dos_picture(void)` | | → 1 while the picture memory is the caller's, 0 while another program shows a picture or waits to. See [win.md](win.md) |
| 65 | `int dos_wintype(int window, int key)` | a key event as `dos_readkey` returns it | the program in this window gets it as from the keyboard → 1, or 0 when its 81 keys are full; `E_NOTFOUND` |

### Pins and counters

The header J10 has 18 pins and the pins of three counters. What they are is in [pins-and-counters.md](../hardware/pins-and-counters.md), the functions are in [`pins.h`](c-library.md#pinsh). A pin or a counter belongs to the first program that uses it until that program ends; another one gets `E_DENIED`. Reading is open to everybody.

| # | C function | Arguments | Result and errors |
|---|---|---|---|
| 66 | `int pins_mode(int which)` | one trit for each pin: + output, - input, 0 leaves it alone | → 0; `E_DENIED` |
| 67 | `int pins_write(int which, int levels)` | pins whose trit is 0 in `which` stay as they are | → 0; `E_DENIED` |
| 68 | `int pins_read(void)` | | → the levels on all 18 pins |
| 69 | `int pins_wait(int which, int milliseconds)` | -1: for ever, 0: do not wait | sleeps until one of the pins changes → + for each that has changed since `pins_mode` or since it was told the last time; 0 when the time is over. `E_DENIED`, `E_INTR` |
| 70 | `int counter_start(int counter, int period, int compare, int how)` | counter -1, 0 or 1; how: a sum of `COUNT_...` | → 0. While it runs already: new values without a break in the count. `E_DENIED`, `E_INVALID` |
| 71 | `int counter_stop(int counter)` | | → what was left; the counter is free for others. `E_DENIED`, `E_INVALID` |
| 72 | `int counter_read(int counter)` | | → what is left; `E_INVALID` |
| 73 | `int counter_wait(int counter, int milliseconds)` | -1: for ever, 0: do not wait | sleeps until the period ends → 1; 0 when the time is over; `E_FAILED` when the counter stands still; `E_DENIED`, `E_INVALID`, `E_INTR` |

### Network

What a station, a port and a datagram are, and how a reliable stream is built from them, is in [network.md](../hardware/network.md). `net.h` has functions that find a station by its name.

| # | C function | Arguments | Result and errors |
|---|---|---|---|
| 54 | `int dos_netinfo(struct netinfo *info)` | | → 0 and fills `station` (own number, 0 without a cable), `sent`, `received`, `damaged`, `lost` (frames since the start) and `name` |
| 55 | `int dos_netname(const char *name)` | at most 16 characters without spaces; `""` for none | → 0; `E_INVALID` |
| 56 | `int dos_netopen(int port)` | 2 to 9841, or 0 for any free port above 100 | → a handle; close it with `dos_close`. `E_EXISTS` when a program has the port, `E_MANYOPEN` when nine are open or no handle is free, `E_INVALID` |
| 57 | `int dos_netsend(int handle, const struct netmsg *message)` | `station` (0: all the others), `port`, `length` (at most 359), `data` | → 0 when it is on its way, which does not mean that it arrives. `E_FAILED` without a cable, `E_INVALID`, `E_BADHANDLE`, `E_INTR` |
| 58 | `int dos_netrecv(int handle, struct netmsg *message, int milliseconds)` | -1: for ever, 0: do not wait | sleeps until a datagram comes → 1, with `station` and `port` of the sender; 0 when the time is over. A `length` of 0 means that nobody has the port open to which this program had sent. `E_BADHANDLE`, `E_INVALID`, `E_INTR` |

### TCP/IP

Programs use `inet.h` ([c-library.md](c-library.md#ineth)), which makes connections and names out of these five calls. An address is four trytes from 0 to 255; all data are bytes, one in each tryte.

| # | C function | Arguments | Result and errors |
|---|---|---|---|
| 93 | `int dos_inetopen(int protocol, int port, const char *ip, int other)` | `INET_ICMP`, `INET_UDP` or `INET_TCP`; the own port, 0 for any free one; `NULL`, 0, or the only address and port it is to talk with | → a handle; close it with `dos_close`. `E_EXISTS` when another program has the port, `E_MANYOPEN` when 27 are open in the computer, `E_NOMEM`, `E_INVALID` |
| 94 | `int dos_inetsend(int handle, const struct inetmsg *message)` | `ip`, `port`, `ttl` (0: 64), `length`, `data`. TCP: `data` is the whole segment, and the kernel fills in ports and check sum | → 0 when it is on its way. `E_FAILED` without a cable, `E_NOTFOUND` when nobody can have that address, `E_INVALID` also when something is no byte, `E_BADHANDLE`, `E_INTR` |
| 95 | `int dos_inetrecv(int handle, struct inetmsg *message, int milliseconds)` | -1: for ever, 0: do not wait | sleeps until something comes → 1; 0 when the time is over. `error` not 0: a computer on the way (`ip`) says that a datagram did not arrive, 256 × type + code of ICMP. `E_BADHANDLE`, `E_INTR` |
| 96 | `int dos_inetstate(int handle, int state)` | `TCP_CLOSED` to `TCP_TIME_WAIT` | tells the kernel how far a connection is, so that it does the right thing when the program ends: a reset, or 30 seconds of TIME_WAIT. → 0; `E_INVALID` |
| 97 | `int dos_inetinfo(int what, int index, void *to)` | `INET_COUNTS`, `INET_LINKS`, `INET_PORTS`; 0, 1, 2 ... | → 1 and fills `struct inetcounts`, `inetlink` or `inetport`; 0 behind the last one; `E_INVALID` |
| 103 | `int dos_inetroute(int what, int value)` | `INET_ROUTER`: 1 or 0, passing on between the serial line and the network; `INET_VIA`: the station that does so for us, 0 for none; -1 only asks. `INET_PASSED`: how many. `INET_WAY`: `(int)ip` | → what holds now; for `INET_WAY` the number of the link that leads there, as in `INET_LINKS`; `E_INVALID`. `IPCONFIG` uses it |
| 104 | `int dos_settime(const struct datetime *now)` | `E_INVALID`: no such date or time, or not from 1980 to 2099 | Sets the clock for all programs and for the dates of files, and it goes on from there, also when the computer is off and on again: the chip [U23](../hardware/clock.md) keeps it. `NULL`: the time of the host again. `weekday` and `millis` do not count |

### The serial port

`dos_open("COM1", O_RDWR)` gives the port to the program, `E_DENIED` when another one or TCP/IP has it. `dos_read`, `dos_write` and `dos_close` work as for a file, and `COPY A.TXT COM1` works, too. The rules are in [04-os.md](../spec/04-os.md).

| # | C function | Arguments | Result and errors |
|---|---|---|---|
| 98 | `int dos_serialrecv(int handle, void *to, int count, int milliseconds)` | -1: for ever, 0: do not wait | sleeps until `count` trytes are there, or fewer for up to 10 ms → how many; 0 when the time is over. Ask for as many as you expect: then no time is lost. `E_BADHANDLE`, `E_INVALID`, `E_INTR` |
| 99 | `int dos_serialset(int handle, int rate, int round)` | 27 to 9841 cycles per trit, 81 at the start; 1 joins the wires inside the chip | waits until everything is sent → 0; `E_INVALID`, `E_BADHANDLE`, `E_INTR` |
| 100 | `int dos_serialinfo(struct serialinfo *info)` | | → 0 and fills it, also for a program that does not have the port; `E_INVALID` |
| 101 | `int dos_serialip(int on)` | 1: TCP/IP over the line, 0: off | → 0; `E_EXISTS`: it was on already; `E_DENIED`: a program has the port. `IPCONFIG /SERIAL` uses it |

### Time, sound, and the rest

| # | C function | Arguments | Result and errors |
|---|---|---|---|
| 40 | `int dos_gettime(struct datetime *now)` | | → 0 and fills `year`, `month`, `day`, `hour`, `minute`, `second`, `weekday` (0 is Sunday: a Thursday gave 4) and `millis` (0..999). The time of the clock chip: local time of the host, or what call 104 has made of it |
| 106 | `int dos_wait_until(const struct datetime *when)` | 1980 to 2099; `weekday` and `millis` do not count | sleeps until the clock shows this time or a later one, as exact as a second → 0, at once when it has passed. Somebody who sets the clock past it wakes the program, too, and one who sets it back lets it sleep on. `E_INVALID`: no such date or time; `E_INTR` |
| 41 | `int dos_millis(void)` | | → milliseconds since power-on, counted in machine time so it agrees with `dos_sleep`. Resolution is finer than a tick (it is interpolated); the value wraps at about 53 hours |
| 42 | `int dos_beep(int hertz, int milliseconds)` | | plays a tone and returns after it has ended; only one process can play at a time (others wait); → 0, or `E_INTR` |
| 42 | `int dos_voice(int voice, int hertz, int wave, int volume)` | voice -1, 0 or 1; 0 hertz: silence; wave -1 square, 0 triangle, 1 noise; volume 0 to 13 | sets one of the three voices and returns at once; it sounds until it is set again. A voice belongs to the program that has set it last, and **falls silent when that program ends, also by an error or `KILL`**. Silence from a program that does not have the voice changes nothing. → 0, or `E_INVALID`. `dos_beep` uses voice 0. (The same number as `dos_beep`: hertz, wave, volume, voice + 2) |
| 43 | `int dos_version(int *version)` | NULL, or an array of two words | stores major and minor (now 1 and 0) if given; → the major version, 1 |
| 44 | `int dos_random(void)` | | → a random word from the machine's random port, anywhere in the full range of an `int` |
| 45 | `int dos_reboot(int kind)` | 1: power off; 2: restart | writes all changed disk data first (`tfs_sync`), then writes the power port; `E_INVALID` for another number. Does not return on success |

The `rand()` of the C library is a separate, repeatable generator (see [c-library.md](c-library.md)); `dos_random` is the machine's.

## Examples

All of these ran on the system. This program (`C:\SAMPLES\CALLS.EXE` in the scratch disk used to write this page; it is not part of the shipped samples) calls many of the functions above. Each value in the output shows what the kernel returned:

```
date 2026-12-24 2:0:19 weekday 4
version result 1, v = 1.0
meminfo total 796433 free 606639 largest 606598 kernel 209422
diskinfo C: 0, total 19683 free 17717 sector 729 label 'TERNDOS'
diskinfo H: -1
getcwd length 3, 'C:\'
stat C:\README.TXT 0, attr 0 cluster 612 size 2001
stat nothing -2
  entry 0 LIB
  entry 1 SAMPLES
  entry 2 AUTOEXEC.BAT
  entry 3 HELP
  entry 4 README.TXT
  entry 5 COMMAND.EXE
  entry 6 COMMAND.SYM
  entry 7 BIN
readdir past the end 0
open handle 3
read 20
seek end 2001
read at end 0
write on read-only handle -5
open missing -2
open a directory -8
open on Q: -2
rmdir nonempty -14
bad buffer -13
sleep 15 ms: 355 -> 370
proc 5: pid 5 parent 2 state 2 console 0 name CALLS
kill 1: -5, kill 999: -2
wait 999: -2
bad call: -13
```

(Shortened: the lines for `random`, the other processes and the combined `close`/`mkdir` calls are left out.) Three observations:

- `open handle 3`: handles 0, 1 and 2 are stdin, stdout and stderr, so the first file a program opens is 3.
- `entry 0 LIB`, `entry 1 SAMPLES` ...: `dos_readdir` returns the order of the directory sectors, which is the order in which the entries were created, not alphabetical.
- A program that calls `printf("%d %d", dos_close(h), dos_close(h))` finds that **the right-hand argument is evaluated first**: the compiler pushes arguments last one first (`docs/spec/03-toolchain.md`). In the run, `printf("close %d, close again %d\n", dos_close(h), dos_close(h))` printed `close -4, close again 0`: the second call closed the handle, the first found it already closed. Put calls whose order matters on separate lines.

### Reading a file in C with system calls only

```c
#include <dos.h>

int main(void)
{
    char block[243];
    int h;
    int n;

    h = dos_open("C:\\README.TXT", O_READ);
    if (h < 0) {
        return 1;
    }
    while ((n = dos_read(h, block, 243)) > 0) {
        dos_write(1, block, n);                /* handle 1 is stdout */
    }
    dos_close(h);
    return 0;
}
```

### Starting a program and reading its output through a pipe

This is `CAPTURE.C`; its output is the output of `CALC 6 * 7`, which the parent read from the pipe:

```c
int pipe[2];
int handles[3];
char *args[4];
char line[100];
FILE *in;
int pid;

dos_pipe(pipe);
args[0] = "CALC";
args[1] = "6 * 7";
args[2] = NULL;
handles[0] = -1;                    /* stdin: as it is */
handles[1] = pipe[1];               /* stdout: into the pipe */
handles[2] = -1;                    /* stderr: as it is */
pid = spawn_with("C:\\BIN\\CALC.EXE", args, SPAWN_FOREGROUND, handles);
dos_close(pipe[1]);                 /* without this the pipe never ends */
in = fdopen(pipe[0], "r");
while (fgets(line, sizeof line, in)) {
    printf("child said: %s", line);
}
printf("exit code %d\n", dos_wait(pid));
```

```
C:\>CAPTURE
child said:   decimal  42
child said:   trits    000000000 00001TTT0     0t1TTT0
child said:   base 27  00002N                  0z2N
child said:   trytes   high 0, low 42
child said:   letter   *
exit code 0
```

## Starting programs from C: `spawnv`, `spawnl`, `spawn_with`

| Function | Meaning |
|---|---|
| `int spawnv(int mode, const char *path, char **argv)` | `mode` `P_WAIT` (0): wait and return the exit code; `P_NOWAIT` (1): start in the background and return the process number. The child gets a copy of the caller's environment variables. `path` is used as given: include the drive, directory and `.EXE` |
| `int spawnl(int mode, const char *path, ...)` | the same with the arguments in the call: `spawnl(P_WAIT, "C:\\BIN\\CALC.EXE", "CALC", "1+2", NULL)`. Argument 0 is the program's name. At most 26 arguments |
| `int spawn_with(const char *path, char **argv, int flags, int *handles)` | like `dos_spawn` but with the environment and with output flushed; `flags` and `handles` as in `dos_spawn` |
| `int system(const char *command)` | runs `command` through the shell (`COMSPEC /C command`) and waits; returns the shell's exit code |

How the environment travels: the kernel copies only a list of strings. `spawn_with` builds the list *arguments, a marker string (a single ESC character), the `NAME=value` strings, NULL*. The new program's start code (`__libc_start`) finds the marker, cuts `argv` there and points `__environ` at the strings after it. A program started by `dos_spawn` directly has no environment; one started by the shell has the shell's.

## Helper functions in `dos.h`

These are library functions, not system calls.

| Function | Meaning |
|---|---|
| `int isatty(int handle)` | 1 if the handle is the keyboard or the screen (a `dos_seek` returns `E_DENIED` only there), 0 for a file, pipe or `NUL` |
| `int help_wanted(int argc, char **argv, const char *name)` | for the start of `main`: when any argument is `/?`, prints `C:\HELP\name.TXT` and returns 1 (0 otherwise) |
| `int path_match(const char *pattern, const char *name)` | wildcard match with `*` and `?`, ignoring case; `*.*` matches everything |
| `int path_haswild(const char *path)` | 1 if the path contains `*` or `?` |
| `char *path_name(const char *path)` | pointer to the part after the last `\`, `/` or `:` |
| `char *path_extension(const char *path)` | pointer to the last `.`, or to the end |
| `void path_folder(const char *path, char *folder)` | `C:\A\B.TXT` gives `C:\A\` |
| `void path_join(char *to, const char *folder, const char *name)` | joins with a `\` when needed |
| `void path_full(char *full, const char *path)` | makes an absolute path from a relative one (`full` has `PATH_MAX` trytes) |
| `int path_isdevice(const char *name, int length)` | 1 when this one part of a path, of at most `length` trytes, is `CON`, `NUL` or `COM1`: nothing can be saved under it |
| `int path_isdir(const char *path)`, `int path_exists(const char *path)` | questions about a path |
| `int path_program(const char *name, char *found)` | looks for `name` with `.EXE`, then `.BAT`, in the current directory and along `PATH`; returns 1 and stores the full name |
| `void entry_name(const struct dirent *entry, char *name)` | copies a directory entry's name to a 17-tryte buffer, terminated |
| `int find_first(struct find *f, const char *pattern)`, `int find_next(struct find *f)` | loop over the names that match a pattern such as `C:\LIB\*.H`; 1: found, 0: nothing, negative: error. `f->path` is the full path, `f->entry` the directory entry |

```c
struct find f;
int ok;

for (ok = find_first(&f, "C:\\LIB\\*.H"); ok > 0; ok = find_next(&f)) {
    puts(f.path);
}
```
