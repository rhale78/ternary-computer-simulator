; forbidden.asm - a TernDOS program that uses an instruction only the system may use
        .text
_start:
        DI                              ; "disable interrupts": not for ordinary programs
        MOV   A, 1
        MOV   B, 0
        INT   33                        ; exit(0): never reached
