; Times a piece of code with the cycle counter: CYC before and after, the difference in E.
        .equ ROUNDS, 100

        MOV   C, ROUNDS
        MOV   A, 3
        MOV   B, 5
        MFS   D, CYC
loop:   MUL   A, B              ; the piece that is timed
        DJNZ  C, loop
        MFS   E, CYC
        SUB   E, D
        HLT
