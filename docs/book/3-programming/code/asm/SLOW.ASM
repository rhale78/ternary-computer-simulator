; SLOW.ASM - add up 100 words; the add needs B right after the load
_start:
        MOV   X, table
        MOV   C, 100
        MOV   A, 0
loop:   LD    B, [X]+
        ADD   A, B
        DJNZ  C, loop
        HLT
table:  .space 200
