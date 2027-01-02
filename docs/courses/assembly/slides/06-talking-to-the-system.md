# Week 6: Talking to the operating system

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Until now your program was alone on the machine. Under an operating system it is a guest. It may not touch the screen, the disk or the keyboard itself. It asks.

> **Notes.** Reading: [Assembly 1](../../../book/3-programming/asm-1-first-instructions.md), section 3, and [the system calls page](../../../os/system-calls.md). Lab: [Lab 6](../labs/06-talking-to-the-system.md). Quiz 3 covers weeks 5 and 6. This week the program runs on TernDOS, inside the simulated machine, and the lab needs the TernDOS prompt, not `--bare`.

## Try it first

At the TernDOS prompt, type `H:` (or any folder where you can put files), and enter this program with `EDIT HI.ASM`:

```asm
        .text
_start:
        MOV   A, 1
        MOV   B, 0
        INT   33
```

Run `ASM HI.ASM` and then `HI`. Nothing is printed. How would you know that it ran?

> **Notes.** Nothing is printed, and there is no error. The point is that `INT 33` with `A` = 1 is "exit". The shell can tell you the exit code: `ECHO %ERRORLEVEL%`.

## A system call

The number of the service goes into `A`, the arguments into `B`, `C`, `D`, `E`. Then `INT 33`. The answer comes back in `A`.

| Number | Name | Arguments |
|---|---|---|
| 1 | `EXIT` | `B` = exit code |
| 4 | `GETPID` | none; the process number comes back in `A` |
| 14 | `READ` | `B` = handle (0 is the keyboard), `C` = where, `D` = how many trytes |
| 15 | `WRITE` | `B` = handle (1 is the screen), `C` = where, `D` = how many trytes |

114 calls in all. A negative answer is an error (`E_NOTFOUND` is -2, and so on); see [the system calls page](../../../os/system-calls.md).

```asm
; hi.asm - a program for TernDOS: it asks the system to write, then to end
        .equ  EXIT, 1
        .equ  WRITE, 15
        .equ  SCREEN, 1                 ; handle 1 is where a program writes its results

        .text
_start:
        MOV   A, WRITE                  ; write(SCREEN, text, length)
        MOV   B, SCREEN
        MOV   C, text
        MOV   D, end - text             ; the assembler works out the length
        INT   33

        MOV   A, EXIT                   ; exit(0)
        MOV   B, 0
        INT   33

        .data
text:   .tryte "Hello from assembly!\n"
end:
```

```text
H:\>asm hi.asm
hi.EXE: 39 trytes
H:\>hi
Hello from assembly!
H:\>
```

> **Notes.** `INT 33` is the trap of lesson 7: vector 33 leads into the kernel. This week it is a service. Next week you will see how it works.

## The numbers of a program that you can see

```asm
; mypid.asm - ask the system for the number of this process (GETPID), and give it back as the exit code
        .equ  EXIT, 1
        .equ  GETPID, 4
        .text
_start:
        MOV   A, GETPID
        INT   33                        ; the answer comes back in A
        MOV   B, A                      ; exit code = the process number
        MOV   A, EXIT
        INT   33
```

```text
H:\>asm mypid.asm
mypid.EXE: 9 trytes
H:\>mypid
H:\>echo %ERRORLEVEL%
6
H:\>mypid
H:\>echo %ERRORLEVEL%
7
H:\>
```

The process number is different every time: a process is made new for each run, and the system hands out numbers in order. The exit code is how it tells the shell.

> **Notes.** Do not promise the same numbers on another machine: they depend on what has run before (the shell, the desktop and so on).

## Reading a line, writing it back

```asm
; shout.asm - read a line from the keyboard, write it back in capital letters
        .equ  EXIT, 1
        .equ  READ, 14
        .equ  WRITE, 15
        .equ  KEYBOARD, 0
        .equ  SCREEN, 1

        .text
_start:
        MOV   A, READ                   ; n = read(KEYBOARD, buffer, 80)
        MOV   B, KEYBOARD
        MOV   C, buffer
        MOV   D, 80
        INT   33
        CMP   A, 0
        JLE   .done                     ; nothing came (end of input, or an error)
        MOV   E, A                      ; E = how many trytes we got
        MOV   X, buffer
        MOV   B, A                      ; B counts them down
.next:
        LDT   A, [X]
        CMP   A, 'a'
        JLT   .keep
        CMP   A, 'z'
        JGT   .keep
        SUB   A, 32                     ; 'a' is 97, 'A' is 65
        STT   [X], A
.keep:
        ADD   X, 1
        DJNZ  B, .next

        MOV   A, WRITE                  ; write(SCREEN, buffer, n)
        MOV   B, SCREEN
        MOV   C, buffer
        MOV   D, E
        INT   33
.done:
        MOV   A, EXIT
        MOV   B, 0
        INT   33

        .bss
buffer: .space 80
```

```text
H:\>asm shout.asm
shout.EXE: 52 trytes
H:\>shout
balanced ternary
BALANCED TERNARY
H:\>
```

`READ` on handle 0 returns one line, with the `\n` at the end. The program makes letters capital and writes them.

> **Notes.** The last typed line, `balanced ternary`, is read by the program, not by the shell. Draw attention to `.bss` and `.space`: memory that is not in the file, but is reserved when the program starts.

## What an ordinary program may not do

| Forbidden for an ordinary program | What happens |
|---|---|
| `HLT`, `EI`, `DI`, `RETI`, `MTS`, `IN`, `OUT` | the program is stopped, with a message |
| touching a page of memory that is not its own | the page guard stops it |
| writing to a page that is read-only | the same |

```text
H:\>asm forbidden.asm
forbidden.EXE: 7 trytes
H:\>forbidden
FORBIDDEN was stopped: forbidden instruction at offset 0
If it has to do that, its source needs the line  asm(".equ __trusted, 1");
H:\>
```

A program that really has to (a driver, a game that talks to the screen at the port) declares itself **trusted**, with the line `asm(".equ __trusted, 1")`. The kernel believes it.

> **Compare with binary.** Every desktop operating system has the same split between the program and the kernel (user mode and kernel mode, system calls and traps). What TernDOS has not is protection against a program that lies: the book says plainly that the guard protects against accidents, not against bad intent (Part 6, chapter 9).

> **Notes.** The honest limit: "trusted" is a statement by the program. A real system checks who the user is. TernDOS was written to be understood and does not do that.

## The same machine, with and without a system

| | Bare (`tern run --bare`) | Under TernDOS |
|---|---|---|
| how it ends | `HLT` | `EXIT` (`INT 33`, `A` = 1) |
| how it prints | writes into video memory | `WRITE` to handle 1 |
| how it reads a key | reads a port | `READ` or `READKEY` |
| memory | all of it | its own pages; the guard watches |
| other programs | none | many, taking turns |
| a stray write | ruins everything | stops the program, not the system |

An address in an `.EXE` is a number to be added to the place where the program was loaded: the loader of TernDOS does that when it starts the program.

> **Notes.** Ask: what is the price of the right-hand column? The answer is the rest of the course: a table of processes, a timer that takes the processor away, a trap that enters the kernel. Next lesson starts with the trap.

## What you can do now

- write a TernDOS program in assembly: `ASM`, `HI`
- make a system call with `INT 33` and read the answer
- read a line, write a line, exit with a code
- say why ordinary programs may not use `HLT` or `OUT`
- say what a program gives up, and gets, by running under a system

Next week: how `INT 33` works, and what else interrupts the processor.
