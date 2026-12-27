; FAST.ASM - the same sum, two words per round; the second load fills the gap after the first
_start:
        MOV   X, table
        MOV   C, 50
        MOV   A, 0
        MOV   E, 0
loop:   LD    B, [X]+
        LD    D, [X]+
        ADD   A, B
        ADD   E, D
        DJNZ  C, loop
        ADD   A, E
        HLT
table:  .space 200
