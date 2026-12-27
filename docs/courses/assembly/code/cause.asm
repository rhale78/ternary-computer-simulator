; cause.asm - two mistakes on purpose, one handler that writes down what happened and goes on
        .equ VECTORS, 2187              ; a multiple of 729

_start:
        MOV   A, VECTORS
        MTS   IVEC, A
        MOV   B, 0                      ; B counts the traps
        MOV   X, 0                      ; X holds the CAUSE of the last one
        .tryte 0                        ; an illegal instruction: vector -1
        MOV   A, 10
        MOV   Y, 0
        DIV   A, Y                      ; division by zero: vector -2
        MOV   C, 1                      ; reached: both handlers skip the bad instruction
        HLT

        .org  VECTORS - 18              ; vector -2
        JMP   handler
        .org  VECTORS - 9               ; vector -1
        JMP   handler

        .org  3000                      ; the handler itself, away from the table
handler:
        MFS   X, CAUSE                  ; which trap was it?
        ADD   B, 1
        MFS   D, EPC                    ; EPC points at the bad instruction itself
        ADD   D, 1                      ; both are one tryte long: skip it
        MTS   EPC, D
        RETI
