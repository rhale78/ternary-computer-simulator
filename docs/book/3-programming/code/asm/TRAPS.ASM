; TRAPS.ASM - a program that sets up its own handlers for INT 5 and for a division by zero
        .equ VECTORS, 2187              ; a multiple of 729: the table of handlers

_start:
        MOV   A, VECTORS
        MTS   IVEC, A                   ; tell the processor where the table is
        MOV   C, 0
        INT   5                         ; a trap on purpose: the handler sets C to 99
        MOV   A, 10
        MOV   Y, 0
        DIV   A, Y                      ; division by zero: vector -2
        MOV   D, 1                      ; reached, because the handler skips the DIV
        HLT

        .org  VECTORS - 18              ; vector -2 is 2 slots below the table
div_zero:
        MFS   E, EPC                    ; EPC points at the DIV itself
        ADD   E, 1                      ; DIV A, Y is one tryte long: skip it
        MTS   EPC, E
        RETI

        .org  VECTORS + 45              ; vector 5 is 5 slots above the table, each slot 9 trytes
        MOV   C, 99
        RETI
