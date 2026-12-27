TernDOS - a small operating system for a balanced ternary computer
==================================================================

Everything you see here runs on a simulated machine, the TERN-1. Its smallest
piece of information is not a bit but a trit, which is minus, zero or plus.
Nine trits make a tryte, a number from -9841 to 9841. Two trytes make a word,
a number from -193,710,244 to 193,710,244. There are no signed and unsigned
numbers: every number simply has its sign in its digits.

    decimal   ternary      how to read it
          1         1
          2        1T      3 - 1          T stands for minus one
          3        10
          4        11      3 + 1
          5       1TT      9 - 3 - 1
         -5       T11      the same as 5 with every trit turned around

WHAT IS WHERE

    C:\BIN        programs: EDIT, CC, ASM, MORE, FIND, SORT and others
    C:\SAMPLES    examples in C and assembly, ready to run and to change
    C:\LIB        the C library, as source code that you can read
    C:\HELP       the texts that HELP shows
    H:\           a folder shared with the computer that runs the simulation

FIRST STEPS

    HELP                        lists the commands
    HELP COPY                   explains one of them
    CALC 100 / 7                calculates
    EDIT HELLO.C                writes a program ...
    CC HELLO.C                  ... translates it ...
    HELLO                       ... and runs it
    DUMP HELLO.EXE 0 54         shows what the translation looks like
    DEBUG HELLO                 shows it as machine instructions (type U)

KEYS

    Tab                         completes the name of a file or a command
    Up, Down                    earlier command lines
    Ctrl+C                      stops the program that is running
    Alt+F1, Alt+F2, Alt+F3      three screens: each runs its own programs

Several programs run at the same time. An & at the end of a line starts one in
the background, and PS shows what is running.
