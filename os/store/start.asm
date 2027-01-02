; start.asm - the first code of a program that uses shared libraries. Complete programs have the one in crt0.asm.
;
; The kernel starts a program with A = argc, B = argv and SP at the top of the stack. main() is in the program, and the
; library that calls it was built before there was a program. So it gets the address. __libc_start never returns.

        .func _start
_start:
        MOV   C, main
        PUSH  C
        PUSH  B
        PUSH  A
        CALL  __libc_start
        .endfunc
