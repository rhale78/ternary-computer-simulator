; bitfast.asm - the two conversions of bits.h. In C they took 320 and 380 cycles. They have a file of their own, because many programs have a
; function called bits, and everything in a file comes into a program together.

        .text

; Four bits go through a table in one step, and the next four come from a division by 16.

        .func bits                      ; int bits(int number)
bits:
        LD    B, [SP+2]
        MOV   A, 0
        MOV   C, 0                      ; how far to the left
        TST   B
        JLT   .far
        CMP   B, 262143
        JGT   .far
.four:  CMP   B, 16
        JLT   .last
        MOV   D, 16
        DIVM  D, B
        LDT   E, [B+__bits_four]
        MOV   B, D
        SHL   E, C
        ADD   C, 4
        ADD   A, E
        JMP   .four
.last:  LDT   E, [B+__bits_four]
        CMP   C, 13                     ; a shift reaches no further, and the bits 16 and 17 have to
        JLE   .near
        SHL   E, E, 13
        SUB   C, 13
.near:  SHL   E, C
        ADD   A, E
        RET
.far:   JMP   __bits_far                ; bits.c
        .endfunc

; Three trits at a time, from the highest: a rotation brings them down, and eight times the number so far is three sums.

        .func bits_int                  ; int bits_int(int coded)
__bits_eight:                           ; -0t111 to 0t111 as 4, 2 and 1. In .text since 2027-01-02: a shared library has one for all programs
        .tryte -7, -6, -5, -5, -4, -3, -3, -2, -1, -3, -2, -1, -1, 0, 1, 1, 2, 3, 1, 2, 3, 3, 4, 5, 5, 6, 7
        .macro BITS_THREE
        ROL   B, B, 3
        MOV   C, B
        MSK   C, 13
        ADD   A, A
        LDT   C, [C+__bits_eight+13]
        ADD   A, A
        ADD   A, A
        ADD   A, C
        .endm
bits_int:
        LD    B, [SP+2]
        MOV   A, 0
        BITS_THREE
        BITS_THREE
        BITS_THREE
        BITS_THREE
        BITS_THREE
        BITS_THREE
        RET
        .endfunc
