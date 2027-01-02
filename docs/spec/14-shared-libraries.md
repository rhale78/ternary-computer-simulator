# 14. Shared libraries

**State:** design of 2027-01-01, being built. What is done is marked at the end.

A complete program carries its own copy of the library functions it calls. On the disk of 2027-01-01 the 78 programs in `C:\BIN` took 2.26 million trytes, and 0.79 million of them were copies of code that another program had as well. One copy of each would do. With `STDC` alone the programs take 1.81 million.

## What must not happen

Windows had this idea first, and with it came "DLL hell": one file for everybody, and whoever installed a newer one broke programs that had been tested with the older. So the rules are those of the global assembly cache of .NET:

1. **One store.** Libraries live in `C:\STORE` and nowhere else. Nothing is found by chance in some folder.
2. **Versions stand side by side.** `C:\STORE\STDC\1.0.0\-20178811.LIB` and `C:\STORE\STDC\1.1.0\4711.LIB` are two libraries that happen to have one name. The file name is the checksum. So two builds with the same version number stand side by side, too, and nothing ever takes the place of a library that a program was built with.
3. **A program gets exactly what it was built with.** Name, version and checksum stand in the program. There is no "newest".
4. **What is missing is said, or fetched, never replaced.** A program whose library is not there does not start. It says what it needs.
5. **Nobody has to use it.** A program is complete in itself unless it is built with `tern cc --shared`. The listings and sizes in the books are those of complete programs. What is needed when something is broken is always complete (`COMMAND`, `STORE`, `CHKDSK`, `DIAG`, `RESTART`, `UNDELETE` and everything in `C:\BOOT`): a damaged store must not lock anybody out. So are programs with index checks (`-B`), because they bring a `malloc` of their own.

## A library in memory

A library has two parts.

| Part | What | In memory |
|---|---|---|
| shared | code, constants, texts | **once**, for all programs. Ordinary programs may read and run it, not change it |
| own | variables with a first value, and without | once **for each program**, behind its own variables |

Shared code must not know the address of a variable, because every program has the variables somewhere else. The T18 has no register to spare for that. So the first word of the shared part is the **base word**: the address of the variables of the program that is running. The kernel writes it when another program gets the processor, one store for each library of the program. The code reads it like any other word:

```asm
        LD    B, [__base_STDC]                   ; where are the variables of this program?
        LD    A, [B+count-__variables_STDC]      ; the variable count
```

The C compiler does this by itself. In an assembly file of a library, `LD r, [name]` becomes these two instructions, and everything else has to be written by hand. The assembler checks it: an address of a variable in the shared part is an error, with the name of the function.

`const` counts here. A table that is `const` stands beside the code, once. Without `const` every program gets a copy.

## The file

`.LIB`: a header of 36 trytes, the shared part, the first values of the variables, then tables.

| Trytes | |
|---|---|
| 0-1 | `T`, `L` |
| 2-3 | 1, the version of the format |
| 4-12 | the name: up to 9 capital letters and digits, then zeros |
| 13-15 | the version: three numbers |
| 16-17 | the checksum: `sum = 31 * sum + tryte` over the whole file, with 0 in these two places |
| 18-23 | three words: size of the shared part, of the first values, of the variables without a value |
| 24-29 | three words: how many places in the lists 1, 2 and 3 |
| 30-31 | how many libraries it uses itself |
| 32-33 | trytes behind the header |
| 34-35 | 0 |
| 36 ... | the shared part, whose first word is the base word, then the first values |
| | list 1: words in the shared part that hold an address of the shared part |
| | lists 2 and 3: words among the first values that hold an address of the shared part, or of a variable |
| | the libraries that it uses, in the same form as in a program |

There are no names of functions in it. A program is bound to one exact library, so the builder can write down **where** a function is, and the loader only adds the place of the library in memory. The names are in the `.SYM` beside it, for the builder and the debugger.

## The program

The header of an `.EXE` has two numbers for it: tryte 22 says how many libraries it uses, at most 9, and the word at 23 how many trytes of variables these need together. Behind the relocation table stands one record for each library. A library stands behind those that it needs itself.

| Trytes | |
|---|---|
| 0-11 | name and version, as in the library |
| 12-13 | its checksum |
| 14-15 | how many trytes of variables it has |
| 16-21 | three words: how many places in the lists |
| 22-37 | the first half of the SHA-256 of the library, one byte in each tryte |
| 38 ... | calls: places where the program calls it. Calls count from where they stand, so the loader adds the distance between the two |
| | addresses: words that hold an address in the shared part |
| | variables: words that hold the address of a variable of the library, such as `stdout` |

An `.EXE` without libraries is the same as before, to the last tryte.

## Loading

1. Read the header and make a block for image, variables, variables of the libraries, stack and arguments.
2. For each library: is this one, with this version and checksum, in memory already? If not, read it from the store, add up its checksum, and give its pages to `LIBRARY` (-2): every program may read them, and none may change them but a trusted one.
3. Copy the first values of its variables into the block, and relocate them.
4. Add the addresses to the places in the three lists.

