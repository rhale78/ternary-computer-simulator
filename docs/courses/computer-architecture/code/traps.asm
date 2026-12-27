; two traps in a program that runs without an operating system.
; IVEC is the base of the vector table; the slot of vector n is IVEC + 9 * n.
        .equ IVEC_AT, 2916              ; 4 * 729: the low 6 trits must be 0

        .org  IVEC_AT - 9 * 2           ; the slot of vector -2 (divide by zero)
        JMP   handler_div
        .org  IVEC_AT + 9 * 5           ; the slot of vector 5 (INT 5)
        JMP   handler5

        .org  3100
_start:
        MOV   A, IVEC_AT
        MTS   IVEC, A
        MOV   C, 0
        MOV   D, 0
        MOV   B, 5
        INT   5                         ; vector 5
        ADD   C, C, 1                   ; runs after RETI
        MOV   A, 0
        DIV   B, A                      ; divide by zero: vector -2
        ADD   D, D, 1                   ; runs after the handler skips the DIV
        HLT

handler5:                               ; INT: EPC is the next instruction
        MFS   X, CAUSE
        RETI

handler_div:                            ; divide by zero: EPC is the DIV itself
        MFS   Y, CAUSE
        MFS   E, EPC
        ADD   E, E, 1                   ; DIV in form R is one tryte long
        MTS   EPC, E
        RETI
