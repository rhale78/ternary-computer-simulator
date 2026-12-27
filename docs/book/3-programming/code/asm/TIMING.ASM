; TIMING.ASM - how many cycles does a loop need with CFG = 121
        .equ CFG_VALUE, 121
_start:
        MOV   A, CFG_VALUE
        MTS   CFG, A                    ; the switches of the processor
        MOV   X, table
        MOV   C, 100
        MOV   A, 0
        MFS   D, CYC                    ; the cycle counter before
loop:   LD    B, [X]+
        ADD   A, B
        DJNZ  C, loop
        MFS   E, CYC                    ; and after
        SUB   E, D
        HLT
table:  .space 200