A library stays in memory when the last program that used it ends, because the next one will want it. When memory runs short, libraries that nobody uses go first.

## Missing libraries

The kernel does not search. It returns `E_LIBRARY`, and the functions of the C library that start a program (`spawn_with` and what is built on it) run `STORE GET` and try once more. `STORE GET` looks in this order:

1. beside the program, for `STDC.LIB` or for folders as in the store: a program for others brings its libraries with it,
2. on drive H, in the folder `STORE`,
3. on another computer of the network, if one was named with `STORE FROM`. `HTTPD C:\STORE` has to run there.

A file is taken only if name, version and checksum are those that the program asks for. It goes into the store, and the program starts. The checksum finds mix-ups and damage, but it can be forged. So the program also has half a SHA-256 of each library (over the file with two bytes for a tryte, the lower one first), and `STORE` looks at it before it takes a file from elsewhere. The kernel looks only at the checksum: whoever can write into `C:\STORE` can also replace the programs themselves.

Nothing is ever fetched from the Internet, only from addresses of our own network (10.18): a library is a program, and that would be running the code of strangers.

| Command | |
|---|---|
| `STORE` | what is there: name, version, size, how many programs on drive C use it |
| `STORE GET prog.exe` | fetches what a program needs |
| `STORE ADD file.lib` | puts a library into the store |
| `STORE CLEAN` | removes what no program on drive C uses, after asking |
| `STORE FROM name` | which computer to ask |

An update of the system puts new libraries beside the old ones and deletes none.

## Building a program

| | |
|---|---|
| `tern cc --shared` | on the host |
| `CC /SHARED`, `ASM /SHARED` | on the machine. `SET SHARED=ON` makes it the rule, also for `EDIT` and `TIDE`, which start `CC`; `/COMPLETE` is the opposite |

On the machine a small program is ready in half the time: `printf` and what it needs do not have to be read and assembled again. Measured on 2027-01-02 with the 29 test programs of the compiler: most of them have 200 to 800 trytes and not 4,000, and take 0.9 to 1.3 seconds and not 2.4 to 2.9.

`ASM` finds the names in `C:\LIB\SHARED.IDX` (lines `name number offset`, sorted; the number is twice that of the library, and one more for a variable), the records for the `.EXE` in `SHARED.REF`, and the start code in `SHARED.ASM`. The build of the system writes the three.

## Which libraries

| Library | What | Why |
|---|---|---|
| `STDC` | the C library: files, texts, numbers, memory. 19,163<!--=library.shared--> trytes once, 402<!--=library.own--> of variables for each program | used by 68 programs |
| `GUI` | windows, drawing, letters. 26,522 trytes once, 3,629 for each program | every program with windows |
| `MATH` | floats, the math chip, `scanf`, matrices, wide integers. 6,957 and 2 | floats stood in many programs |
| `NUMBERS` | binary numbers, checksums, SHA-256. 25,544 and 2,882 | the largest repeats |
| `NET` | TCP/IP. 12,886 and 867 | every program that uses the network |

`os/store` has a plan for each, a short text with its name, its version and the files of `os/lib` that belong to it. What no library has comes into the program, as it always did: packing, pictures and Tercet, for example. A line `tables` in a plan adds the constant tables of `LibraryTables.cs`, which the checksums need. There are at most nine plans, only the C library stands without a line `uses`, and a file belongs to one library.

**What an assembly file of a library may do with a variable.** `LD r, [name]` and `MOV r, name` are changed by the builder so that they go through the base word; the second one changes the flags then, which `MOV` does not. Everything else that touches a variable is an error, with the name of the function. Tables that never change belong into `.text`.

The start code is in the program (`os/store/start.asm`): it passes the address of `main` to the library.

**What does not work.** A complete program may bring a function of its own in place of one of the library, for example its own `malloc`. With a shared library that is an error when the program is built: the library would go on with the old one. `ASM /SHARED` finds it in assembly files and in `.equ` lines, too. This counts for the names of `STDC`. A function that happens to have the name of one in another library is fine: the program uses its own, and the library its own.

## What it costs

- A switch to another program: one store for each of its libraries.
- The first program that needs a library waits for the disk and the checksum. `int main() { return 0; }` takes 480,000 cycles then and 180,000 to 185,000 afterwards; complete, it takes 175,000 (small caches, with the work of the shell).
- A variable of the library: one load more, if the function has not read the base word yet.
- A call costs the same as before.

## State

Built on 2027-01-01: assembler, compiler, both files, the kernel, `STDC`, the programs in `C:\BIN`, `STORE`, and the names in the debugger. On 2027-01-02: `GUI`, `MATH`, `NUMBERS` and `NET`, and `/SHARED` in `CC` and `ASM` on the machine.

On the disk of 2027-01-02 the 79 programs have 1,627,433 trytes and the five libraries 94,986, together 1.72 million. With `STDC` alone it was 1.81 million, and without shared libraries 2.26. The programs with index checks and the repair tools are still complete, and they are among the largest.
