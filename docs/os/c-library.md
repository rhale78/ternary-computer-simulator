# The TernDOS C library

The C library is in `os/lib/` (on the disk: `C:\LIB`). It has 37 public headers (and the private `internal.h`, `guishare.h` and `imageread.h`) and about 8,100 lines of Tern C and assembly. There is no separate linker: the compiler assembles `crt0.asm`, your program and the library sources it needs in one go, and drops every function nobody calls, so a small program stays small. This page lists every header, grouped, with one line for each function, and shows the places where Tern C differs from the C you know. The system calls underneath are in [system-calls.md](system-calls.md); how to build programs is in [writing-programs.md](writing-programs.md).

Contents: [Differences from standard C](#differences-from-standard-c) · [Start and end of a program](#start-and-end-of-a-program) · [`sys.h`](#sysh) · [`stdio.h`](#stdioh) · [`stdlib.h`](#stdlibh) · [`heap.h`](#heaph) · [`string.h`](#stringh) · [`ctype.h`](#ctypeh) · [`time.h`](#timeh) · [`limits.h`, `float.h`, `stddef.h`, `stdarg.h`, `setjmp.h`, `errno.h`, `assert.h`](#the-small-headers) · [`math.h`](#mathh) · [`matrix.h`](#matrixh) · [`expr.h`](#exprh) · [`net.h`](#neth) · [`inet.h`](#ineth) · [`pins.h`](#pinsh) · [`watch.h`](#watchh) · [`bios.h`](#biosh) · [`dos.h`](#dosh) · [`thread.h`](#threadh) · [`conio.h`](#conioh) · [`graph.h`](#graphh)

## Differences from standard C

The compiler is Tern C, "C as in K&R second edition" with a few additions (`docs/spec/03-toolchain.md`). The entries below were checked with small test programs on a running system (`sizeof` 1, 2, 2; `INT_MAX` 193710244; `EOF` -9842; the `printf` and `strtol` results in the sections that follow).

| Topic | Binary C | Tern C on the TERN-1 |
|---|---|---|
| `char` | 8 bits | 1 **tryte** (9 trits): -9841 .. 9841. It holds a Unicode code point; text is one character per tryte |
| `int`, pointers | 32 or 64 bits | 1 **word** (18 trits, 2 trytes): -193,710,244 .. 193,710,244 |
| `sizeof` | bytes | **trytes**: `sizeof(char)` 1, `sizeof(int)` 2, `sizeof(char *)` 2 |
| `unsigned` | exists | **an error** ("there is no 'unsigned' in balanced ternary"). `long`, `short`, `signed` mean `int`. `size_t` is `int` |
| negative numbers | two's complement, one more negative value than positive | **symmetric**: `INT_MIN` is `-INT_MAX`. A number's sign is in its own trits; `-x` turns every trit around |
| overflow | wraps modulo 2^n | wraps modulo 3^18 around **zero**: `INT_MAX + 1` is `-193710244` (= `INT_MIN`). A `char` 9841 plus 1 is -9841 |
| `trit` | none | a type holding -1, 0, +1; storing a number keeps its **lowest trit** (`trit t = 5;` holds -1, since 5 = `1TT`) |
| `a & b`, `a \| b` | bitwise and, or | **trit by trit minimum and maximum**. `5 & 1` is **-4**, not 1. To test oddness use `x % 2` |
| `a ^ b` | bitwise xor | trit by trit sum modulo 3 (balanced): `1 ^ 1` is -1, `3 ^ 3` is -3 |
| `~a` | complement | invert every trit: the same as `-a` |
| `a @ b` | none | trit by trit **product**, the way to mask: `x @ 0t111` keeps the lowest three trits |
| `a << n` | times 2^n | times 3^n (`1 << 3` is 27) |
| `a >> n` | divide by 2^n, rounds toward minus infinity (signed) | divide by 3^n, **rounds to nearest**: `7 >> 1` is 2, `-7 >> 1` is -2, `100 >> 2` is 11 |
| `/`, `%` | C99: truncate toward zero | the same: `-7 / 2` is -3, `-7 % 2` is -1, `7 % -2` is 1 |
| comparison of 3 ways | none | `a <=> b` gives -1, 0, 1; `branch (a <=> b) { neg: ... zero: ... pos: ... }`; `t ?? n : z : p` picks by the sign of `t` |
| `EOF` | -1 | **-9842**: -1 is a valid tryte. Compare the result of `getc` as an **`int`**, never a `char` (a `char` holding EOF becomes 9841, a real character) |
| `printf` | `%d %u %x %o %c %s %p` | the same, with `%u` and `%p` printing the **signed** decimal value, and the additions `%t` and `%z`; `%b` prints in base 2 |
| `rand` | 0 .. 32767 or more | 0 .. `RAND_MAX` = 193,710,244 |
| `time` | seconds since 1970 | seconds since 2026-01-01; works from late 2019 to early 2032 |
| `float`, `double` | 4 and 8 bytes, base 2 | both 1 **word**, base 3: 14 trits of mantissa (6 decimal digits), up to ±1.8e19. A third is exact, a half is not. No infinity and no NaN |
| order of evaluating arguments | unspecified | **right to left**: arguments are pushed last first. `printf("%d %d", next(), next())` prints the second call's value first |
| struct by value | yes | not as argument or result (assignment works) |
| `long long` | 64 bits | accepted, but it is only an `int` of 18 trits (`long` and `short` are the same). `unsigned` is an error |
| bit-fields, designated initialisers | yes | no |

A small program written for this page (`GOTCHA.C`) printed these on the running system:

```
C:\>H:\GOTCHA
char 9841 + 1 = -9841
EOF stored in a char = 9841 (EOF is -9842)
5 & 1 = -4, 5 % 2 = 1, 6 % 2 = 0
trit t = 5 holds -1
-7 >> 1 = -2, 7 >> 1 = 2, -7 / 2 = -3
INT_MAX + 1 = -193710244
2 1
sizeof(int) 2, sizeof(char) 1
1 << 3 = 27, 3 ^ 3 = -3, 1 ^ 1 = -1, -1 ^ -1 = 1
```

Number literals: decimal `42`, ternary `0t1T0` (a `T` or `-` for the digit -1, `+` or `1` for +1), base 27 `0z2D` (digits `M N P Q R S T U V W X Y Z` for -13 .. -1, `0`..`9`, then `A B C D` for 10 .. 13), hexadecimal `0x1F`, character `'x'`.

## Start and end of a program

`crt0.asm` holds the entry point `_start`: the kernel starts a program with `A` = `argc` and `B` = `argv`; `_start` pushes them and calls `__libc_start` (`start.c`), which finds the environment (see [system-calls.md](system-calls.md)), calls `main(argc, argv)` and passes the result to `exit`. `main` may be declared `int main(void)` or `int main(int argc, char **argv)`; `argv[0]` is the name as it was typed (`H:\ARGS` when started as `H:\ARGS one two`). `exit(code)` runs the functions given to `atexit` (at most nine, last registered first), flushes all files and ends the process; `_exit(code)` ends at once. The default stack is 6561 trytes; a program can ask for another size with `.equ __stack, n` in an assembly source. The memory functions `memcpy`, `memmove`, `memset`, `strlen`, `strcpy` and `strcmp` are in `crt0.asm`.

## `sys.h`

The contract between the kernel and programs; included by `dos.h`, `conio.h`, `errno.h` and `stdio.h`. It defines: the system call numbers `SYS_*`; the error codes `E_*` (see [system-calls.md](system-calls.md)); `NULL`; `O_READ`, `O_CREATE`, `O_RDWR`, `O_APPEND`, and the [forms of drive H](file-system.md#forms-of-files-on-drive-h) `O_BYNAME`, `O_TEXT`, `O_BYTES`, `O_TRITS` with the answers `FORM_*`; `SEEK_SET`, `SEEK_CUR`, `SEEK_END`; `SPAWN_FOREGROUND`, `SPAWN_BACKGROUND`; the attribute values `ATTR_DIR` 1, `ATTR_READONLY` 3, `ATTR_HIDDEN` 9, `ATTR_SYSTEM` 27; the structures `struct dirent`, `coninfo`, `mouse`, `datetime`, `meminfo`, `diskinfo`, `procinfo`; the process states `PROC_*`; and for the keyboard and the screen:

| Item | Meaning |
|---|---|
| `KEY_CHAR(k)`, `KEY_CODE(k)`, `KEY_MODS(k)`, `KEY_HIGH(k)` | take apart a key event `k` = character + 19683 × (code + 243 × modifiers) |
| `HAS_SHIFT(k)`, `HAS_CTRL(k)`, `HAS_ALT(k)` | modifier tests (`MOD_SHIFT` 1, `MOD_CTRL` 3, `MOD_ALT` 9 are the modifier trit values) |
| `KEY_BACKSPACE` 8, `KEY_TAB` 9, `KEY_ENTER` 13, `KEY_ESC` 27, `KEY_SPACE` 32, `KEY_PGUP` 33, `KEY_PGDN` 34, `KEY_END` 35, `KEY_HOME` 36, `KEY_LEFT` 37, `KEY_UP` 38, `KEY_RIGHT` 39, `KEY_DOWN` 40, `KEY_INS` 45, `KEY_DEL` 46, `KEY_F1` 96 (F2 is 97, and so on) | key codes. A letter key's code is its capital letter: `'C'` is 67 |
| `ATTR(fg, bg)` | a text attribute: `fg + 27 × bg`; add `STYLE_UNDERLINE` 729 or `STYLE_STRIKE` -729, `STYLE_BLINK` 2187 or `STYLE_ITALIC` -2187, `STYLE_BOLD` 6561 or `STYLE_DIM` -6561. Each pair shares one trit |
| `RGB3(r, g, b)` | a colour from three trits: `9r + 3g + b`, each -1, 0 or 1 (27 colours) |
| colours | `BLACK` -13, `DARKBLUE` -12, `BLUE` -11, `DARKGREEN` -10, `DARKCYAN` -9, `GREEN` -7, `CYAN` -5, `DARKRED` -4, `PURPLE` -3, `OLIVE` -1, `GREY` 0, `LIGHTBLUE` 1, `LIGHTGREEN` 3, `LIGHTCYAN` 4, `RED` 5, `MAGENTA` 7, `ORANGE` 8, `PINK` 9, `YELLOW` 11, `CREAM` 12, `WHITE` 13 |

## `stdio.h`

Buffered files. A `FILE` is the structure `struct FILE`; `stdin`, `stdout`, `stderr` are `&__stdfiles[0..2]` for the handles 0, 1, 2. Output to a console is flushed at the end of each line; to anything else when the buffer (`BUFSIZ` = 729 trytes; larger pieces go past it) is full, on `fflush`, `fclose`, `exit`, and before a child program is started with `spawn*`. Constants: `EOF` (-9842), `BUFSIZ`, `FILENAME_MAX` (162).

| Group | Function | Description |
|---|---|---|
| Open and close | `FILE *fopen(const char *path, const char *mode)` | modes `r`, `w`, `a`, each with optional `+`; `b` and `t` are accepted and ignored (there is no text translation). NULL on failure, with `errno` set |
| | `FILE *fdopen(int handle, const char *mode)` | wraps an open system handle (a pipe end, for instance) |
| | `int fclose(FILE *f)` | flushes and closes; also the system handle |
| | `int fflush(FILE *f)` | writes buffered output; NULL: every open file |
| Blocks | `int fread(void *to, int size, int count, FILE *f)` | returns the number of items |
| | `int fwrite(const void *from, int size, int count, FILE *f)` | |
| Position | `int fseek(FILE *f, int offset, int from)` | `SEEK_SET`, `SEEK_CUR`, `SEEK_END` |
| | `int ftell(FILE *f)`, `void rewind(FILE *f)` | |
| State | `int feof(FILE *f)`, `int ferror(FILE *f)`, `void clearerr(FILE *f)`, `int fileno(FILE *f)` | `fileno` gives the system handle |
| Characters | `int getc(FILE *f)`, `int fgetc(FILE *f)`, `int getchar(void)` | return the character or `EOF` |
| | `int ungetc(int c, FILE *f)` | |
| | `int putc(int c, FILE *f)`, `int fputc(int c, FILE *f)`, `int putchar(int c)` | |
| Lines | `char *fgets(char *line, int size, FILE *f)` | keeps the `\n`; NULL at end of file |
| | `char *gets_s(char *line, int size)` | a line from the keyboard **without** the `\n` (there is no `gets`) |
| | `int puts(const char *s)` | adds a `\n` |
| | `int fputs(const char *s, FILE *f)` | adds nothing |
| Formatted output | `int printf(const char *format, ...)`, `fprintf(FILE *f, ...)`, `sprintf(char *to, ...)`, `snprintf(char *to, int size, ...)` | see below; `snprintf` returns the length the output would have had (11 for `"overflowing"`) and always ends the string |
| | `int vprintf`, `vfprintf`, `vsprintf`, `vsnprintf` | the same with a `va_list` |
| Formatted input | `int sscanf(const char *text, const char *format, ...)` | conversions `%d %i %x %t %z %f %e %g %s %c %n %%`, a width, and `*` to skip a field; returns the number of values stored. (There is no `scanf` or `fscanf`: read a line with `fgets` or `gets_s`, then `sscanf` it) |
| Files | `int remove(const char *path)`, `int rename(const char *from, const char *to)` | |
| Errors | `void perror(const char *what)`, `extern int errno` | `perror` prints `what: text` on `stderr`, where the text is `strerror(errno)` |

**Format specifiers of `printf`:**

| Specifier | Prints |
|---|---|
| `%d`, `%i` | signed decimal |
| `%u`, `%p` | also the **signed** decimal (there is no unsigned type, and a pointer is a signed number) |
| `%x`, `%X` | hexadecimal, lower or upper case; a negative number prints with a minus sign (`-2a` for -42) |
| `%o`, `%b` | octal, binary |
| `%t` | **balanced ternary**: digits `T`, `0`, `1` (42 is `1TTT0`, -42 is `T1110`) |
| `%z` | **base 27**: digits `M..Z` for -13..-1, `0..9`, `A..D` (42 is `2N`, -42 is `YC`) |
| `%f`, `%e`, `%g` | a `float` as `3.141592`, as `3.141592e+00`, or the shorter of the two without zeros at the end. The precision is 6 unless given; a float has no more than 6 or 7 digits that mean something |
| `%c`, `%s`, `%%` | a character, a string, a percent sign |

Flags `-` `+` `0` and space; a width and a `.precision` (for strings, the maximum length), either one a number or `*` to take it from the arguments; `l` and `h` are accepted and ignored. Verified output:

```
[42] [   42] [42   ] [00042] [+42] [ 42]            %d %5d %-5d %05d %+d % d
[ff] [FF] [377] [101] [1TTT0] [2N]                  %x %X %o of 255, %b of 5, %t %z of 42
negative: [-42] [-2a] [T1110] [YC] [-42] [-42]      %d %x %t %z %u %p of -42
[tern] [      tern] [tern      ] [ter] [T] [%]       %s %10s %-10s %.3s %c %%
[     7] [ab]                                       %*d with 6, %.*s with 2
```

```c
printf("%t\n", 2026);        /* 10T10001, as in the HELLO sample */
```

## `stdlib.h`

| Group | Function | Description |
|---|---|---|
| Memory | `void *malloc(int size)`, `calloc(int count, int size)`, `realloc(void *block, int size)`, `void free(void *block)` | sizes up to 729 trytes are served from chunks of 2,908 trytes (four pages of 729 trytes, less the 8 trytes that the kernel keeps for the label of a block) in size classes of 9 trytes; larger blocks come straight from the kernel (`dos_alloc`). `calloc` clears; `malloc` does not. NULL when out of memory |
| Numbers | `int atoi(const char *s)` | decimal; skips leading blanks; stops at the first non-digit (`atoi("  -17x")` is -17, `atoi("abc")` is 0) |
| | `int strtol(const char *s, char **end, int base)` | base 0 accepts every literal form (`42`, `-42`, `0t1T0`, `0z01M`, `0x1F`); base 3 and 27 are balanced (digits `T01`, or `M..Z 0..9 A..D`); base 10 and 16 work as usual |
| | `char *itoa(int value, char *text, int base)` | writes the digits; base 3 and 27 are balanced: `itoa(-42, buf, 3)` gives `T1110` |
| | `float strtod(const char *s, char **end)`, `float atof(const char *s)` | the nearest float; too large gives `FLT_MAX` and sets `errno` |
| | `int abs(int value)` | |
| Random | `int rand(void)`, `void srand(int seed)` | a linear congruential generator (multiplier 18117361, increment 7654321); the same seed gives the same numbers. For real randomness use `dos_random` |
| Searching | `void qsort(void *base, int count, int size, int (*compare)(const void *, const void *))` | |
| | `void *bsearch(const void *key, const void *base, int count, int size, int (*compare)(const void *, const void *))` | |
| End | `void exit(int code)`, `void _exit(int code)`, `void abort(void)`, `int atexit(void (*function)(void))` | `abort` ends with code 3 |
| Environment | `char *getenv(const char *name)` | the value, or NULL |
| | `int setenv(const char *name, const char *value)` | a NULL or empty value removes the variable; takes effect for programs started afterwards |
| | `char *envstring(int index)` | the *index*-th `NAME=value` string, or NULL |
| | `int system(const char *command)` | runs `command` through `COMSPEC /C` and returns its exit code |

Constants: `EXIT_SUCCESS` 0, `EXIT_FAILURE` 1, `RAND_MAX` 193,710,244.

## `heap.h`

`malloc` with checks. A program built with [`CC /B`](../toolchain/tern-c.md#index-checks) has them without this header. For any other program it is enough that one of its files includes it: from then on `malloc`, `calloc`, `realloc` and `free` are the checked ones in the whole program, the library too.

| Function | What it does |
|---|---|
| `int heap_mode(int mode)` | how blocks are made from now on; returns how it was until now. Blocks that exist stay as they are |
| `int heap_check(void)` | looks at all blocks, reports each damaged one and returns how many there are |

| Mode | What it finds | What it costs |
|---|---|---|
| `HEAP_PLAIN` | nothing | nothing |
| `HEAP_MARKED`, the mode at the start | something was written just before or behind a block. It is found by `free`, `realloc`, `heap_check()` and at the end of the program, so afterwards | 16 trytes for each block |
| `HEAP_STRICT`, for tests | reading or writing behind a block, **at that very instruction**: the block ends where forbidden memory begins | at least 1,458 trytes for each block, and two system calls |

```text
heap: the block of 9 trytes, made at offset 305 was written behind its end
heap: free at offset 333 has found it
```

The program ends with exit code 1. `free` of something that is not a block, or of a block that is already free, is reported in the same way. The offset is the one in the `.SYM` file ([finding the line](writing-programs.md#13-finding-the-line-that-crashed)).

`SET HEAP=STRICT` makes every program with checks start in strict mode, without building it again:

```text
C:\W>SET HEAP=STRICT
C:\W>IMAGE STRANGE.PNG OUT.BMP
```

**What strict mode does not see:**

- Something written *before* a block. The marks in front of it show that later, as in `HEAP_MARKED`.
- An overrun that stays inside of the block, for instance from one member of a struct into the next. That is what the index checks are for.
- A pointer that is far off and hits other memory of the program.
- Anything in further blocks, when there are 999 strict ones or they take half of the free memory. Those are marked instead.

**What marks do not see:** reading behind a block, and writing that jumps over the marks. Every word in front of a block is part of a seal, so a damaged head is not taken for a good one, except by a rare chance. This is a guard against mistakes, not against somebody who wants to fool it.

Threads may use all of it at the same time.

## `string.h`

Strings end with a 0 tryte. Lengths are in trytes.

| Group | Functions |
|---|---|
| Memory | `memcpy(to, from, count)`, `memmove` (overlap allowed), `memset(to, value, count)`, `memcmp(a, b, count)`, `memchr(s, value, count)` |
| Length, copy | `int strlen(s)`, `strcpy(to, from)`, `strncpy(to, from, count)`, `strlcpy(to, from, size)` (always terminated; `size` counts the 0), `strlcat(to, from, size)`, `strcat(to, from)`, `strncat(to, from, count)`, `char *strdup(s)` (with `malloc`) |
| Compare | `strcmp(a, b)`, `strncmp(a, b, count)`, `stricmp(a, b)`, `strnicmp(a, b, count)` (ignore case) |
| Search | `strchr(s, c)`, `strrchr(s, c)`, `strstr(s, find)`, `stristr(s, find)` (ignores case), `strspn(s, set)`, `strcspn(s, set)`, `strpbrk(s, set)`, `strtok(s, separators)` |
| Case | `strupr(s)`, `strlwr(s)` (change in place) |
| Patterns | `int strlike(s, pattern)`: 1 when all of `s` fits. `?` is one character, `*` any number of them, `#` a digit, `[a-z_]` one of these, `[!a-z]` none of these. `[*]` is a star itself |
| Change | `strtrim(s)` takes blanks, tabs and line ends off both ends, in place. `int strreplace(to, from, old, new, size)` puts `new` for every `old`; it returns the whole length, so `size` or more means that something was cut off |
| Errors | `char *strerror(int error)` text for a negative system call result (see the table in [system-calls.md](system-calls.md)) |

### What they cost

On 2027-01-01 the functions that programs use most were written in assembly (`os/lib/strings.asm`), `fgets` and `printf` got shorter ways, and `memcpy` and `memset` lost two divisions, which cost 40 cycles even for a copy of three characters. Cycles for each character of a text of 200, the call included, at two wait states:

| Function | Before | Now |
|---|---|---|
| `strchr`, `memchr` | 9.5, 11.6 | 7.4, 6.6 |
| `memcmp`, `strncmp` | 14.2, 17.2 | 5.3, 8.9 |
| `stricmp`, equal; the same letters in the other case | 25.1; 136.9 | 9.9; 26.1 |
| `strcspn` with one character | 48.9 | 13.1 |
| `fgets`, a line of a file, with the reading from the disk | 52.1 | 28.2 |
| `printf`, one line of a directory, as a whole | 5,600 | 3,300 |

`printf` does `%d` and `%s`, with `-`, `0`, a width and for a text its most characters, in one place. Everything else goes a longer way. One more `%d` costs 260 cycles in the short way and 790 in the long one.

### Large blocks

The five memory functions have the kernel use the block mover U19 (system calls 74 and 75) when that is faster. You notice nothing but the time. Cycles under TernDOS with two wait states, the best of several calls. `memcpy` and `memset` were measured again on 2026-12-31, when the chip no longer emptied the caches; the others on 2026-12-25:

| Call | Trytes | Loop | Now |
|---|---|---|---|
| `memcpy` | 729 | 2,054 | 2,054 |
| | 1,458 | 5,306 | 5,306 (the chip: 5,757) |
| | 1,944 | 7,157 | 6,905 |
| | 4,374 | 15,887 | 13,118 |
| | 13,122 | 49,682 | 34,228 |
| `memcpy`, blocks 19,683 apart | 243 | 8,190 | 3,264 |
| | 2,187 | 75,698 | 8,032 |
| `memset` | 729 | 1,315 | 1,315 (the chip: 3,013) |
| | 6,561 | 10,796 | 10,796 (the chip: 11,373) |
| | 13,122 | 21,503 | 20,419 |
| `memcmp`, equal blocks | 9 / 81 | 169 / 1,105 | 177 / 1,115 |
| | 729 | 10,470 | 4,280 |
| | 13,122 | 193,606 | 34,518 |
| `memchr`, not there | 9 / 81 | 144 / 864 | 157 / 951 |
| | 13,122 | 143,118 | 20,790 |

The limits:

| Function | Goes to the kernel |
|---|---|
| `memcpy`, `memmove` | from 1,944 trytes (2,916 until 2026-12-31), wherever the blocks lie. Until 2026-12-26 there was a second limit for blocks whose pages shared an entry of the page guard ([kernel.md](kernel.md#block-moves)) |
| `memset` | from 9,477 trytes (19,683 until 2026-12-31). The loop is nearly as fast as the chip |
| `memcmp`, `memchr` | from 243 trytes, but the first 81 are looked at by the loop: most differences come early, and then no call is needed |

On the bare machine and in the kernel nobody could answer a system call. The functions look at the mode of the processor first, and in kernel mode the loop does all the work. It also does when the kernel refuses, so a wrong pointer ends the program in the same way as always. A program that uses only `memcpy` is 72 trytes larger than before; HELLO, whose `printf` needs `memchr` as well, 209.

## `ctype.h`

All take an `int`. They know ASCII; `toupper` and `tolower` also know the case of Latin-1, Greek and Cyrillic letters, and `isupper`, `islower` and (for characters above 127) `isalpha` follow them. `isdigit`, `isxdigit`, `isalpha`, `isalnum`, `isupper`, `islower`, `isspace`, `isprint`, `ispunct`, `iscntrl` return non-zero for true (not necessarily 1); `toupper`, `tolower` return the converted character.

## `time.h`

The year-2038 problem comes a lot earlier here: 18 trits count only 193 million seconds, about six years. So `time()` counts from the start of 2026.

| Function | Description |
|---|---|
| `int time(int *result)` | seconds since 2026-01-01 00:00; also stored in `*result` if not NULL. Valid from late 2019 to early 2032 |
| `int clock(void)` | milliseconds since the machine was switched on (`CLOCKS_PER_SEC` is 1000) |
| `struct tm *localtime(const int *when)` | fills a static `struct tm` (`tm_sec tm_min tm_hour tm_mday tm_mon tm_year tm_wday tm_yday`; `tm_year` is years since 1900, `tm_mon` 0..11, `tm_wday` 0 = Sunday) |
| `int mktime(struct tm *when)` | the opposite. Outside 2019-11-11 23:35:56 to 2032-02-21 00:24:04 it returns -1, sets `errno` to `E_INVALID` and leaves `*when` alone |
| `char *asctime(const struct tm *when)` | `"Sun Mar 01 12:30:45 2026\n"` |
| `int strftime(char *to, int size, const char *format, const struct tm *when)` | formats `%Y %m %d %H %M %S %a %b %j %%`; other letters are not supported |

`time_t` and `clock_t` are `int`. A verified example: `strftime(buf, 80, "%Y-%m-%d %H:%M:%S %a %b", t)` gave `2026-12-24 02:11:50 Thu Dec`.

## The small headers

| Header | Contents |
|---|---|
| `limits.h` | `TRIT_MIN` -1, `TRIT_MAX` 1, `CHAR_TRIT` 9, `CHAR_MIN` -9841, `CHAR_MAX` 9841, `INT_TRIT` 18, `INT_MIN` -193710244, `INT_MAX` 193710244 |
| `float.h` | `FLT_RADIX` 3, `FLT_MANT_DIG` 14, `FLT_DIG` 6, `FLT_MAX` 1.8236494e19, `FLT_MIN` 4.1126342e-20, `FLT_EPSILON` 6.2722547e-7, `FLT_MAX_EXP` 40, `FLT_MIN_EXP` -40, and the same as `DBL_` |
| `stddef.h` | `NULL`, `size_t` (`int`), `ptrdiff_t` (`int`), `offsetof(type, member)` |
| `stdarg.h` | `va_list`, `va_start`, `va_arg`, `va_end` are built into the compiler; the header is empty |
| `setjmp.h` | `jmp_buf` (5 words: X, Y, FP, SP, return address), `int setjmp(jmp_buf)`, `void longjmp(jmp_buf, int value)` |
| `errno.h` | `extern int errno`, which holds the last error a library function met, one of the `E_` codes (negative). Failing functions set it; the library does not set it back to 0 |
| `assert.h` | `assert(condition)`; a false condition prints `file(line): assertion failed: text` on `stderr` and ends the program with code 3. Define `NDEBUG` before the include to drop the checks |

## `math.h`

Angles are in radians. The results are right to the last trit or two of the 14, those of `pow` to about five decimal digits. Constants: `PI` (also `M_PI`), `M_E`.

| Function | Description |
|---|---|
| `float fabs(float x)` | |
| `float floor(float x)`, `ceil`, `round`, `trunc` | down, up, nearest, toward zero |
| `float fmod(float x, float y)` | what is left of a division, exact, with the sign of `x`; 0 when `y` is 0 |
| `float sqrt(float x)` | Newton's method, three rounds; 0 for a negative number |
| `float cbrt(float x)` | the cube root, of negative numbers too; exact for cubes of whole numbers |
| `float exp(float x)`, `log`, `log10`, `log2`, `log3` | natural logarithm and those to base 10, 2 and 3; the log of 0 is `-FLT_MAX`, of a negative number 0. `log2` and `log3` are exact for powers of 2 and 3 |
| `float pow(float x, float y)` | multiplies for whole `y` below 1000, so that `pow(2, 10)` is exactly 1024; a negative `x` with a fraction in `y` gives 0 |
| `float sin(float x)`, `cos`, `tan` | up to ±100,000; farther out a float says nothing about the angle, and `sin` and `cos` give 0 |
| `float asin(float x)`, `acos`, `atan`, `atan2(float y, float x)` | |
| `int math_chip(int use)` | 0: `+ - * /` leave the [math chip](../hardware/math-chip.md) alone. 1: they use it when there is one, as they do from the start. Returns 1 when they use it now. The results are the same; `FLOATS /T` shows the times |

A program that uses no float gets none of this: `printf` links its part for `%f` only when a `float` is given to a function with `...` parameters.

## `matrix.h`

Tables of real numbers. A matrix is an array of `float`, one row behind the other: the number in row r and column c, both from 0, is `a[r * cols + c]`. `mat_mul(to, a, b, rows, inner, cols)`, `mat_turn` (rows become columns), `mat_unit`, `mat_dot`, `mat_det`; `mat_solve(a, right, size, cols)` finds x with a · x = right, puts it into `right` and uses up `a`; `mat_invert(to, a, size)`. The last two answer 0 when there is no single answer. Before each division the largest number of the column goes to the top, which keeps the errors small.

## `expr.h`

```c
int expression(const char **text, char **error, int (*lookup)(const char *name, int *value));
```

Evaluates an expression such as `"(3 + 0t1T0) * 2"` and moves `*text` behind what it read. On a mistake `*error` points at a short explanation. `lookup` (may be NULL) gives names a value: it stores it and returns 1 when it knows the name. `CALC`, `DEBUG` and `SET /A` all use it; the operators are those of `CALC` in [shell.md](shell.md).

## `net.h`

Streams over the network, and who is there. The rules of a stream are in [network.md](../hardware/network.md), with an example.

| Function | What it does |
|---|---|
| `int net_plugged(void)` | the own station number, or 0 after printing that there is no cable |
| `int net_find(const char *who)` | `"2"` or `"ANNA"`: the station number. `E_NOTFOUND`, `E_FAILED` without a cable |
| `int net_look(struct netstation *found, int milliseconds)` | asks who is there; returns how many answered in that time |
| `int stream_open(struct stream *s, int station, int port)` | calls a server: 0, `E_FAILED` no answer, `E_NOTFOUND` no program has the port, `E_DENIED` busy |
| `int stream_accept(struct stream *s, int handle, int milliseconds)` | waits for a call at a port from `dos_netopen`: 1, or 0 when nobody came |
| `int stream_write(struct stream *s, const void *from, int count)`, `stream_puts` | the count, or an error. Up to three blocks may still be under way; the later calls look after them, and an error can come from an earlier write |
| `int stream_flush(struct stream *s)` | waits until the other side has everything: 0, or an error |
| `int stream_read(struct stream *s, void *to, int most)` | waits for at least one tryte; 0 when the other side has ended |
| `int stream_write_bytes(struct stream *s, const void *from, int count)`, `int stream_read_bytes(struct stream *s, void *to, int most)` | the same for files and messages of bytes: 7 bytes travel in 4 trytes. That is for slow wires. Over the network of the machine use `stream_write`: it is faster, and packs small characters by itself. Other trytes arrive too, but save nothing. Both sides must use them for the same part of the conversation; what the other side cannot have written gives `E_DAMAGED` |
| `int stream_gets(struct stream *s, char *line, int size)` | one line without its end: 1, or 0 when there is none |
| `int stream_end(struct stream *s)` | waits until the other side has everything; nothing more to write, reading goes on |
| `void stream_abort(struct stream *s)` | breaks off: the other side gets an error instead of an end |
| `void stream_close(struct stream *s)` | the end |

## `inet.h`

TCP/IP: addresses, names, datagrams (UDP), connections (TCP), and files over a connection. A chapter of the book explains it from the beginning, with programs: [internet.md](../book/3-programming/internet.md). Errors are negative numbers; `inet_error(error)` has words for them. A function that waits takes milliseconds, and -1 is for ever unless it says otherwise.

| Function | What it does |
|---|---|
| `int inet_address(const char *text, char *ip)`, `char *inet_text(const char *ip, char *text)` | `"10.18.0.2"` to four trytes: 1, or 0 when it is no address; and back (`text` has room for 16) |
| `int inet_own(char *ip)` | our address: 1, or 0 and 127.0.0.1 without a cable |
| `int inet_plugged(const char *ip)` | 1, or 0 after printing that there is no cable and `ip` needs one |
| `int inet_resolve(const char *name, char *ip)` | an address, `LOCALHOST`, a station by number or name, or a name with a point, which the gateway looks up: 0, `INET_NONAME`, `INET_PROHIBITED`, `INET_TIMEOUT` (after 7 seconds) |
| `int (*inet_break)(void)` | a function of the program, or NULL. It is asked about ten times a second while `inet_ask`, `inet_resolve` (for a name with a point) or a `tcp_` function waits; when it returns 1, that function ends with `E_INTR`, and the connection is broken. So a program can stop at Esc |
| `int inet_echo(int handle, const char *ip, int number, int ttl, int milliseconds, struct inetmsg *m)` | what `PING` and `TRACERT` do: the time in milliseconds, or an error. The handle is from `dos_inetopen(INET_ICMP, 0, NULL, 0)` |
| `int udp_open(int port)`, `void udp_close(int handle)` | a port, 0 for any |
| `int udp_send(int handle, const char *ip, int port, const void *data, int count)` | one datagram of at most `INET_BLOCK` (548) bytes |
| `int udp_receive(int handle, char *ip, int *port, void *to, int most, int milliseconds)` | how many bytes. An error may be about an earlier `udp_send`; then `ip` and `port` say where that went |
| `int tcp_connect(struct tcp *t, const char *ip, int port, int milliseconds)` | 0, `INET_REFUSED`, `INET_TIMEOUT`, `INET_UNREACHABLE`. For an address behind the gateway `INET_SHUT` instead of `INET_REFUSED`: the gateway does not allow it, or nobody answers there. It sends the same reset for both |
| `int tcp_listen(int port)`, `int tcp_accept(int listener, struct tcp *t, int milliseconds)` | a server: a handle for `dos_close`; 1 when somebody has come, 0 when the time is over |
| `int tcp_read(struct tcp *t, void *to, int most)` | waits for at least one byte; 0 when the other side has ended |
| `int tcp_write(struct tcp *t, const void *from, int count)`, `tcp_puts` | the count, or an error. All has been sent when it returns, not yet confirmed |
| `int tcp_gets(struct tcp *t, char *line, int size)` | a line without its `\r\n`: 1, or 0 when there is none |
| `int tcp_wait(struct tcp *t, int milliseconds)` | 1 as soon as `tcp_read` would not have to wait |
| `int tcp_flush(struct tcp *t)` | waits until everything written is confirmed |
| `int tcp_end(struct tcp *t)`, `int tcp_close(struct tcp *t)`, `void tcp_abort(struct tcp *t)` | nothing more to write (reading goes on); the end in order, 0 when all has arrived there; breaking off |
| `int inet_kind(const char *name)` | `INET_TEXT` or `INET_BYTES`, by the ending of the name |
| `int inet_measure(FILE *f, int how)`, `int tcp_put(struct tcp *t, FILE *f, int how)`, `int tcp_take(struct tcp *t, FILE *f, int how)` | a file over a connection: how many bytes it would be, sending it, receiving one. `how`: `INET_BYTES`, `INET_TEXT` (UTF-8), `INET_LINES` (UTF-8, lines end with `\r\n`) |

- `t->patience` is how long `tcp_read` and `tcp_write` wait, 60,000 at first. A read that has waited too long gives `INET_TIMEOUT` and may be tried again. After any other error the connection is broken for good.
- **The connection works only while the program is inside one of these functions.** A program that calculates for a minute confirms nothing and repeats nothing in that time. Call `tcp_wait(t, 0)` now and then.
- A `struct tcp` has 9,248 trytes. Make it static, or take it from `malloc()`.
- Two threads must not use the same `struct tcp` at the same time.

## `pins.h`

The pins and counters of the header J10. A pin is a number: `PIN_A(0)` to `PIN_A(8)`, `PIN_B(0)` to `PIN_B(8)`. Levels are -1, 0 and 1, errors are `E_INVALID` and `E_DENIED`. The samples `LIGHTS.C` and `PULSE.C` use it.

| Function | What it does |
|---|---|
| `int pin_output(int pin)`, `pin_input` | which way the pin works; it belongs to this program from now on |
| `int pin_write(int pin, int level)` | the level of an output |
| `int pin_read(int pin)` | the level on the pin, 0 when nothing is connected |
| `int pin_wait(int pin, int milliseconds)` | sleeps until the pin changes: 1, or 0 when the time is over |
| `pins_mode`, `pins_write`, `pins_read`, `pins_wait` | the same for many pins at once: a word with one trit for each, `PIN_TRIT(pin)` is the trit of one ([system-calls.md](system-calls.md#pins-and-counters)) |
| `counter_start`, `counter_stop`, `counter_read`, `counter_wait` | the counters -1, 0 and 1. Their pin is + while more than `compare` is left, then - |
| `int cycles_in(int microseconds)` | how many cycles that is at the present speed, for the period of a counter |

## `watch.h`

Who touches this memory, and where does the time go? The functions ask the bus watcher U26 ([watch-chip.md](../hardware/watch-chip.md)). It belongs to one program at a time. The sample `CULPRIT.C` finds the thread that writes behind the end of a table.

| Function | What it does |
|---|---|
| `int watch_place(int place, const void *address, int trytes, int kind)` | watches this memory; place -1, 0 or 1; `WATCH_READS`, `WATCH_WRITES` or `WATCH_BOTH`. 0 trytes: no longer |
| `int watch_wait(struct touch *t, int milliseconds)` | sleeps until something touches a place: 1, or 0 when the time is over. `t->address`, `place`, `direction` (1 read, -1 written), `by_chip`, `pid`, `thread`, `code`, `more` |
| `int bus_start(void)`, `int bus_stop(void)` | all counters begin at 0; they stand still |
| `int bus_count(int which)` | `BUS_INSTRUCTIONS`, `BUS_FETCHES`, `BUS_READS`, `BUS_WRITES`, `BUS_HITS`, `BUS_PORTS`, `BUS_WAITS`, `BUS_ASLEEP`, `BUS_LENT` |

A load that the data cache answers does not go over the bus and is not seen. All writes are.

## `bios.h`

The services of the ROM, for programs in `C:\BOOT` that run without TernDOS: text, keys, sectors, time and sound. All are on the page about the [BIOS](bios.md#the-services). Under TernDOS they do not work.

## `dos.h`

Every system call as a function (`dos_open`, `dos_read`, ... described in [system-calls.md](system-calls.md)) and the helpers for starting programs, paths and wildcards. A short example that ran: the program `CALLS` printed

```
date 2026-12-24 2:0:19 weekday 4
open handle 3
read 20
seek end 2001
read at end 0
open missing -2
```

for `dos_gettime`, `dos_open("C:\README.TXT")`, `dos_read(h, buf, 20)`, `dos_seek(h, 0, SEEK_END)`, a read at the end, and the opening of a file that does not exist.

`dos_form(handle)` tells what drive H takes an open file for, and `dos_opencopy(path, mode, from)` opens the target of a copy, so that bytes stay bytes ([file-system.md](file-system.md#forms-of-files-on-drive-h)).

Another, `CAPTURE.C`, starts `CALC` with its output going into a pipe and reads it with `stdio`:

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

## `thread.h`

Several threads in one program. They share all variables, open files and the current directory; each has its own stack and its own `errno`. How it works is in [kernel.md](kernel.md#threads), a first example in [writing-programs.md](writing-programs.md#threads).

| Function | What it does |
|---|---|
| `int thread_start(int (*function)(void *), void *argument)` | starts a thread that runs `function(argument)`; returns its number, or an `E_` error (`E_NOMEM`: the table or the memory is full) |
| `int thread_start_with(function, argument, int stack)` | the same with a stack of this many trytes instead of `THREAD_STACK` (2187). Use it for deep recursion or large local arrays |
| `int thread_join(int thread)` | waits until the thread ends and returns its result. That can be had only once |
| `void thread_exit(int code)` | ends this thread, as `return` from its function does. In `main` it waits for the others and then ends the program |
| `int thread_self(void)`, `int thread_yield(void)` | the own number; gives up the rest of the time slice |
| `int thread_info(int index, struct threadinfo *info)` | looks at all threads of all programs; `PS` uses it. 0 behind the last one, 2 when all threads of that program wait for each other for ever, else 1 |
| `mutex_lock`, `mutex_unlock`, `mutex_trylock` (`mutex_t *`) | one at a time. Only the thread that locked it can unlock it, for others that is `E_DENIED`. `mutex_lock` returns 0, or 1 when the thread that had it ended without unlocking: you have it now, but what it guards may be half changed. `mutex_trylock` never waits: 1 (or 2 in that case) when it got the mutex, 0 when not |
| `sem_wait`, `sem_post` (`sem_t *`) | a number of free places: `sem_t seats = { 3 };` |
| `cond_wait(cond_t *, mutex_t *)`, `cond_signal`, `cond_broadcast` (`cond_t *`) | wait until another thread has changed something. Always in a loop: `while (count == 0) cond_wait(&changed, &m);`. `cond_wait` returns what `mutex_lock` returns |
| `int mutex_open(const char *name, int how)` | a mutex that programs share by name; returns a handle. `how` is 0, or `MUTEX_STAYS` when it should stay locked after the program that has it has ended |
| `mutex_take(handle, ms)`, `mutex_give(handle)` | `mutex_take` waits at most `ms` milliseconds (-1: for ever): 1 you have it, 2 you have it but the program before ended without giving it back, 0 not in time |
| `int mutex_info(int index, struct mutexinfo *info)` | looks at all of them; the command `MUTEX` uses it. 0 behind the last one |

Only one copy of a program at a time, or one writer at a time to a common file:

```c
int turn = mutex_open("scores", 0);            /* the same name in every program */
if (mutex_take(turn, 5000) > 0) {
    append_score();
    mutex_give(turn);
}
```

A program that ends gives it back by itself, also when it crashes. See [kernel.md](kernel.md#mutexes-with-a-name) for the exception.

A mutex, a semaphore and a condition need no preparation: all zeros is a free mutex, a semaphore with 0 places, a condition for which nobody waits.

**The end of `main` is the end of all threads.** The same is true of `exit()` and of a crash in any of them. Call `thread_join` first if the work should be finished.

**What is safe.** `malloc` and its relatives and everything in `stdio.h` lock for themselves: two threads that print at the same time get whole `printf` texts, not mixed letters. Programs that never start a thread do not contain any of that code and pay a few cycles per call at most.

| Not safe without a mutex of your own | Why |
|---|---|
| `strtok`, `localtime`, `asctime`, `getenv` with `setenv` | they keep their result in a variable of the library |
| `rand` | two threads may get the same number; nothing worse |
| `conio.h`, `graph.h` | one screen. Writing single cells is harmless, but windows, the cursor and drawing state belong to all threads. The keyboard should be read by one thread |
| `setjmp` and `longjmp` | only within one thread |

A shared variable that another thread changes should be `volatile`, or be read only between `mutex_lock` and `mutex_unlock`. Otherwise the compiler may keep it in a register.

Measured costs: lock and unlock 133<!--=kernel.lock--> cycles while nobody waits; start and join about 14,000 cycles; `malloc` and `free` together about 500 cycles once there are threads, about 100 before.

## `tools.h`

What the small programs of the prompt share (`GREP`, `XCOPY`, `HEAD`, ...). It is not standard C.

| Function | Description |
|---|---|
| `int tool_switches(int argc, char **argv, const char *known, const char *program)` | takes words such as `/I`, `/I/N`, and with `#` or `+` in `known` also `/20` and `/+20`, out of `argv`, where they become `NULL`. An unknown one gives a message and -1 |
| `int tool_has(int letter)`, `int tool_number` | was the switch there, and the number of `/20` or `/+20` |
| `char *tool_line(FILE *f, int *length)` | a whole line of any length, good until the next call; `NULL` at the end |
| `int tool_copy(const char *from, const char *to)` | copies a file; an old `to` stays when that fails |
| `int tool_equal(const char *a, const char *b)` | 1 when two files have the same content |
| `int tool_walk(const char *pattern, int deep, int (*visit)(const char *path, struct dirent *entry))` | calls a function for every file that matches, with `deep` in all directories below. `deep` = `WALK_FOLDERS` calls it for those directories, too |
| `int tool_sparename(const char *to, char *spare)` | a free name beside `to`, for a file that takes its place with `dos_replace` when it is complete |
| `void tool_helpwindow(const char *name)` | shows the help page in a window until a key comes, for full-screen programs |
| `tool_error`, `tool_isfolder`, `tool_sameplace`, `tool_inside` | a message with the reason; questions about entries and paths |

## `conio.h`

The text screen for full-screen programs. A cell of the 80 × 25 text page is one word: the character plus 19,683 times the attribute; `conio` writes cells straight into the page, which is much faster than `printf`. Columns and rows count from 0. Call `con_open()` first and `con_close()` before the program ends.

| Function | Description |
|---|---|
| `int con_open(void)` | flushes `stdout`, fills `struct coninfo con` (`cols`, `rows`, `page`, `attr`, `col`, `row`, `console`) and reads the mouse once; returns 0 |
| `void con_close(void)` | sets grey on black, the cursor to an underline, and clears the screen |
| `int *con_cell(int col, int row)` | the address of a cell |
| `void con_put(int col, int row, int c, int attr)` | one character |
| `int con_text(int col, int row, const char *text, int attr)` | a string; returns the next column |
| `void con_field(int col, int row, int width, const char *text, int attr)` | a string cut or padded to the width |
| `int con_printf(int col, int row, int attr, const char *format, ...)` | formatted text at a place |
| `void con_fill(int col, int row, int width, int height, int c, int attr)` | a rectangle of one character |
| `void con_paint(int col, int row, int width, int height, int attr)` | changes only the colours |
| `void con_box(int col, int row, int width, int height, int kind, int attr)` | a frame: `BOX_NONE` 0, `BOX_SINGLE` 1, `BOX_DOUBLE` 2, `BOX_ROUND` 3, `BOX_HEAVY` 4 |
| `void con_scroll(int col, int row, int width, int height, int lines)` | scrolls a rectangle; positive moves the text up |
| `struct window *con_window(int col, int row, int width, int height, int kind, int attr, const char *title)` | draws a framed window with a title and **remembers what it covers** |
| `void con_endwindow(struct window *w)` | puts the covered cells back |
| `void con_cursor(int col, int row, int shape)` | places the cursor; `CURSOR_HIDDEN` -1, `CURSOR_LINE` 0, `CURSOR_BLOCK` 1 |
| `int con_key(void)` | waits for a key and returns the key event (see `sys.h`) |
| `int con_getch(void)` | waits; only the character, 0 for keys without one |
| `int con_keyready(void)` | 1 if `con_key` would not wait |
| `int con_mouse(struct mouse *m)` | 1 when the mouse changed since the last call, with the new state in `*m` |
| `int con_ask(int col, int row, int width, char *text, int size, int attr)` | edits a line in place: 1 for Enter, 0 for Esc |

The old DOS names are macros: `getch()`, `kbhit()`, `clrscr()`, `gotoxy(x, y)`, `textattr(a)`. `dos_clear`, `dos_gotoxy` and `dos_setcolor` are declared here too.

Example (`SCREEN.C`): a blue screen, a window with a counter. It counts keys until Esc.

```c
#include <stdio.h>
#include <conio.h>
#include <dos.h>

int main(void)
{
    struct window *w;
    int key;
    int n = 0;

    con_open();
    con_cursor(0, 0, CURSOR_HIDDEN);
    con_fill(0, 0, con.cols, con.rows, ' ', ATTR(WHITE, DARKBLUE));
    con_text(2, 1, "Press a key. Esc ends.", ATTR(YELLOW, DARKBLUE));
    w = con_window(20, 6, 40, 9, BOX_DOUBLE, ATTR(BLACK, CREAM), "Counter");
    for (;;) {
        con_printf(24, 9, ATTR(BLACK, CREAM), "keys so far: %-5d", n);
        key = con_key();
        if (KEY_CODE(key) == KEY_ESC) {
            break;
        }
        n++;
        con_printf(24, 11, ATTR(BLACK, CREAM), "last: code %-4d char %-4d", KEY_CODE(key), KEY_CHAR(key));
    }
    con_endwindow(w);
    con_close();
    printf("You pressed %d keys.\n", n);
    return 0;
}
```

The text screen after typing `a`, Enter, `b`, Enter (four keys), printed by `tern run`:

```
  Press a key. Esc ends.




                    ╔═ Counter ════════════════════════════╗
                    ║                                      ║
                    ║                                      ║
                    ║   keys so far: 4                     ║
                    ║                                      ║
                    ║   last: code 13   char 13            ║
                    ║                                      ║
                    ║                                      ║
                    ╚══════════════════════════════════════╝
```

(The blue background is not visible in text output; the rows above and below are blank.) A mouse program calls `con_mouse(&m)` in a loop until `con_keyready()` and prints `m.col`, `m.row`, `m.buttons` and `m.wheel` when it returns 1 (the program `MOUSE.C` written for this page does that). It compiles; it was not run, since the headless runner has no mouse.

## `graph.h`

Graphics mode: one picture of **243 × 162 pixels** (`GR_WIDTH`, `GR_HEIGHT`), **one tryte per pixel**. A pixel holds red, green and blue with three trits each, so each channel has 27 levels from -13 (off) over 0 (half) to 13 (full): `GR_RGB(r, g, b)` = `729r + 27g + b`. Colours: `GR_BLACK` -9841, `GR_GREY` 0, `GR_WHITE` 9841, `GR_RED`, `GR_GREEN`, `GR_BLUE`, `GR_YELLOW`, `GR_CYAN`, `GR_PINK`, `GR_ORANGE`. The built-in font is 5 × 7 pixels in a 6 × 8 cell (`GR_CELLW`, `GR_CELLH`); it has ASCII 32 .. 126 and draws `?` for anything else.

| Function | Description |
|---|---|
| `int gr_open(void)` | switches to graphics and clears to black. Returns a negative number on failure. The kernel puts the console back in text mode if a program forgets `gr_close` |
| `void gr_close(void)` | back to text |
| `void gr_clear(int color)` | |
| `char *gr_address(int x, int y)` | the address of a pixel for fast loops; rows are 243 trytes apart, in fine graphics 216 |
| `void gr_pixel(int x, int y, int color)`, `int gr_get(int x, int y)` | one pixel |
| `void gr_line(int x1, int y1, int x2, int y2, int color)` | |
| `void gr_hline(int x, int y, int width, int color)`, `void gr_vline(int x, int y, int height, int color)` | |
| `void gr_box(int x, int y, int width, int height, int color)`, `void gr_fill(...)` | outline, filled |
| `void gr_circle(int cx, int cy, int radius, int color)`, `void gr_disc(...)` | outline, filled |
| `void gr_char(int x, int y, int c, int color)` | one character |
| `int gr_text(int x, int y, const char *text, int color)` | a string; returns the next x |
| `int gr_hue(int step)` | a colour of the rainbow for `step` 0..161, wrapping around |
| `int gr_double(int on)` | 1: from now on all functions, `gr_get` and `gr_address` too, work in a second picture that is not on the screen. Returns 1, or 0 when there is none: in fine graphics, or while another screen shows graphics; then everything goes on with one picture. 0: back to one, with what is on the screen. `gr_open` also ends it |
| `void gr_show(void)` | shows what was drawn, from the start of the next frame on, and sleeps until then. Afterwards you draw in the other picture, which holds the one **from before**: draw everything anew, and ask `gr_address` again. With one picture it is `gr_waitframe` |
| `void gr_waitframe(void)` | waits until the screen has been drawn once more (60 frames per second) |
| `void gr_clip(int x, int y, int width, int height)`, `void gr_noclip(void)` | from now on drawing changes only this part of the picture; everything again. `gr_clear` and `gr_get` do not look at it |
| `void gr_copy(int x, int y, int width, int height, int to_x, int to_y)` | copies a part of the picture to another place, also over itself |
| `int gr_size(int width, int height)` | how many trytes `gr_save` needs |
| `void gr_save(int x, int y, int width, int height, char *to)`, `void gr_draw(..., const char *from)` | a part of the picture to ordinary memory, and back or elsewhere |
| `void gr_makemask(int *mask, const char *bits, int width, int height)` | makes a mask for `gr_stamp`: `bits` has one trit per pixel, the leftmost lowest, and `(width + 8) / 9` trytes per row; `mask` needs `(width + 5) / 6 * height` words |
| `void gr_stamp(int x, int y, int width, int height, const int *mask, int color, int back)` | one colour through a mask; `back` is the colour between, or `GR_NONE` |
| `void gr_sprite(int x, int y, int width, int height, const char *bits, int plus, int zero, int minus)` | a picture of three colours, one trit for each pixel, `bits` as for `gr_makemask`. A colour may be `GR_NONE`: such pixels leave what is there. With `GR_WHITE, GR_NONE, GR_BLACK` a figure has light, dark and transparent parts, and nine pixels fit into a tryte. Binary computers need two bits for that, and one of the four values is left over |
| `int gr_print(int x, int y, const char *text, int color, int back, const struct gr_font *font)` | a string with a background or `GR_NONE`, in the font given or, with `NULL`, the built-in one; returns the next x |
| `int gr_textwidth(const char *text, const struct gr_font *font)` | its width in pixels |
| `void gr_palette(int color, int value)` | in **text** mode and fine graphics: gives the colour -13..13 a new 9-trit value |

### What drawing costs

The loops are written in assembly (`os/lib/draw.asm`), because a compiler cannot keep the ten values of a line in eight registers. Measured on 2027-01-01 in normal graphics at 5 MHz, in cycles, with the C version of the day before beside it:

| What | In C | Now | For each pixel |
|---|---|---|---|
| `gr_line`, 150 pixels | 21,500 | 3,000 | 20 |
| `gr_vline`, 150 pixels | 16,000 | 2,200 | 15 |
| `gr_circle`, radius 60 | 41,000 | 3,800 | 11 |
| `gr_text`, 25 letters | 59,600 | 9,200 | 370 for a letter |
| `gr_sprite`, 18 x 18 | 12,800 | 6,300 | 20 |
| `gr_fill`, 150 x 150 | 61,000 | 37,000 | 1.6 |
| `gr_copy`, the whole picture 8 rows up or down | 162,000 | 94,000 | 2.5 |

Large rectangles go to the block mover of the board. `gr_pixel` has stayed in C: it costs about 55 cycles, and most of them are the call and the four comparisons with the edges. Whoever draws thousands of single pixels takes `gr_address()` and writes there.

The loops get their work in one common place, so only **one thread of a program** may draw at a time. With several, put a mutex around the calls.

### Fine graphics

`int gr_openfine(void)` opens a picture of **648 × 486 square pixels** instead, with **27 colours** (-13 to 13, the same as for text; `gr_palette` changes them). `GR_PEN(r, g, b)` makes one from three parts that are -1, 0 or 1. All functions above work in it. `gr_width` and `gr_height` always say how large the open picture is; `GR_WIDTH` and `GR_HEIGHT` are the size of the first mode only.

A tryte holds three pixels, the leftmost one in its lowest trits, and a row has 216 trytes. The loops for rectangles and letters (`os/lib/fine.asm`; lines, circles and sprites are in `os/lib/draw.asm`) therefore work on whole words of six pixels, and their speed depends little on where a rectangle begins. Measured at 5 MHz, in milliseconds:

| What | ms | What | ms |
|---|---|---|---|
| `gr_clear` | 30 | `gr_print`, 1,000 letters in 10 lines | 45 to 74 |
| `gr_fill` 300 × 200 | 9 | the same with a background | 87 |
| `gr_copy` 300 × 200, up or down | 15 to 28 | `gr_save` or `gr_draw`, 120 × 200 | 17 |
| `gr_copy` 300 × 200, to the left | 28 | the same, 12 × 18 (a mouse pointer) | 1 |
| `gr_copy` 300 × 200, to the right in the same rows | 31 to 56 | `gr_box` 300 × 200 | 3 |
| `gr_copy` of the whole screen 8 rows up | 54 | `gr_line` from corner to corner | 5 |
| `gr_circle`, radius 100 | 4 | `gr_disc`, radius 100 | 25 |

Fastest are text at an x that is a multiple of 3, and copies that move by a multiple of 3 pixels sideways: their whole trytes go to the block mover of the board when the rectangle is large enough, and only the edges to the processor. A `struct gr_font` describes a font of your own: its height, first character and number of characters, one width for all or a table, and the masks of all letters one behind the other, up to 6 pixels wide (`strips` 1; fast) or 12 (`strips` 2). `gr_smallfont()` returns the built-in one.

59,049 trytes of video memory from `GR_SPARE` on are free for the program with the fine picture, for example for things it copies often. Open the picture first: until then the text screens may be using them. A program in graphics mode on another console writes into 39,366 of them.

Example (`PICTURE.C`): a fan of rainbow lines with a disc and text:

```c
#include <stdio.h>
#include <conio.h>
#include <graph.h>

int main(void)
{
    int i;

    if (gr_open() < 0) {
        return 1;
    }
    for (i = 0; i < GR_WIDTH; i++) {
        gr_line(i, 0, GR_WIDTH - 1 - i, GR_HEIGHT - 1, gr_hue(i));
    }
    gr_disc(121, 80, 30, GR_BLACK);
    gr_circle(121, 80, 30, GR_WHITE);
    gr_text(70, 76, "TERN-1", GR_YELLOW);
    con_getch();
    gr_close();
    printf("pixel at 121,80 was drawn\n");
    return 0;
}
```

It ran to the end after a key press and printed `pixel at 121,80 was drawn`; the picture itself is only on the graphics screen, which `tern run` does not print. The sample `FINE` shows fine graphics; `LIFE`, `MANDEL`, `PAINT`, `PASCAL` and `SORTS` are larger programs with the same calls (see [writing-programs.md](writing-programs.md)).

## `gui.h`

Windows with controls, in WIN and at the prompt. A first example is in [writing-programs.md](writing-programs.md#7-programs-with-windows), all limits are in [spec 11](../spec/11-guest-windows.md). Functions return 0 or a number, or a negative error.

| Function | Description |
|---|---|
| `int gui_start(void)`, `void gui_end(void)` | begin and end. `gui_start` returns `GUI_WIN` or `GUI_TEXT` |
| `int gui_window(const char *title, int cols, int rows)` | opens a window and returns its number. With `cols + GUI_GROWS` the user may change its size |
| `gui_title(window, title)`, `gui_close(window)` | another title; away with it |
| `gui_control(window, id, kind, x, y, cols, rows, text)` | a `GUI_LABEL`, `GUI_BUTTON`, `GUI_CHECK`, `GUI_CHOICE`, `GUI_FIELD`, `GUI_LIST`, `GUI_CANVAS` or `GUI_BAR`. The same `id` again moves it, `cols` 0 takes it away |
| `gui_text(window, id, text)` | the text of a label, button or field |
| `gui_value(window, id, value)` | 1 or 0 of a check box or choice, the row of a list (-1 none), 0 to 100 of a bar |
| `gui_items(window, id, lines)` | the rows of a list, `\n` between them, `\t` between columns |
| `gui_enable(window, id, on)`, `gui_focus(window, id)` | may it be used; give it the keys |
| `gui_menu(window, lines)` | the menus as one text |
| `int gui_message(title, text, buttons)` | a question: `"&Yes\|&No"` returns 0 or 1, Esc the last one |
| `int gui_wait(struct gui_event *e, int milliseconds)` | waits for the next event: 1 there is one, 0 the time is over. -1 waits for ever |
| `int gui_wake(void)` | the only function of gui.h that another thread may call: `gui_wait` returns 0 at once, or the next one does |
| `gui_clear`, `gui_line`, `gui_fill`, `gui_circle`, `gui_draw` | draw in a canvas, in pixels. A negative radius fills the circle. The colour of `gui_draw` can have `+ STYLE_BOLD` and `+ STYLE_UNDERLINE`. A canvas that is the only control with keys also gets Tab |
| `gui_dots(window, id, x, y, count, dots)` | a row of pixels, three in a tryte, as in a `.PIC` file |
| `gui_canvas_size(window, id, &width, &height)` | its size in pixels |
| `int gui_ask(title, text, answer, size)` | asks for a line of text: 1, or 0 after Esc |
| `int gui_file(title, path, pattern, saving)` | the box for choosing a file; `path` has `PATH_MAX` trytes. Two patterns are possible: `"*.PIC;*.BMP"` |
| `char *gui_load(title, path, most, &length)` | a file as text, for `free`; `NULL` after a message to the user |
| `int gui_save(title, path, data, length)` | writes a file; 0 after a message. The old file stays until the new one is complete |
| `gui_copy(text)`, `gui_help(name)` | into the clipboard; the help page `C:\HELP\name.TXT` in a window |

## `image.h`

Pictures: reads PNG (all kinds, also interlaced), GIF (the first picture), BMP (1, 4, 8, 24 and 32 bits) and `.PIC`, changes them, and turns them into the colours of a screen. The heads of the functions are in `image.h`; the most important:

| Function | Description |
|---|---|
| `int image_load(im, path, most, behind)` | reads a file. A picture with more than `most` pixels loses some of them (`im->step`), except a GIF, which is refused. `behind` is the colour behind transparent places. `image_read` is the same with a function of yours that brings the bytes, for example from the network |
| `int image_most(void)`, `const char *image_error(int)` | for how many pixels there is room; the words for a negative result |
| `image_light`, `image_invert`, `image_grey`, `image_blur`, `image_sharpen`, `image_edges` | change light and contrast, turn the colours round, filter |
| `image_turn`, `image_resize`, `image_crop`, `image_fit` | quarter turns and mirrors, another size, a part, the size that fits |
| `image_standard`, `image_paint`, `image_choose`, `image_reduce`, `image_dots` | 27 colours or fewer: the fixed ones, those WIN leaves to programs, or the best for this picture. Mixed not at all, in a pattern of 4 x 4, or by handing the error on to the neighbours |
| `int image_save(im, path)` | `.BMP`, or `.PIC` when the name ends so. PNG and GIF are only read |
| `int image_show(im)` | on the whole screen until a key comes. S changes between 243 x 162 pixels in 19,683 colours and 648 x 486 in 27 |

A pixel is one tryte: red, green and blue with three trits each. So 27 steps for each part are kept of the 256 in most files. That is the price for a picture that is small and quick here.

What the ternary machine makes easier, and what not:

- Each part goes from -13 to 13 with **0 in the middle**. Turning the colours round is `-p` for the whole pixel, one instruction; a sum of differences needs no offset and no case for a sign. The filters for edges and sharpness have negative weights and are written down as they are.
- Cutting off trits **rounds to the nearest** number. The mean of nine pixels is a shift by two trits, already rounded. A mean of nine is as natural here as a mean of four or sixteen on a binary computer.
- `image_blur` works on the three colours of a pixel at once: spread over a word with room between them, they are added and divided together. Binary programs do the same with their words, so this is a good trick, but not a ternary one.
- Reading PNG, GIF and BMP gains nothing. These files are made of bits and bytes, and every byte has to be taken apart with tables or divisions that a binary computer does not need.

Files may come from strangers. Every size, place and length in them is compared with a limit before memory is taken or written; damaged files give an error, or the part that could be read (`im->part`). The sums that PNG has for each part (CRC) are not checked, the one for all pixels (Adler) is.

## `inflate.h`

`int inflate(more, take, with, framed)` unpacks DEFLATE data (RFC 1951), with or without the frame of zlib. `image.h` uses it for PNG. `PACK` does not: its archives have [a format of their own](pack-format.md).

## `csv.h`

Tables as text (`.CSV`), with the usual rules for quotes.

| Function | Description |
|---|---|
| `int csv_read(const char **at, char *to, int size)` | copies the next column, cut to `size` trytes with its 0, and moves `*at` behind it. 1: another one follows in this row, 0: it was the last one, -1: nothing is left |
| `int csv_write(char *to, const char *text)` | writes one column, in quotes when it needs them. It may become twice as long as the text and 3 trytes more. Returns the length |

## `pack.h`, `tcd.h`, `bits.h`, `wide.h`

Other ways to write texts and numbers into trytes. Programs in assembly call them like any C function; the assembler can also store such data with [`.pack`, `.tcd`, `.float` and `bits()`](../toolchain/assembler.md#directives).

| Function | Use |
|---|---|
| `pack(to, text, length, packing, flags)` | Several characters per tryte: `PACK_UPPER` and `PACK_LOWER` 3, `PACK_DIGITS` 4, `PACK_ASCII` 2, `PACK_BYTES` 7 in four trytes, and more. `PACK_REPEAT` counts equal groups, `PACK_SELF` lets the text name its packing |
| `unpack(to, room, from, size, packing, &end)` | The way back. It never reads more than `size` trytes nor writes more than `room` |
| `unpack_part(to, room, from, size, packing, first, count)` | Only `count` characters from number `first` on (0 is the first), and it reads no further than it must |
| `unpack_word(from, size, packing, first)` | Two characters in one word, for a register: the first in the low tryte |
| `tcd(n)`, `tcd_int(c)`, `tcd_add(a, b)` | Ternary-coded decimal: three trits per digit, six digits per word |
| `bits(n)`, `bits_int(b)`, `bits_signed(b, count)` | One bit per trit, 18 in a word. For such words `&`, `\|`, `<<` and `>>` are the binary operators; `bits_xor` and `bits_not` add the other two |
| `int_and`, `int_or`, `int_xor` | Binary logic on ordinary numbers |
| `wide_add`, `wide_sub`, `wide_mul`, `wide_divide`, `wide_compare`, `wide_neg`, `wide_set`, `wide_text`, `wide_read` | Whole numbers of 2 to 8 words. Two words reach to 75,047,317,648,499,560 |

The formats of `pack.h` and `tcd.h` are in [../spec/09-packed-text.md](../spec/09-packed-text.md). `|` in a table of trits is the larger trit, `&` the smaller one, which is why flags for these functions are 1, 3 and 9.

## `binary.h`

Files, numbers and texts of binary computers. Bytes are *loose* here: one, 0 to 255, in each tryte. The functions look at every value they read; what is no byte is an error and is never cut to one. The formats are in [../spec/12-binary.md](../spec/12-binary.md), and [the chapter of the book](../book/3-programming/binary.md) has programs that ran.

| Function | Use |
|---|---|
| `bin_read(&value, bytes, size, how)`, `bin_write(bytes, value, size, how)` | A whole number of 1 to 8 bytes. `how` is a sum of `BIN_SIGNED` and `BIN_BIG`, or 0: no sign, lowest byte first. They return 1, or 0 when it does not fit; then nothing was changed |
| `bin_read_wide(r, words, bytes, size, how)`, `bin_write_wide(bytes, a, words, size, how)` | The same with numbers of `wide.h`, because a word ends at 193,710,244. Two words hold all numbers of 4 bytes, three all of 8 |
| `bin_read_real(&value, bytes, size, how)`, `bin_write_real(bytes, value, size, how)` | IEEE numbers of 2, 4 or 8 bytes to and from `float`, the nearest there is. They return `REAL_NUMBER` 0, `REAL_LARGE`, `REAL_SMALL`, `REAL_INFINITE`, `REAL_NAN`, or -1 |
| `bin_read_digits(r, words, &exponent, bytes, size, how, base)`, `bin_write_digits(...)` | The same without the limits of a `float`: a wide number times a power of 10 or 3 |
| `u32_add`, `u32_sub`, `u32_mul`, `u32_and`, `u32_or`, `u32_xor`, `u32_not`, `u32_shl`, `u32_shr`, `u32_rol`, `u32_ror`, `u32_compare`, `u32_set`, `u32_read`, `u32_write` | Arithmetic modulo 2³² for algorithms that were made for binary machines. A number is `int x[2]`, the lower 16 bits first |
| `u32_div(quotient, rest, a, b)` | 32 bits without signs. By 0 the quotient is 4294967295 and the rest is `a` |
| `u32_order(r, a, b, order, upper)`, `int_order(&a, b, order)` | One order for the [binary coprocessor](../hardware/binary-chip.md): `U32_AND` to `U32_ROTATE`, with 32 bits or with whole numbers. They return the status, or 0 on a machine without an operating system. `u32_mul`, `u32_div` and `bin_crc32` use the chip by themselves; for the other `u32_` functions the way there is longer than the work |
| `bin_read_text(text, room, bytes, count, &job)`, `bin_write_text(bytes, room, text, count, &job)` | Texts in `TEXT_UTF8`, `TEXT_UTF16`, `TEXT_UTF16BE`, `TEXT_LATIN1`, `TEXT_CP437`, in pieces of any length. `struct bintext` says what to put in place of a character that cannot be taken over (0: stop there) and counts them |
| `bin_text_mark(bytes, count, &code)` | The mark at the start of some texts: its length, or 0 |
| `bin_crc32(crc, bytes, count)`, `bin_sum16(&sum, bytes, count)` | The sum of ZIP and PNG, and that of the Internet protocols, in pieces |
| `bin_sha256_start(&s)`, `bin_sha256(&s, bytes, count)`, `bin_sha256_end(&s, digest)` | SHA-256; the digest has 32 bytes |
| `bin_code_start(&c, what)`, `bin_code(&c, to, from, count)`, `bin_code_end(&c, to)`, `bin_code_room(what, count)` | Hexadecimal, base 64, the packing `PACK_BYTES`, and trits in bytes, each in both directions and in pieces: `CODE_HEX`, `CODE_UNHEX`, `CODE_BASE64`, `CODE_UNBASE64`, `CODE_PACK`, `CODE_UNPACK`, `CODE_TRITS`, `CODE_UNTRITS`. -1: the input cannot be meant |
| `trb_read(&head, bytes, count)`, `trb_write(bytes, &head)`, `trb_size(trytes)`, `trb_look(&look, trytes, count)`, `trb_kind(&look)` | The head of a `.TRB` file, how long its data is, and its kind |

`fopen` on a `.TRB` file of drive H gives its trytes at once; the functions are for such files elsewhere, or inside something else.

