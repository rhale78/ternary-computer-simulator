; timing.asm - how many cycles does a loop of 100 rounds need? The cycle counter CYC tells.
; Change CFG_VALUE to switch the features of the processor on and off (121 = all of them).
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
